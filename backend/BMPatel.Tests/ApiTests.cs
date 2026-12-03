using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using BMPatel.Application.Scanning;
using BMPatel.Domain.Entities;
using BMPatel.Domain.Services;
using BMPatel.Infrastructure.Data;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace BMPatel.Tests;

/// <summary>Stands in for the OMR worker. Each fake scan file holds its own reading as JSON after the PDF mark.</summary>
public class FakeWorker : IOmrWorker
{
    public Task<int> PageCountAsync(byte[] file, string name, CancellationToken ct) => Task.FromResult(1);
    public Task<bool> HealthyAsync(CancellationToken ct) => Task.FromResult(true);
    public Task<WorkerPage> ProcessAsync(byte[] file, string name, int page, OmrLayout layout, WorkerOptions o, CancellationToken ct)
    {
        var s = JsonSerializer.Deserialize<FakeScan>(System.Text.Encoding.UTF8.GetString(file)[8..])!;
        static WorkerMark M(string v) => new(v == "?" ? "Ambiguous" : v.Length == 0 ? "Blank" : v.Length == 1 ? "Answered" : "Multiple", v == "?" ? "" : v, v == "?" ? .3 : .99, []);
        if (s.Fail) return Task.FromResult(new WorkerPage(false, "ALIGNMENT", "no markers", [], null, false, null, null, 0, 0, 8, null, null, null, null, null));
        return Task.FromResult(new WorkerPage(true, null, null, ["fake"], null, false, s.Qr, 1, 0, .99, 8, s.Roll.Select(c => M(c == '_' ? "" : c.ToString())).ToList(), M(s.Set),
            s.Answers.Take(o.QuestionCount).Select((a, i) => { var m = M(a); return new WorkerAnswer(i + 1, m.Class, m.Options, m.Confidence, []); }).ToList(), null, null));
    }
}
public record FakeScan(string? Qr, string Roll, string Set, string[] Answers, bool Fail = false, int Salt = 0);

public class AppFactory : WebApplicationFactory<Program>, IAsyncLifetime
{
    private string _conn = "";
    public async Task InitializeAsync()
    {
        var local = new ConfigurationBuilder().AddJsonFile(Find("appsettings.Local.json")).AddEnvironmentVariables().Build();
        var b = new NpgsqlConnectionStringBuilder(local.GetConnectionString("Default")) { Database = "bmpatel_test" };
        _conn = b.ConnectionString;
        // Set before the server starts, so the tests can never open the real database.
        Environment.SetEnvironmentVariable("ConnectionStrings__Default", _conn);
        Environment.SetEnvironmentVariable("Background__Enabled", "false");
        Environment.SetEnvironmentVariable("RateLimit__LoginPerMinute", "100000");
        await using var c = new NpgsqlConnection(_conn);
        await c.OpenAsync();
        await new NpgsqlCommand("drop schema public cascade; create schema public;", c).ExecuteNonQueryAsync();
    }
    Task IAsyncLifetime.DisposeAsync() => Task.CompletedTask;
    private static string Find(string f) { for (var d = new DirectoryInfo(AppContext.BaseDirectory); d is not null; d = d.Parent) { foreach (var p in new[] { Path.Combine(d.FullName, "BMPatel.Api", f), Path.Combine(d.FullName, "backend", "BMPatel.Api", f) }) if (File.Exists(p)) return p; } throw new FileNotFoundException("Run scripts/db-init.ps1 first."); }
    protected override void ConfigureWebHost(IWebHostBuilder b)
    {
        b.UseEnvironment("Development");
        b.ConfigureTestServices(s => s.AddSingleton<IOmrWorker, FakeWorker>());
    }
    private readonly Dictionary<string, HttpClient> _clients = [];
    public async Task<HttpClient> As(string user)
    {
        if (_clients.TryGetValue(user, out var c)) return c;
        c = CreateClient();
        var r = await c.PostAsJsonAsync("/api/auth/login", new { userName = user, password = "Demo@2026" });
        r.EnsureSuccessStatusCode();
        c.DefaultRequestHeaders.Authorization = new("Bearer", (await r.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("accessToken").GetString());
        return _clients[user] = c;
    }
    public async Task DrainAsync()
    {
        while (true) { using var s = Services.CreateScope(); if (!await s.ServiceProvider.GetRequiredService<ScanService>().ProcessNextAsync(default)) return; }
    }
}

public class ApiTests(AppFactory app) : IClassFixture<AppFactory>
{
    private Task<HttpClient> Head => app.As("maulik");
    private Task<HttpClient> Helper => app.As("nitisha");
    private static async Task<JsonElement> J(Task<HttpResponseMessage> t, HttpStatusCode want = HttpStatusCode.OK)
    {
        var r = await t;
        var text = await r.Content.ReadAsStringAsync();
        Assert.True(r.StatusCode == want, $"{r.RequestMessage!.Method} {r.RequestMessage.RequestUri}: {(int)r.StatusCode} {text}");
        return text.Length == 0 || r.Content.Headers.ContentType?.MediaType != "application/json" ? default : JsonSerializer.Deserialize<JsonElement>(text);
    }
    private static Task<JsonElement> Ok(HttpClient c, string url, object? body = null) => J(c.PostAsJsonAsync(url, body ?? new { }), HttpStatusCode.NoContent);
    private static async Task<JsonElement> First(HttpClient c, string url) => (await J(c.GetAsync(url))).GetProperty("items")[0];
    private static string S(JsonElement e, string p) => e.GetProperty(p).ToString();

    [Fact]
    public void Tests_use_the_test_database()
    {
        using var s = app.Services.CreateScope();
        Assert.Equal("bmpatel_test", s.ServiceProvider.GetRequiredService<AppDbContext>().Database.GetDbConnection().Database);
    }

    // ---------- security ----------
    [Fact]
    public async Task Everything_except_sign_in_needs_a_token()
    {
        var c = app.CreateClient();
        foreach (var u in new[] { "students", "questions", "exams", "users", "results/mine", "audit-logs", "settings", "scanning/batches", "analytics/dashboard", "omr-templates", "notifications", "auth/me", "roles", "scanners" })
            Assert.Equal(HttpStatusCode.Unauthorized, (await c.GetAsync("/api/" + u)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await c.GetAsync("/api/health")).StatusCode);
    }
    [Theory]
    [InlineData("nitisha", "users")] [InlineData("nitisha", "questions")] [InlineData("nitisha", "audit-logs")] [InlineData("nitisha", "settings")]
    [InlineData("phy.teacher", "users")] [InlineData("phy.teacher", "scanning/batches")] [InlineData("phy.teacher", "audit-logs")] [InlineData("maulik", "users")] [InlineData("maulik", "settings")]
    [InlineData("student120001", "students")] [InlineData("student120001", "questions")] [InlineData("student120001", "exams")] [InlineData("student120001", "classes")] [InlineData("student120001", "teachers")] [InlineData("student120001", "omr-templates/options")]
    public async Task Roles_are_kept_out_of_pages_they_may_not_see(string user, string url) => Assert.Equal(HttpStatusCode.Forbidden, (await (await app.As(user)).GetAsync("/api/" + url)).StatusCode);
    [Fact]
    public async Task A_role_that_may_look_cannot_change()
    {
        var c = await Helper;
        Assert.Equal(HttpStatusCode.Forbidden, (await c.PostAsJsonAsync("/api/classes", new { code = "X", name = "X", standard = 11 })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await c.DeleteAsync($"/api/students/{Guid.NewGuid()}")).StatusCode);
    }
    [Fact]
    public async Task Wrong_passwords_lock_the_account()
    {
        var c = app.CreateClient();
        for (var i = 0; i < 5; i++) Assert.Equal(HttpStatusCode.Unauthorized, (await c.PostAsJsonAsync("/api/auth/login", new { userName = "student120005", password = "wrong" })).StatusCode);
        var r = await c.PostAsJsonAsync("/api/auth/login", new { userName = "student120005", password = "Demo@2026" });
        Assert.Equal(HttpStatusCode.Unauthorized, r.StatusCode);
        Assert.Contains("locked", await r.Content.ReadAsStringAsync());
    }
    [Fact]
    public async Task A_refresh_token_works_once_and_reuse_ends_the_session()
    {
        var c = app.CreateClient();
        var a = await J(c.PostAsJsonAsync("/api/auth/login", new { userName = "bio.teacher", password = "Demo@2026" }));
        var b = await J(c.PostAsJsonAsync("/api/auth/refresh", new { refreshToken = S(a, "refreshToken") }));
        Assert.Equal(HttpStatusCode.Unauthorized, (await c.PostAsJsonAsync("/api/auth/refresh", new { refreshToken = S(a, "refreshToken") })).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await c.PostAsJsonAsync("/api/auth/refresh", new { refreshToken = S(b, "refreshToken") })).StatusCode);
    }
    [Fact]
    public async Task Forgot_password_answers_the_same_for_unknown_accounts()
    {
        var c = app.CreateClient();
        var a = await (await c.PostAsJsonAsync("/api/auth/forgot-password", new { userName = "owner" })).Content.ReadAsStringAsync();
        var b = await (await c.PostAsJsonAsync("/api/auth/forgot-password", new { userName = "nobody-here" })).Content.ReadAsStringAsync();
        Assert.Equal(a, b);
    }
    [Fact]
    public async Task Changing_a_password_ends_old_tokens()
    {
        var owner = await app.As("owner");
        var role = (await J(owner.GetAsync("/api/roles/options"))).EnumerateArray().First(r => S(r, "code") == "HELPER");
        await J(owner.PostAsJsonAsync("/api/users", new { userName = "temp.helper", fullName = "Temp", roleId = S(role, "id"), isActive = true, password = "First@123" }), HttpStatusCode.Created);
        var c = app.CreateClient();
        var t = await J(c.PostAsJsonAsync("/api/auth/login", new { userName = "temp.helper", password = "First@123" }));
        c.DefaultRequestHeaders.Authorization = new("Bearer", S(t, "accessToken"));
        Assert.True((await J(c.GetAsync("/api/auth/me"))).GetProperty("mustChangePassword").GetBoolean());
        await Ok(c, "/api/auth/change-password", new { currentPassword = "First@123", newPassword = "Second@123" });
        Assert.Equal(HttpStatusCode.Unauthorized, (await c.PostAsJsonAsync("/api/auth/refresh", new { refreshToken = S(t, "refreshToken") })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await owner.PostAsJsonAsync("/api/users", new { userName = "weak.one", fullName = "W", roleId = S(role, "id"), password = "weak" })).StatusCode);
    }

    // ---------- lists, validation, concurrency ----------
    [Fact]
    public async Task Lists_page_sort_search_and_filter()
    {
        var c = await Head;
        var p = await J(c.GetAsync("/api/students?page=2&pageSize=10&sort=-rollNumber"));
        Assert.Equal(100, p.GetProperty("total").GetInt32()); Assert.Equal("120040", S(p.GetProperty("items")[0], "rollNumber"));
        Assert.Equal(20, (await J(c.GetAsync("/api/students?f_group=A&f_className=12"))).GetProperty("total").GetInt32());
        Assert.Equal(1, (await J(c.GetAsync("/api/students?search=120007"))).GetProperty("total").GetInt32());
        Assert.Equal(HttpStatusCode.BadRequest, (await c.GetAsync("/api/students?f_passwordHash=x")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await c.GetAsync("/api/students?f_group=ZZ")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await c.GetAsync("/api/students?search=%27;drop%20table%20students;--")).StatusCode);
        Assert.Equal("application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", (await c.GetAsync("/api/students/export")).Content.Headers.ContentType!.MediaType);
    }
    [Fact]
    public async Task Field_errors_come_back_per_field()
    {
        var c = await Head;
        var r = await J(c.PostAsJsonAsync("/api/students", new { rollNumber = "12X", admissionNumber = "", fullName = "" }), HttpStatusCode.BadRequest);
        foreach (var f in new[] { "rollNumber", "admissionNumber", "fullName", "classId" }) Assert.True(r.GetProperty("errors").TryGetProperty(f, out _), f);
    }
    [Fact]
    public async Task Two_people_cannot_overwrite_each_other()
    {
        var c = await Head;
        var t = await J(c.PostAsJsonAsync("/api/exam-types", new { code = "CONC", name = "One", isActive = true }), HttpStatusCode.Created);
        object B(string name) => new { code = "CONC", name, isActive = true, version = t.GetProperty("version").GetUInt32() };
        await J(c.PutAsJsonAsync("/api/exam-types/" + S(t, "id"), B("Two")));
        await J(c.PutAsJsonAsync("/api/exam-types/" + S(t, "id"), B("Three")), HttpStatusCode.Conflict);
        await J(c.PostAsJsonAsync("/api/exam-types", new { code = "conc", name = "Again" }), HttpStatusCode.BadRequest);
        await J(c.DeleteAsync("/api/exam-types/" + S(t, "id")), HttpStatusCode.NoContent);
        await J(c.GetAsync("/api/exam-types/" + S(t, "id")), HttpStatusCode.NotFound);
    }
    [Fact] public async Task Used_masters_cannot_be_deleted() { var c = await Head; await J(c.DeleteAsync("/api/subjects/" + S(await First(c, "/api/subjects"), "id")), HttpStatusCode.Conflict); }
    [Fact]
    public async Task Student_import_is_all_or_nothing()
    {
        var c = await Head;
        var x = new BMPatel.Infrastructure.Services.ExcelService();
        MultipartFormDataContent F(params string[][] rows) { var p = new ByteArrayContent(x.Template("S", BMPatel.Application.People.StudentService.ImportHeaders, rows, "")); return new() { { p, "file", "s.xlsx" } }; }
        string[] Row(string roll, string adm, string cls = "Class 12 Science") => [roll, adm, "Import Sample", "Male", "2009-01-01", "2026-27", cls, "12-A", "", "A", "English", "", ""];
        var bad = await J(c.PostAsync("/api/students/import", F(Row("129001", "I-1"), Row("129001", "I-2"), Row("129003", "I-3", "Nope"))));
        Assert.Equal(0, bad.GetProperty("imported").GetInt32()); Assert.Equal(2, bad.GetProperty("failed").GetInt32());
        var good = await J(c.PostAsync("/api/students/import", F(Row("129101", "I-11"), Row("129102", "I-12"))));
        Assert.Equal(2, good.GetProperty("imported").GetInt32());
        foreach (var s in (await J(c.GetAsync("/api/students?search=I-1"))).GetProperty("items").EnumerateArray()) await J(c.DeleteAsync("/api/students/" + S(s, "id")), HttpStatusCode.NoContent);
    }

    // ---------- question bank ----------
    [Fact]
    public async Task Question_workflow_and_teacher_limits()
    {
        var t = await app.As("phy.teacher"); var h = await Head;
        var phy = await First(h, "/api/subjects?f_code=PHY"); var che = await First(h, "/api/subjects?f_code=CHE");
        var ch = await First(h, $"/api/chapters?f_subjectId={S(phy, "id")}");
        object Q(string sub, string chap) => new { subjectId = sub, chapterId = chap, difficulty = "Easy", language = "English", text = "Test $x^2$", optionA = "1", optionB = "2", optionC = "3", optionD = "4", correctOption = "C", marks = 1 };
        Assert.Equal(HttpStatusCode.Forbidden, (await t.PostAsJsonAsync("/api/questions", Q(S(che, "id"), S(await First(h, $"/api/chapters?f_subjectId={S(che, "id")}"), "id")))).StatusCode);
        Assert.All((await J(t.GetAsync("/api/questions?pageSize=100"))).GetProperty("items").EnumerateArray(), q => Assert.Equal("Physics", S(q, "subjectName")));
        var made = await J(t.PostAsJsonAsync("/api/questions", Q(S(phy, "id"), S(ch, "id"))), HttpStatusCode.Created);
        var id = S(made.GetProperty("question"), "id");
        async Task Move(HttpClient c, string to, HttpStatusCode want, string? why = null) => await J(c.PostAsJsonAsync("/api/questions/status", new { ids = new[] { id }, to, remarks = why }), want);
        await Move(h, "Available", HttpStatusCode.Conflict); // no step may be skipped
        await Move(t, "Submitted", HttpStatusCode.OK);
        await Move(t, "Reviewed", HttpStatusCode.Forbidden);
        await Move(h, "Rejected", HttpStatusCode.BadRequest); // a reason is needed
        await Move(h, "Reviewed", HttpStatusCode.OK); await Move(h, "Approved", HttpStatusCode.OK); await Move(h, "Available", HttpStatusCode.OK);
        await J(t.PutAsJsonAsync("/api/questions/" + id, Q(S(phy, "id"), S(ch, "id"))), HttpStatusCode.Conflict);
        Assert.Equal(4, (await J(h.GetAsync("/api/questions/" + id))).GetProperty("history").GetArrayLength());
        await Move(h, "Retired", HttpStatusCode.OK);
    }

    // ---------- the whole examination ----------
    private async Task<string> NewExamAsync(int count = 10, int sets = 4, string groups = "A,B,AB", bool approveKey = true)
    {
        var h = await Head;
        var phy = await First(h, "/api/subjects?f_code=PHY"); var type = await First(h, "/api/exam-types?f_code=WEEKLY"); var year = await First(h, "/api/academic-years"); var cls = await First(h, "/api/classes?f_standard=12");
        var tpl = (await J(h.GetAsync("/api/omr-templates/options"))).EnumerateArray().First(t => t.GetProperty("questionCount").GetInt32() == 20);
        var e = await J(h.PostAsJsonAsync("/api/exams", new { name = "Exam " + Guid.NewGuid().ToString("N")[..6], examTypeId = S(type, "id"), academicYearId = S(year, "id"), classId = S(cls, "id"), studentGroups = groups, examDate = "2027-01-05", durationMinutes = 30, medium = "English", numberOfSets = sets, shuffleQuestions = true, shuffleOptions = true, easyPercent = 30, mediumPercent = 50, hardPercent = 20, multipleMarkPolicy = "Negative", omrTemplateVersionId = S(tpl, "versionId"), subjects = new[] { new { subjectId = S(phy, "id"), questionCount = count, positiveMarks = 4m, negativeMarks = 1m, unansweredMarks = 0m, chapterIds = Array.Empty<string>() } } }), HttpStatusCode.Created);
        var id = S(e.GetProperty("exam"), "id");
        await Assert409(h.PostAsJsonAsync($"/api/exams/{id}/submit", new { })); // not complete yet
        await J(h.PostAsync($"/api/exams/{id}/autofill?replace=true", null));
        await Ok(h, $"/api/exams/{id}/submit");
        Assert.Equal(HttpStatusCode.Forbidden, (await (await Helper).PostAsJsonAsync($"/api/exams/{id}/approve", new { })).StatusCode);
        await Assert409(h.PostAsJsonAsync($"/api/exams/{id}/sets", new { })); // approval comes first
        await Ok(h, $"/api/exams/{id}/approve"); await Ok(h, $"/api/exams/{id}/sets");
        if (approveKey) await Ok(h, $"/api/exams/{id}/keys/1/approve");
        return id;
    }
    private static Task Assert409(Task<HttpResponseMessage> t) => J(t, HttpStatusCode.Conflict);
    private async Task<Dictionary<string, Dictionary<int, JsonElement>>> KeysAsync(string id) => (await J((await Head).GetAsync($"/api/exams/{id}/keys"))).EnumerateArray().ToDictionary(k => S(k, "setCode"), k => k.GetProperty("lines").EnumerateArray().ToDictionary(l => l.GetProperty("position").GetInt32()));
    private async Task<List<JsonElement>> SheetsAsync(string id, object? body = null)
    {
        var c = await Helper;
        await J(c.PostAsJsonAsync($"/api/exams/{id}/sheets", body ?? new { preprinted = true, assignSets = true }));
        return (await J(c.GetAsync($"/api/exams/{id}/sheets?pageSize=200&sort=rollNumber"))).GetProperty("items").EnumerateArray().ToList();
    }
    private async Task<string> BatchAsync(string id) => S(await J((await Helper).PostAsJsonAsync("/api/scanning/batches", new { examinationId = id })), "id");
    private static int _salt;
    private async Task<JsonElement> ScanAsync(string batch, FakeScan s, bool drain = true)
    {
        var bytes = System.Text.Encoding.UTF8.GetBytes("%PDF-1.7" + JsonSerializer.Serialize(s with { Salt = s.Salt == 0 ? Interlocked.Increment(ref _salt) : s.Salt }));
        var name = $"f{Guid.NewGuid():N}.pdf";
        var f = await J((await Helper).PostAsync($"/api/scanning/batches/{batch}/files", new MultipartFormDataContent { { new ByteArrayContent(bytes), "uploads", name } }));
        if (!drain) return f[0];
        await app.DrainAsync();
        return await First(await Helper, $"/api/scanning/results?f_fileName={name}");
    }
    private static string Qr(JsonElement sheet) => $"BMP1|{S(sheet, "sheetNo")}|1";
    private static string[] Right(Dictionary<int, JsonElement> key) => key.OrderBy(k => k.Key).Select(k => S(k.Value, "correctOptions")).ToArray();

    [Fact]
    public async Task Each_set_has_its_own_key_for_the_same_original_answers()
    {
        var id = await NewExamAsync(20);
        var keys = await KeysAsync(id);
        Assert.Equal(["A", "B", "C", "D"], keys.Keys.Order());
        var byQ = keys.ToDictionary(k => k.Key, k => k.Value.Values.ToDictionary(l => S(l, "questionId"), l => S(l, "originalOptions")));
        foreach (var set in byQ.Values) Assert.Equal(byQ["A"].OrderBy(x => x.Key), set.OrderBy(x => x.Key));
        Assert.Equal(4, keys.Values.Select(k => string.Concat(Right(k))).Distinct().Count());
        Assert.All((await J((await Head).GetAsync($"/api/exams/{id}/sets/verify"))).EnumerateObject(), x => Assert.True(x.Value.GetBoolean()));
    }
    [Fact]
    public async Task A_changed_set_is_noticed()
    {
        var id = await NewExamAsync();
        using (var s = app.Services.CreateScope())
        {
            var db = s.ServiceProvider.GetRequiredService<AppDbContext>();
            var m = await db.PaperSetOptionMappings.Where(o => db.PaperSetQuestions.Any(q => q.Id == o.PaperSetQuestionId && q.Position == 1 && db.PaperSets.Any(p => p.Id == q.PaperSetId && p.SetCode == "B" && p.ExaminationId == Guid.Parse(id)))).OrderBy(o => o.DisplayLabel).ToListAsync();
            await db.Database.ExecuteSqlAsync($"delete from paper_set_option_mappings where id = {m[0].Id}");
        }
        var v = await J((await Head).GetAsync($"/api/exams/{id}/sets/verify"));
        Assert.True(v.GetProperty("A").GetBoolean()); Assert.False(v.GetProperty("B").GetBoolean());
    }
    [Fact]
    public async Task Locked_papers_do_not_change_when_the_question_bank_changes()
    {
        var id = await NewExamAsync(); var h = await Head;
        var before = (await J(h.GetAsync($"/api/exams/{id}/designer"))).GetRawText();
        var qid = (await J(h.GetAsync($"/api/exams/{id}/designer")))[0].GetProperty("questions")[0].GetProperty("questionId").GetGuid();
        using (var s = app.Services.CreateScope()) { var db = s.ServiceProvider.GetRequiredService<AppDbContext>(); await db.QuestionBank.Where(q => q.Id == qid).ExecuteUpdateAsync(x => x.SetProperty(q => q.Text, "CHANGED")); }
        Assert.Equal(before, (await J(h.GetAsync($"/api/exams/{id}/designer"))).GetRawText());
        using (var s = app.Services.CreateScope()) { var db = s.ServiceProvider.GetRequiredService<AppDbContext>(); await db.QuestionBank.Where(q => q.Id == qid).ExecuteUpdateAsync(x => x.SetProperty(q => q.Text, q => "Restored " + q.QuestionNo)); }
        await Assert409(h.PutAsJsonAsync($"/api/exams/{id}/section", new { examinationSubjectId = (await J(h.GetAsync($"/api/exams/{id}/designer")))[0].GetProperty("subject").GetProperty("id").GetString(), questionIds = Array.Empty<string>() }));
        await J(h.PostAsJsonAsync($"/api/exams/{id}/sets", new { }), HttpStatusCode.BadRequest); // needs a reason
        await Ok(h, $"/api/exams/{id}/sets", new { reason = "test" });
        await Ok(await Helper, $"/api/exams/{id}/printed");
        await Assert409(h.PostAsJsonAsync($"/api/exams/{id}/sets", new { reason = "after printing" }));
    }
    [Fact]
    public async Task Papers_print_but_helpers_never_get_answers()
    {
        var id = await NewExamAsync(); var h = await Head; var n = await Helper;
        var set = S((await J(h.GetAsync($"/api/exams/{id}"))).GetProperty("sets")[0], "id");
        Assert.Equal("application/pdf", (await n.GetAsync($"/api/exams/{id}/sets/{set}/pdf?kind=Question")).Content.Headers.ContentType!.MediaType);
        foreach (var u in new[] { $"sets/{set}/pdf?kind=AnswerKey", $"sets/{set}/pdf?kind=Solution", "package?answers=true", "keys", $"sets/{set}/questions", "designer" }) Assert.Equal(HttpStatusCode.Forbidden, (await n.GetAsync($"/api/exams/{id}/{u}")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await h.GetAsync($"/api/exams/{id}/package?answers=true")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await (await app.As("che.teacher")).GetAsync($"/api/exams/{id}")).StatusCode); // not their subject
    }

    [Fact]
    public async Task Full_flow_marks_negative_marking_ranks_publish_and_student_privacy()
    {
        var id = await NewExamAsync(); var h = await Head; var keys = await KeysAsync(id);
        var sheets = await SheetsAsync(id); Assert.Equal(50, sheets.Count);
        Assert.Equal(["A", "B", "C", "D"], sheets.Take(4).Select(s => S(s, "setCode")));
        var batch = await BatchAsync(id);
        string[] Ans(int i, int wrong, int blank) { var r = Right(keys[S(sheets[i], "setCode")]); for (var k = 0; k < wrong; k++) r[k] = r[k] == "A" ? "B" : "A"; for (var k = 0; k < blank; k++) r[9 - k] = ""; return r; }
        for (var i = 0; i < 4; i++) Assert.Equal("Processed", S(await ScanAsync(batch, new(Qr(sheets[i]), S(sheets[i], "rollNumber"), S(sheets[i], "setCode"), Ans(i, i, i == 3 ? 2 : 0))), "status"));
        await J(h.PostAsJsonAsync($"/api/results/exams/{id}/evaluate", new { }));
        var rows = (await J(h.GetAsync($"/api/results/exams/{id}?sort=rollNumber"))).GetProperty("items").EnumerateArray().ToList();
        Assert.Equal([40m, 35m, 30m, 17m], rows.Select(r => r.GetProperty("totalMarks").GetDecimal()));
        Assert.Equal([1, 2, 3, 4], rows.Select(r => r.GetProperty("rank").GetInt32()));
        var st = await app.As("student120001");
        Assert.DoesNotContain((await J(st.GetAsync("/api/results/mine"))).GetProperty("items").EnumerateArray(), r => S(r, "examinationId") == id);
        Assert.Equal(HttpStatusCode.NotFound, (await st.GetAsync("/api/results/" + S(rows[0], "id"))).StatusCode);
        await Assert409(h.PostAsJsonAsync($"/api/results/exams/{id}/publish", new { }));
        Assert.Equal(HttpStatusCode.Forbidden, (await (await app.As("phy.teacher")).PostAsJsonAsync($"/api/results/exams/{id}/verify", new { })).StatusCode);
        await Ok(h, $"/api/results/exams/{id}/verify"); await Ok(h, $"/api/results/exams/{id}/publish");
        Assert.Contains((await J(st.GetAsync("/api/results/mine"))).GetProperty("items").EnumerateArray(), r => S(r, "examinationId") == id);
        Assert.Equal("application/pdf", (await st.GetAsync($"/api/results/{S(rows[0], "id")}/scorecard")).Content.Headers.ContentType!.MediaType);
        foreach (var u in new[] { "", "/scorecard" }) Assert.Equal(HttpStatusCode.NotFound, (await st.GetAsync($"/api/results/{S(rows[1], "id")}{u}")).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await (await Helper).PostAsJsonAsync("/api/scanning/batches", new { examinationId = id })).StatusCode); // late scans need the Head
        foreach (var u in new[] { "export", "ranklist", "scorecards" }) Assert.Equal(HttpStatusCode.OK, (await h.GetAsync($"/api/results/exams/{id}/{u}")).StatusCode);
        Assert.Equal(4, (await J(h.GetAsync($"/api/analytics/exams/{id}"))).GetProperty("students").GetInt32());
    }
    [Fact]
    public async Task Key_revision_needs_approval_keeps_history_and_old_published_marks()
    {
        var id = await NewExamAsync(); var h = await Head; var keys = await KeysAsync(id); var sheets = await SheetsAsync(id); var batch = await BatchAsync(id);
        var a = Right(keys["A"]); a[0] = a[0] == "A" ? "B" : "A"; // question 1 wrong
        await ScanAsync(batch, new(Qr(sheets[0]), "120001", "A", a));
        await J(h.PostAsJsonAsync($"/api/results/exams/{id}/evaluate", new { })); await Ok(h, $"/api/results/exams/{id}/verify"); await Ok(h, $"/api/results/exams/{id}/publish");
        var line = keys["A"][1];
        Assert.Equal(HttpStatusCode.Forbidden, (await (await Helper).PostAsJsonAsync($"/api/exams/{id}/keys/revise", new { })).StatusCode);
        var t = await app.As("phy.teacher");
        var v = (await J(t.PostAsJsonAsync($"/api/exams/{id}/keys/revise", new { reason = "Wrong key", changes = new[] { new { questionId = S(line, "questionId"), correctOptions = "", disposition = "Bonus" } } }))).GetProperty("version").GetInt32();
        Assert.Equal(HttpStatusCode.Forbidden, (await t.PostAsJsonAsync($"/api/exams/{id}/keys/{v}/approve", new { })).StatusCode);
        await Assert409(t.PostAsJsonAsync($"/api/exams/{id}/keys/revise", new { reason = "Again", changes = new[] { new { questionId = S(line, "questionId"), correctOptions = "A", disposition = "Normal" } } }));
        Assert.False((await J(h.GetAsync($"/api/results/exams/{id}/readiness"))).GetProperty("newerKeyThanRun").GetBoolean()); // not approved yet
        await Ok(h, $"/api/exams/{id}/keys/{v}/approve");
        await J(h.PostAsJsonAsync($"/api/results/exams/{id}/evaluate", new { }), HttpStatusCode.BadRequest);
        await J(h.PostAsJsonAsync($"/api/results/exams/{id}/evaluate", new { reason = "Key revised" }));
        var st = await app.As("student120001");
        decimal Mine(JsonElement p) => p.GetProperty("items").EnumerateArray().Single(r => S(r, "examinationId") == id).GetProperty("totalMarks").GetDecimal();
        Assert.Equal(35m, Mine(await J(st.GetAsync("/api/results/mine"))));
        Assert.Equal(40m, (await First(h, $"/api/results/exams/{id}")).GetProperty("totalMarks").GetDecimal());
        await Ok(h, $"/api/results/exams/{id}/verify"); await Ok(h, $"/api/results/exams/{id}/publish");
        Assert.Equal(40m, Mine(await J(st.GetAsync("/api/results/mine"))));
        var runs = await J(h.GetAsync($"/api/results/exams/{id}/runs"));
        Assert.Equal(["Published", "Superseded"], runs.EnumerateArray().Select(r => S(r, "status")));
        Assert.Equal(35m, (await First(h, $"/api/results/exams/{id}?runId={S(runs[1], "id")}")).GetProperty("totalMarks").GetDecimal());
    }
    [Fact]
    public async Task A_changed_option_is_translated_for_every_set()
    {
        var id = await NewExamAsync(); var h = await Head; var keys = await KeysAsync(id);
        var q = keys["A"][3]; var qid = S(q, "questionId"); var want = S(q, "originalOptions") == "A" ? "C" : "A";
        var v = (await J(h.PostAsJsonAsync($"/api/exams/{id}/keys/revise", new { reason = "fix", changes = new[] { new { questionId = qid, correctOptions = want, disposition = "Normal" } } }))).GetProperty("version").GetInt32();
        await Ok(h, $"/api/exams/{id}/keys/{v}/approve");
        foreach (var (set, lines) in await KeysAsync(id))
        {
            Assert.Equal(want, S(lines.Values.Single(l => S(l, "questionId") == qid), "originalOptions"));
            foreach (var l in lines.Values.Where(l => S(l, "questionId") != qid)) Assert.Equal(S(keys[set][l.GetProperty("position").GetInt32()], "correctOptions"), S(l, "correctOptions"));
        }
    }
    [Fact]
    public async Task Uncertain_marks_wait_for_a_person_and_helper_changes_wait_for_the_head()
    {
        var id = await NewExamAsync(); var h = await Head; var n = await Helper; var keys = await KeysAsync(id); var sheets = await SheetsAsync(id); var batch = await BatchAsync(id);
        var a = Right(keys["A"]); a[4] = "?";
        var r = await ScanAsync(batch, new(Qr(sheets[0]), "120001", "A", a));
        Assert.Equal("NeedsReview", S(r, "status"));
        await Assert409(h.PostAsJsonAsync($"/api/results/exams/{id}/evaluate", new { }));
        var rid = S(r, "id");
        await J(n.PostAsJsonAsync($"/api/scanning/results/{rid}/corrections", new { field = "Q5", value = "B", reason = "" }), HttpStatusCode.BadRequest);
        await J(n.PostAsJsonAsync($"/api/scanning/results/{rid}/corrections", new { field = "Q5", value = "E", reason = "x" }), HttpStatusCode.BadRequest);
        Assert.Equal("PendingApproval", S(await J(n.PostAsJsonAsync($"/api/scanning/results/{rid}/corrections", new { field = "Q5", value = S(keys["A"][5], "correctOptions"), reason = "Seen on paper" })), "status"));
        var d = await J(h.GetAsync("/api/scanning/results/" + rid));
        Assert.Equal("Ambiguous", S(d.GetProperty("responses")[4], "finalClass")); // nothing changed yet
        var rev = S(d.GetProperty("reviews")[0], "id");
        Assert.Equal(HttpStatusCode.Forbidden, (await n.PostAsJsonAsync($"/api/scanning/reviews/{rev}/approve", new { })).StatusCode);
        await Ok(h, $"/api/scanning/reviews/{rev}/approve");
        d = await J(h.GetAsync("/api/scanning/results/" + rid));
        Assert.Equal("Processed", S(d.GetProperty("result"), "status"));
        Assert.Equal(("Nitisha Bhensdadiya", "Maulik Sir", "Seen on paper"), (S(d.GetProperty("reviews")[0], "reviewerName"), S(d.GetProperty("reviews")[0], "approverName"), S(d.GetProperty("reviews")[0], "reason")));
        Assert.Equal("", S(d.GetProperty("responses")[4], "detectedOptions")); // what the machine saw is kept
        await J(h.PostAsJsonAsync($"/api/results/exams/{id}/evaluate", new { }));
        Assert.Equal(40m, (await First(h, $"/api/results/exams/{id}")).GetProperty("totalMarks").GetDecimal());
    }
    [Fact]
    public async Task Rescans_never_make_a_second_result()
    {
        var id = await NewExamAsync(); var h = await Head; var keys = await KeysAsync(id); var sheets = await SheetsAsync(id); var batch = await BatchAsync(id);
        var scan = new FakeScan(Qr(sheets[0]), "120001", "A", Right(keys["A"]), Salt: 987654);
        Assert.Equal("Processed", S(await ScanAsync(batch, scan), "status"));
        Assert.Equal("Duplicate", S(await ScanAsync(batch, scan, false), "status")); // the very same file
        var second = await ScanAsync(batch, scan with { Salt = 987655 }); // a new picture of the same sheet
        Assert.Equal("Duplicate", S(second, "status"));
        Assert.Equal(1, (await J(h.GetAsync($"/api/scanning/results?f_examinationId={id}&f_isActive=true"))).GetProperty("total").GetInt32());
        Assert.Equal(HttpStatusCode.Forbidden, (await (await Helper).PostAsJsonAsync($"/api/scanning/results/{S(second, "id")}/use-instead", new { reason = "x" })).StatusCode);
        await Ok(h, $"/api/scanning/results/{S(second, "id")}/use-instead", new { reason = "Clearer" });
        Assert.Equal(1, (await J(h.GetAsync($"/api/scanning/results?f_examinationId={id}&f_isActive=true"))).GetProperty("total").GetInt32());
        await J(h.PostAsJsonAsync($"/api/results/exams/{id}/evaluate", new { }));
        Assert.Equal(1, (await J(h.GetAsync($"/api/results/exams/{id}"))).GetProperty("total").GetInt32());
    }
    [Fact]
    public async Task Roll_number_and_set_problems_are_caught()
    {
        var id = await NewExamAsync(); var h = await Head; var keys = await KeysAsync(id); var batchSheets = await SheetsAsync(id, new { preprinted = false, blankCount = 9 }); var batch = await BatchAsync(id);
        var right = Right(keys["A"]); var k = 0;
        async Task<(string Status, string Problem, string Id)> Go(string roll, string set) { var r = await ScanAsync(batch, new(Qr(batchSheets[k++]), roll, set, right)); return (S(r, "status"), S(r, "problem"), S(r, "id")); }
        Assert.Equal("Processed", (await Go("120001", "A")).Status);
        Assert.Contains("No student", (await Go("999999", "A")).Problem);
        Assert.Contains("not clear", (await Go("12?002", "A")).Problem);
        Assert.Contains("blank", (await Go("______", "A")).Problem);
        Assert.Contains("set bubble", (await Go("120003", "")).Problem);
        Assert.Contains("does not exist", (await Go("120004", "Z")).Problem);
        Assert.Contains("Another sheet", (await Go("120001", "B")).Problem);
        Assert.Contains("not on the list", (await Go("110001", "A")).Problem); // another class
        Assert.Equal("Failed", S(await ScanAsync(batch, new(null, "", "", [], true)), "status"));
        Assert.Contains("QR", S(await ScanAsync(batch, new(null, "120009", "A", right)), "problem"));
        var other = await NewExamAsync(); var os = await SheetsAsync(other);
        Assert.Contains("another examination", S(await ScanAsync(batch, new(Qr(os[0]), "120001", "A", right)), "problem"));
        // Settle one: the typed roll number must exist.
        var bad = await First(h, $"/api/scanning/results?f_examinationId={id}&f_detectedRoll=999999");
        await J(h.PostAsJsonAsync($"/api/scanning/results/{S(bad, "id")}/corrections", new { field = "ROLL", value = "888888", reason = "x" }), HttpStatusCode.BadRequest);
        await J(h.PostAsJsonAsync($"/api/scanning/results/{S(bad, "id")}/corrections", new { field = "ROLL", value = "120010", reason = "Name on the sheet" }));
        var fixed_ = (await J(h.GetAsync($"/api/scanning/results/{S(bad, "id")}"))).GetProperty("result");
        Assert.Equal(("Processed", "120010"), (S(fixed_, "status"), S(fixed_, "rollNumber")));
    }
    [Fact]
    public async Task A_preprinted_sheet_with_a_different_roll_or_set_is_stopped()
    {
        var id = await NewExamAsync(); var keys = await KeysAsync(id); var sheets = await SheetsAsync(id); var batch = await BatchAsync(id);
        Assert.Contains("does not match", S(await ScanAsync(batch, new(Qr(sheets[0]), "120002", "A", Right(keys["A"]))), "problem"));
        Assert.Contains("set A", S(await ScanAsync(batch, new(Qr(sheets[4]), S(sheets[4], "rollNumber"), "C", Right(keys["A"]))), "problem"));
    }
    [Fact]
    public async Task Unapproved_keys_block_marking()
    {
        var id = await NewExamAsync(approveKey: false); var h = await Head; var sheets = await SheetsAsync(id); var batch = await BatchAsync(id);
        await ScanAsync(batch, new(Qr(sheets[0]), "120001", "A", Enumerable.Repeat("A", 10).ToArray()));
        await Assert409(h.PostAsJsonAsync($"/api/results/exams/{id}/evaluate", new { }));
    }
    [Fact]
    public async Task The_database_itself_refuses_two_active_results()
    {
        var id = await NewExamAsync(); var h = await Head; var keys = await KeysAsync(id); var sheets = await SheetsAsync(id); var batch = await BatchAsync(id);
        await ScanAsync(batch, new(Qr(sheets[0]), "120001", "A", Right(keys["A"])));
        // Pressing the button twice at the same moment must not create two current runs.
        var two = await Task.WhenAll(h.PostAsJsonAsync($"/api/results/exams/{id}/evaluate", new { reason = "x" }), h.PostAsJsonAsync($"/api/results/exams/{id}/evaluate", new { reason = "y" }));
        Assert.Contains(two, r => r.IsSuccessStatusCode);
        using var s = app.Services.CreateScope(); var db = s.ServiceProvider.GetRequiredService<AppDbContext>(); var eid = Guid.Parse(id);
        Assert.Equal(1, await db.EvaluationRuns.CountAsync(r => r.ExaminationId == eid && r.IsCurrent)); Assert.Equal(1, await db.StudentResults.CountAsync(r => r.ExaminationId == eid && r.IsActive));
        var row = await db.StudentResults.AsNoTracking().FirstAsync(r => r.ExaminationId == eid && r.IsActive);
        var copy = new StudentResult { EvaluationRunId = row.EvaluationRunId, ExaminationId = eid, StudentId = row.StudentId, PaperSetId = row.PaperSetId, AnswerKeyId = row.AnswerKeyId };
        db.StudentResults.Add(copy);
        await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
    }
    [Fact]
    public async Task Used_patterns_get_a_new_version()
    {
        var h = await Head;
        var p = await First(h, "/api/exam-patterns?f_year=2026&f_examTypeCode=GUJCET"); var year = await First(h, "/api/academic-years"); var cls = await First(h, "/api/classes?f_standard=12");
        var e = await J(h.PostAsJsonAsync("/api/exams", new { name = "GUJCET M", examTypeId = S(p, "examTypeId"), patternVersionId = S(p, "id"), paperCode = "M", academicYearId = S(year, "id"), classId = S(cls, "id"), examDate = "2027-02-01", medium = "English", numberOfSets = 2, easyPercent = 30, mediumPercent = 50, hardPercent = 20, studentGroups = "A,AB" }), HttpStatusCode.Created);
        Assert.Equal((40, 60, 40m), (e.GetProperty("exam").GetProperty("totalQuestions").GetInt32(), e.GetProperty("exam").GetProperty("durationMinutes").GetInt32(), e.GetProperty("exam").GetProperty("totalMarks").GetDecimal()));
        Assert.Equal(0.25m, e.GetProperty("subjects")[0].GetProperty("negativeMarks").GetDecimal());
        var body = JsonSerializer.Deserialize<Dictionary<string, object>>(p.GetRawText())!;
        var next = await J(h.PutAsJsonAsync("/api/exam-patterns/" + S(p, "id"), body));
        Assert.NotEqual(S(p, "id"), S(next, "id")); Assert.Equal(p.GetProperty("patternVersion").GetInt32() + 1, next.GetProperty("patternVersion").GetInt32());
        Assert.Equal(S(p, "id"), S(await J(h.GetAsync("/api/exams/" + S(e.GetProperty("exam"), "id"))), "patternVersionId"));
    }
    [Fact]
    public async Task Neet_pattern_is_180_questions_720_marks()
    {
        var h = await Head; var p = await First(h, "/api/exam-patterns?f_examTypeCode=NEET");
        var sec = p.GetProperty("sections").EnumerateArray().ToList();
        Assert.Equal((180, 720m), (sec.Sum(s => s.GetProperty("questionCount").GetInt32()), sec.Sum(s => s.GetProperty("questionCount").GetInt32() * s.GetProperty("positiveMarks").GetDecimal())));
        Assert.All(sec, s => Assert.Equal((1m, 180), (s.GetProperty("negativeMarks").GetDecimal(), s.GetProperty("paperDurationMinutes").GetInt32())));
    }
    [Fact]
    public async Task Important_actions_are_in_the_audit_log_without_secrets()
    {
        var id = await NewExamAsync(); var h = await Head;
        var log = (await J(h.GetAsync("/api/audit-logs?pageSize=200"))).GetRawText();
        foreach (var a in new[] { "\"Approve\"", "\"GenerateSets\"", "\"ApproveKey\"", "\"Login\"" }) Assert.Contains(a, log);
        Assert.DoesNotContain("AQAAAA", log); // the start of every password hash
        Assert.False((await h.DeleteAsync("/api/audit-logs")).IsSuccessStatusCode); // nobody can delete it
        Assert.NotEmpty(id);
    }
}
