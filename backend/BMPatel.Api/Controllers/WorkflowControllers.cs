using BMPatel.Application.Analytics;
using BMPatel.Application.Common;
using BMPatel.Application.Documents;
using BMPatel.Application.Exams;
using BMPatel.Application.Omr;
using BMPatel.Application.Questions;
using BMPatel.Application.Results;
using BMPatel.Application.Scanning;
using BMPatel.Domain.Entities;
using BMPatel.Domain.Security;
using BMPatel.Domain.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace BMPatel.Api.Controllers;

[Route("api/questions")]
public class QuestionsController(QuestionService s, IFileStorage files) : ApiBase
{
    [HttpGet, Has(Perms.QuestionsView)] public Task<PagedResult<QuestionRow>> List(CancellationToken ct) => s.ListAsync(Paging(), ct);
    [HttpGet("export"), Has(Perms.QuestionsView)] public async Task<IActionResult> Export(CancellationToken ct) => Excel(await s.ExportAsync(Paging(), ct), "question-bank");
    [HttpGet("{id:guid}"), Has(Perms.QuestionsView)] public Task<QuestionDetail> Get(Guid id, CancellationToken ct) => s.GetAsync(id, ct);
    [HttpPost, Has(Perms.QuestionsCreate)] public async Task<IActionResult> Create(QuestionInput i, CancellationToken ct) { var r = await s.CreateAsync(i, ct); return CreatedAtAction(nameof(Get), new { id = r.Question.Id }, r); }
    [HttpPut("{id:guid}"), Has(Perms.QuestionsCreate)] public Task<QuestionDetail> Update(Guid id, QuestionInput i, CancellationToken ct) => s.UpdateAsync(id, i, ct);
    [HttpDelete("{id:guid}"), Has(Perms.QuestionsCreate)] public async Task<IActionResult> Delete(Guid id, CancellationToken ct) { await s.DeleteAsync(id, ct); return NoContent(); }
    [HttpPost("status"), Has(Perms.QuestionsCreate, Perms.QuestionsReview, Perms.QuestionsApprove)] public async Task<object> Move(StatusInput i, CancellationToken ct) => new { moved = await s.MoveAsync(i, ct) };
    [HttpGet("{id:guid}/image"), Has(Perms.QuestionsView)] public async Task<IActionResult> Picture(Guid id, string? option, CancellationToken ct) => Image(files, await s.ImagePathAsync(id, option, ct));
    [HttpPost("{id:guid}/image"), Has(Perms.QuestionsCreate)] public async Task<IActionResult> SetPicture(Guid id, string? option, IFormFile file, CancellationToken ct) { var (n, c) = await CheckImageAsync(file, ct); await s.SetImageAsync(id, option, n, c, ct); return NoContent(); }
    [HttpDelete("{id:guid}/image"), Has(Perms.QuestionsCreate)] public async Task<IActionResult> RemovePicture(Guid id, string? option, CancellationToken ct) { await s.RemoveImageAsync(id, option, ct); return NoContent(); }
    [HttpGet("import-template"), Has(Perms.QuestionsCreate)] public IActionResult Template() => Excel(s.ImportTemplate(), "questions-import-template");
    [HttpPost("import"), Has(Perms.QuestionsCreate), RequestSizeLimit(20_000_000)] public async Task<ImportResult> Import(IFormFile file, CancellationToken ct) { await using var f = file.OpenReadStream(); return await s.ImportAsync(f, ct); }
}

[Route("api/exams")]
public class ExamsController(ExamService s, PaperService papers, OmrService omr) : ApiBase
{
    [HttpGet, Has(Perms.ExamsView)] public Task<PagedResult<ExamRow>> List(CancellationToken ct) => s.ListAsync(Paging(), ct);
    [HttpGet("export"), Has(Perms.ExamsView)] public async Task<IActionResult> Export(CancellationToken ct) => Excel(await s.ExportAsync(Paging(), ct), "examinations");
    [HttpGet("{id:guid}"), Has(Perms.ExamsView)] public Task<ExamDetail> Get(Guid id, CancellationToken ct) => s.GetAsync(id, ct);
    [HttpPost, Has(Perms.ExamsCreate)] public async Task<IActionResult> Create(ExamInput i, CancellationToken ct) { var r = await s.CreateAsync(i, ct); return CreatedAtAction(nameof(Get), new { id = r.Exam.Id }, r); }
    [HttpPut("{id:guid}"), Has(Perms.ExamsCreate)] public Task<ExamDetail> Update(Guid id, ExamInput i, CancellationToken ct) => s.UpdateAsync(id, i, ct);
    [HttpDelete("{id:guid}"), Has(Perms.ExamsCreate)] public async Task<IActionResult> Delete(Guid id, CancellationToken ct) { await s.DeleteAsync(id, ct); return NoContent(); }
    // designer
    [HttpGet("{id:guid}/designer"), Has(Perms.ExamsCreate, Perms.ExamsApprove)] public Task<List<DesignerSection>> Designer(Guid id, CancellationToken ct) => s.DesignerAsync(id, ct);
    [HttpGet("{id:guid}/sections/{sectionId:guid}/candidates"), Has(Perms.ExamsCreate)] public Task<PagedResult<DesignerQuestion>> Candidates(Guid id, Guid sectionId, CancellationToken ct) => s.CandidatesAsync(id, sectionId, Paging(), ct);
    [HttpPut("{id:guid}/section"), Has(Perms.ExamsCreate)] public async Task<IActionResult> SaveSection(Guid id, SectionQuestionsInput i, CancellationToken ct) { await s.SaveSectionAsync(id, i, ct); return NoContent(); }
    [HttpPost("{id:guid}/autofill"), Has(Perms.ExamsCreate)] public async Task<object> AutoFill(Guid id, bool replace, CancellationToken ct) => new { warnings = await s.AutoFillAsync(id, replace, ct) };
    [HttpGet("{id:guid}/fill-stock"), Has(Perms.ExamsCreate)] public Task<List<FillStock>> FillStock(Guid id, CancellationToken ct) => s.FillStockAsync(id, ct);
    [HttpPost("{id:guid}/random-fill"), Has(Perms.ExamsCreate)] public async Task<object> RandomFill(Guid id, RandomFillInput i, CancellationToken ct) => new { warnings = await s.RandomFillAsync(id, i, ct) };
    [HttpPut("{id:guid}/template"), Has(Perms.ExamsCreate, Perms.ExamsApprove)] public async Task<IActionResult> Template(Guid id, Guid versionId, CancellationToken ct) { await s.SetTemplateAsync(id, versionId, ct); return NoContent(); }
    // approval
    [HttpPost("{id:guid}/submit"), Has(Perms.ExamsCreate)] public async Task<IActionResult> Submit(Guid id, CancellationToken ct) { await s.SubmitAsync(id, ct); return NoContent(); }
    [HttpPost("{id:guid}/approve"), Has(Perms.ExamsApprove)] public async Task<IActionResult> Approve(Guid id, CancellationToken ct) { await s.ApproveAsync(id, ct); return NoContent(); }
    [HttpPost("{id:guid}/reopen"), Has(Perms.ExamsApprove)] public async Task<IActionResult> Reopen(Guid id, ReasonInput i, CancellationToken ct) { await s.ReopenAsync(id, i.Reason, ct); return NoContent(); }
    [HttpPost("{id:guid}/cancel"), Has(Perms.ExamsApprove)] public async Task<IActionResult> Cancel(Guid id, ReasonInput i, CancellationToken ct) { await s.CancelAsync(id, i.Reason, ct); return NoContent(); }
    [HttpPost("{id:guid}/sets"), Has(Perms.ExamsApprove)] public async Task<IActionResult> Generate(Guid id, ReasonInput i, CancellationToken ct) { await s.GenerateSetsAsync(id, i.Reason, ct); return NoContent(); }
    [HttpGet("{id:guid}/sets/verify"), Has(Perms.ExamsApprove)] public Task<Dictionary<string, bool>> Verify(Guid id, CancellationToken ct) => s.VerifySetsAsync(id, ct);
    [HttpGet("{id:guid}/sets/{setId:guid}/questions"), Has(Perms.KeysView)] public Task<List<SetQuestionDto>> SetQuestions(Guid id, Guid setId, CancellationToken ct) => s.SetQuestionsAsync(id, setId, ct);
    // answer keys
    [HttpGet("{id:guid}/keys"), Has(Perms.KeysView)] public Task<List<KeySetDto>> Keys(Guid id, int? version, CancellationToken ct) => s.KeysAsync(id, version, ct);
    [HttpPost("{id:guid}/keys/{version:int}/approve"), Has(Perms.KeysApprove)] public async Task<IActionResult> ApproveKeys(Guid id, int version, CancellationToken ct) { await s.ApproveKeysAsync(id, version, ct); return NoContent(); }
    [HttpPost("{id:guid}/keys/{version:int}/reject"), Has(Perms.KeysApprove)] public async Task<IActionResult> RejectKeys(Guid id, int version, ReasonInput i, CancellationToken ct) { await s.RejectKeysAsync(id, version, i.Reason, ct); return NoContent(); }
    [HttpPost("{id:guid}/keys/revise"), Has(Perms.KeysRevise)] public async Task<object> Revise(Guid id, KeyRevisionInput i, CancellationToken ct) => new { version = await s.ReviseKeysAsync(id, i, ct) };
    // printing
    [HttpGet("{id:guid}/sets/{setId:guid}/pdf"), Has(Perms.ExamsView)] public async Task<IActionResult> PaperPdf(Guid id, Guid setId, PaperKind kind, CancellationToken ct) { var (b, n) = await papers.PdfAsync(id, setId, kind, ct); return Pdf(b, n); }
    [HttpGet("{id:guid}/package"), Has(Perms.ExamsView)] public async Task<IActionResult> Package(Guid id, bool answers, CancellationToken ct) => File(await papers.PackageAsync(id, answers, ct), "application/zip", answers ? "papers-with-answers.zip" : "papers.zip");
    [HttpPost("{id:guid}/printed"), Has(Perms.PapersPrint)] public async Task<IActionResult> Printed(Guid id, CancellationToken ct) { await papers.MarkPrintedAsync(id, ct); return NoContent(); }
    // OMR sheets
    [HttpGet("{id:guid}/sheets"), Has(Perms.OmrPrint, Perms.ScanView)] public Task<PagedResult<SheetRow>> Sheets(Guid id, CancellationToken ct) => omr.SheetsAsync(id, Paging(), ct);
    [HttpGet("{id:guid}/sheets/export"), Has(Perms.OmrPrint, Perms.ScanView)] public async Task<IActionResult> SheetsExport(Guid id, CancellationToken ct) => Excel(await omr.SheetsExportAsync(id, Paging(), ct), "omr-sheets");
    [HttpPost("{id:guid}/sheets"), Has(Perms.OmrPrint)] public async Task<object> GenerateSheets(Guid id, GenerateSheetsInput i, CancellationToken ct) => new { created = await omr.GenerateAsync(id, i, ct) };
    [HttpGet("{id:guid}/sheets/pdf"), Has(Perms.OmrPrint)] public async Task<IActionResult> SheetsPdf(Guid id, Guid? batchId, Guid? sheetId, bool? preprinted, CancellationToken ct) => Pdf(await omr.PdfAsync(id, batchId, sheetId, preprinted, ct), "omr-sheets.pdf");
    [HttpPost("{id:guid}/sheets/{sheetId:guid}/void"), Has(Perms.OmrPrint)] public async Task<IActionResult> VoidSheet(Guid id, Guid sheetId, ReasonInput i, CancellationToken ct) { await omr.VoidAsync(id, sheetId, i.Reason, ct); return NoContent(); }
}

[Route("api/omr-templates")]
public class OmrTemplatesController(OmrService s) : ApiBase
{
    [HttpGet, Has(Perms.OmrTemplates, Perms.OmrPrint, Perms.ExamsCreate)] public Task<PagedResult<TemplateRow>> List(CancellationToken ct) => s.ListAsync(Paging(), ct);
    [HttpGet("export"), Has(Perms.OmrTemplates)] public async Task<IActionResult> Export(CancellationToken ct) => Excel(await s.ExportAsync(Paging(), ct), "omr-templates");
    [HttpGet("options"), Has(Perms.ExamsView)] public Task<List<TemplateOption>> Options(CancellationToken ct) => s.OptionsAsync(ct);
    [HttpGet("{id:guid}"), Has(Perms.OmrTemplates, Perms.OmrPrint)] public Task<TemplateRow> Get(Guid id, CancellationToken ct) => s.GetAsync(id, ct);
    [HttpPost, Has(Perms.OmrTemplates)] public async Task<IActionResult> Create(TemplateInput i, CancellationToken ct) { var r = await s.CreateAsync(i, ct); return CreatedAtAction(nameof(Get), new { id = r.Id }, r); }
    [HttpPut("{id:guid}"), Has(Perms.OmrTemplates)] public Task<TemplateRow> Update(Guid id, TemplateInput i, CancellationToken ct) => s.UpdateAsync(id, i, ct);
    [HttpDelete("{id:guid}"), Has(Perms.OmrTemplates)] public async Task<IActionResult> Delete(Guid id, CancellationToken ct) { await s.DeleteAsync(id, ct); return NoContent(); }
    [HttpPost("preview"), Has(Perms.OmrTemplates)] public OmrLayout Preview(TemplateInput i) => OmrService.Preview(i);
    [HttpGet("versions/{versionId:guid}/layout"), Has(Perms.OmrTemplates, Perms.OmrPrint, Perms.ScanView)] public Task<OmrLayout> Layout(Guid versionId, CancellationToken ct) => s.LayoutAsync(versionId, ct);
    [HttpGet("versions/{versionId:guid}/sample"), Has(Perms.OmrTemplates, Perms.OmrPrint)] public async Task<IActionResult> Sample(Guid versionId, CancellationToken ct) => Pdf(await s.SamplePdfAsync(versionId, ct), "omr-sample.pdf");
}

[Route("api/scanning")]
public class ScanningController(ScanService s, IFileStorage files, IOmrWorker worker) : ApiBase
{
    [HttpGet("status"), Has(Perms.ScanView)] public async Task<object> Status(CancellationToken ct) => new { workerOnline = await worker.HealthyAsync(ct) };
    [HttpGet("batches"), Has(Perms.ScanView)] public Task<PagedResult<BatchRow>> Batches(CancellationToken ct) => s.BatchesAsync(Paging(), ct);
    [HttpGet("batches/export"), Has(Perms.ScanView)] public async Task<IActionResult> BatchesExport(CancellationToken ct) => Excel(await s.BatchesExportAsync(Paging(), ct), "scan-batches");
    [HttpPost("batches"), Has(Perms.ScanUpload)] public Task<BatchRow> Create(BatchInput i, CancellationToken ct) => s.CreateBatchAsync(i, ct);
    [HttpGet("batches/{id:guid}"), Has(Perms.ScanView)] public Task<BatchRow> Batch(Guid id, CancellationToken ct) => s.BatchAsync(id, ct);
    [HttpGet("batches/{id:guid}/files"), Has(Perms.ScanView)] public Task<List<FileRow>> Files(Guid id, CancellationToken ct) => s.FilesAsync(id, ct);
    [HttpPost("batches/{id:guid}/close"), Has(Perms.ScanUpload)] public async Task<IActionResult> Close(Guid id, CancellationToken ct) { await s.CloseBatchAsync(id, ct); return NoContent(); }
    [HttpPost("batches/{id:guid}/files"), Has(Perms.ScanUpload), RequestSizeLimit(300_000_000)]
    public async Task<List<FileRow>> Upload(Guid id, List<IFormFile> uploads, CancellationToken ct)
    {
        if (uploads.Count == 0) throw new FieldErrorException("files", "Choose at least one file.");
        var list = new List<FileRow>();
        foreach (var f in uploads) { using var ms = new MemoryStream(); await f.CopyToAsync(ms, ct); list.Add(await s.AddFileAsync(id, f.FileName, ms.ToArray(), ct)); }
        return list;
    }
    [HttpPost("files/{id:guid}/retry"), Has(Perms.ScanUpload)] public async Task<IActionResult> Retry(Guid id, CancellationToken ct) { await s.RetryFileAsync(id, ct); return NoContent(); }
    [HttpGet("results"), Has(Perms.ScanView)] public Task<PagedResult<ResultRow>> Results(CancellationToken ct) => s.ResultsAsync(Paging(), ct);
    [HttpGet("results/export"), Has(Perms.ScanView)] public async Task<IActionResult> ResultsExport(CancellationToken ct) => Excel(await s.ResultsExportAsync(Paging(), ct), "scanned-sheets");
    [HttpGet("results/{id:guid}"), Has(Perms.ScanView)] public Task<ResultDetail> Result(Guid id, CancellationToken ct) => s.ResultAsync(id, ct);
    [HttpGet("results/{id:guid}/image"), Has(Perms.ScanView)] public async Task<IActionResult> Picture(Guid id, bool original, CancellationToken ct) => Image(files, await s.ImagePathAsync(id, original, ct));
    [HttpPost("results/{id:guid}/corrections"), Has(Perms.ScanReview)] public async Task<object> Correct(Guid id, CorrectionInput i, CancellationToken ct) => new { status = await s.CorrectAsync(id, i, ct) };
    [HttpPost("reviews/{id:guid}/approve"), Has(Perms.ScanApprove)] public async Task<IActionResult> Approve(Guid id, CancellationToken ct) { await s.DecideReviewAsync(id, true, null, ct); return NoContent(); }
    [HttpPost("reviews/{id:guid}/reject"), Has(Perms.ScanApprove)] public async Task<IActionResult> Reject(Guid id, ReasonInput i, CancellationToken ct) { await s.DecideReviewAsync(id, false, i.Reason, ct); return NoContent(); }
    [HttpPost("exceptions/{id:guid}/accept"), Has(Perms.ScanReview)] public async Task<IActionResult> Accept(Guid id, ResolveInput i, CancellationToken ct) { await s.AcceptExceptionAsync(id, i, ct); return NoContent(); }
    [HttpPost("results/{id:guid}/use-instead"), Has(Perms.ScanApprove)] public async Task<IActionResult> UseInstead(Guid id, ResolveInput i, CancellationToken ct) { await s.UseInsteadAsync(id, i, ct); return NoContent(); }
    [HttpPost("results/{id:guid}/reject"), Has(Perms.ScanReview)] public async Task<IActionResult> RejectResult(Guid id, ResolveInput i, CancellationToken ct) { await s.RejectResultAsync(id, i, ct); return NoContent(); }
    [HttpPost("results/{id:guid}/reprocess"), Has(Perms.ScanUpload)] public async Task<IActionResult> Reprocess(Guid id, CancellationToken ct) { await s.ReprocessAsync(id, ct); return NoContent(); }
}

[Route("api/results")]
public class ResultsController(ResultService s) : ApiBase
{
    [HttpGet("exams/{examId:guid}/readiness"), Has(Perms.ResultsView)] public Task<Readiness> Ready(Guid examId, CancellationToken ct) => s.ReadinessAsync(examId, ct);
    [HttpPost("exams/{examId:guid}/evaluate"), Has(Perms.ResultsEvaluate)] public async Task<object> Evaluate(Guid examId, EvaluateInput i, CancellationToken ct) => new { runId = await s.EvaluateAsync(examId, i, ct) };
    [HttpPost("exams/{examId:guid}/verify"), Has(Perms.ResultsVerify)] public async Task<IActionResult> Verify(Guid examId, ReasonInput i, CancellationToken ct) { await s.VerifyAsync(examId, i.Reason, ct); return NoContent(); }
    [HttpPost("exams/{examId:guid}/reject"), Has(Perms.ResultsVerify)] public async Task<IActionResult> Reject(Guid examId, ReasonInput i, CancellationToken ct) { await s.RejectAsync(examId, i.Reason, ct); return NoContent(); }
    [HttpPost("exams/{examId:guid}/publish"), Has(Perms.ResultsPublish)] public async Task<IActionResult> Publish(Guid examId, ReasonInput i, CancellationToken ct) { await s.PublishAsync(examId, i.Reason, ct); return NoContent(); }
    [HttpGet("exams/{examId:guid}/runs"), Has(Perms.ResultsView)] public Task<List<RunDto>> Runs(Guid examId, CancellationToken ct) => s.RunsAsync(examId, ct);
    [HttpGet("exams/{examId:guid}"), Has(Perms.ResultsView)] public Task<PagedResult<ResultListRow>> List(Guid examId, Guid? runId, CancellationToken ct) => s.ListAsync(examId, runId, Paging(), ct);
    [HttpGet("exams/{examId:guid}/export"), Has(Perms.ReportsExport)] public async Task<IActionResult> Export(Guid examId, CancellationToken ct) => Excel(await s.ExportAsync(examId, Paging(), ct), "results");
    [HttpGet("exams/{examId:guid}/ranklist"), Has(Perms.ReportsExport)] public async Task<IActionResult> RankList(Guid examId, CancellationToken ct) => Pdf(await s.RankListPdfAsync(examId, ct), "rank-list.pdf");
    [HttpGet("exams/{examId:guid}/scorecards"), Has(Perms.ReportsExport)] public async Task<IActionResult> Scorecards(Guid examId, Guid? batchId, CancellationToken ct) => Pdf(await s.ScorecardsAsync(examId, batchId, ct), "scorecards.pdf");
    [HttpGet("series"), Has(Perms.ResultsView)] public Task<List<string>> SeriesNames(CancellationToken ct) => s.SeriesNamesAsync(ct);
    [HttpGet("series/table"), Has(Perms.ResultsView)] public async Task<object> Series(string name, CancellationToken ct) { var (h, r) = await s.SeriesAsync(name, ct); return new { headers = h, rows = r }; }
    [HttpGet("series/export"), Has(Perms.ReportsExport)] public async Task<IActionResult> SeriesExport(string name, [FromServices] IExcelService x, CancellationToken ct) { var (h, r) = await s.SeriesAsync(name, ct); return Excel(x.Export("Series", name, h, r.Select(v => (IReadOnlyList<object?>)v.Select(c => decimal.TryParse(c, System.Globalization.CultureInfo.InvariantCulture, out var d) ? (object)d : c).ToList())), "series-result"); }
    [HttpGet("mine"), Has(Perms.SelfResults)] public Task<PagedResult<ResultListRow>> Mine(CancellationToken ct) => s.MineAsync(Paging(), ct);
    [HttpGet("{id:guid}"), Has(Perms.ResultsView, Perms.SelfResults)] public Task<ResultView> Get(Guid id, CancellationToken ct) => s.ViewAsync(id, ct);
    [HttpGet("{id:guid}/scorecard"), Has(Perms.ResultsView, Perms.SelfResults)] public async Task<IActionResult> Scorecard(Guid id, CancellationToken ct) { var (b, n) = await s.ScorecardAsync(id, ct); return Pdf(b, n); }
}

[Route("api/analytics")]
public class AnalyticsController(AnalyticsService s) : ApiBase
{
    [HttpGet("dashboard"), Has(Perms.DashboardView)] public Task<DashboardDto> Dashboard(CancellationToken ct) => s.DashboardAsync(ct);
    [HttpGet("exams/{examId:guid}"), Has(Perms.AnalyticsView)] public Task<ExamAnalytics> Exam(Guid examId, CancellationToken ct) => s.ExamAsync(examId, ct);
    [HttpGet("compare"), Has(Perms.AnalyticsView)] public Task<List<ComparePoint>> Compare(Guid? classId, Guid? examTypeId, CancellationToken ct) => s.CompareAsync(classId, examTypeId, ct);
    [HttpGet("students/{studentId:guid}/progress"), Has(Perms.AnalyticsView, Perms.SelfResults)] public Task<List<ProgressPoint>> Progress(Guid studentId, CancellationToken ct) => s.ProgressAsync(studentId, false, ct);
}

public class AuditRow
{
    public Guid Id { get; init; }
    [Col("Time")] public DateTime At { get; init; }
    [Col("User")] public string UserName { get; init; } = "";
    [Col("Action")] public string Action { get; init; } = "";
    [Col("Record type")] public string EntityType { get; init; } = "";
    [Col("Record")] public string? EntityId { get; init; }
    [Col("Summary")] public string? Summary { get; init; }
    public string? Changes { get; init; }
    [Col("IP address")] public string? IpAddress { get; init; }
}
public record SettingDto(Guid Id, string Key, string Value, string Group, string Label, string DataType, uint Version);
public class SettingInput { public string Value { get; set; } = ""; public uint? Version { get; set; } }

[Route("api")]
public class SystemController(IAppDbContext db, IExcelService excel, ICurrentUser me) : ApiBase
{
    private IQueryable<AuditRow> Audit() => db.Set<AuditLog>().AsNoTracking().Select(a => new AuditRow { Id = a.Id, At = a.At, UserName = a.UserName, Action = a.Action, EntityType = a.EntityType, EntityId = a.EntityId, Summary = a.Summary, Changes = a.Changes, IpAddress = a.IpAddress });
    private static readonly string[] Search = ["UserName", "Action", "EntityType", "Summary"];
    [HttpGet("audit-logs"), Has(Perms.AuditView)] public Task<PagedResult<AuditRow>> AuditLogs(CancellationToken ct) => Audit().PageAsync(Paging(), Search, "-at", ct);
    [HttpGet("audit-logs/export"), Has(Perms.AuditView)] public async Task<IActionResult> AuditExport(CancellationToken ct) => Excel(ExcelRows.Export(excel, "Audit log", await Audit().AllAsync(Paging(), Search, "-at", ct)), "audit-log");

    [HttpGet("settings"), Has(Perms.SettingsManage)] public Task<List<SettingDto>> Settings(CancellationToken ct) => db.Set<ApplicationSetting>().AsNoTracking().OrderBy(s => s.Group).ThenBy(s => s.Key).Select(s => new SettingDto(s.Id, s.Key, s.Value, s.Group, s.Label, s.DataType, s.RowVersion)).ToListAsync(ct);
    [HttpPut("settings/{id:guid}"), Has(Perms.SettingsManage)]
    public async Task<IActionResult> SaveSetting(Guid id, SettingInput i, CancellationToken ct)
    {
        var s = await db.Set<ApplicationSetting>().GetAsync(id, ct);
        db.CheckVersion(s, i.Version);
        if (s.DataType == "int" && (!int.TryParse(i.Value, out var n) || n < 1) || s.DataType == "bool" && i.Value is not ("true" or "false") || i.Value.Length > 4000) throw new FieldErrorException("value", "This value is not valid.");
        s.Value = i.Value;
        await db.SaveChangesAsync(ct);
        return NoContent();
    }

    [HttpGet("notifications")] public async Task<object> Notifications(CancellationToken ct) => new { unread = await db.Set<Notification>().CountAsync(n => n.UserId == me.UserId && n.ReadAt == null, ct), items = await db.Set<Notification>().AsNoTracking().Where(n => n.UserId == me.UserId).OrderByDescending(n => n.CreatedAt).Take(20).ToListAsync(ct) };
    [HttpPost("notifications/read")] public async Task<IActionResult> MarkRead(CancellationToken ct) { await db.Set<Notification>().Where(n => n.UserId == me.UserId && n.ReadAt == null).ExecuteUpdateAsync(s => s.SetProperty(n => n.ReadAt, DateTime.UtcNow), ct); return NoContent(); }

    [HttpGet("profile"), Has(Perms.SelfResults)]
    public async Task<object> Profile(CancellationToken ct) => await db.Set<Student>().AsNoTracking().Where(s => s.Id == me.StudentId).Select(s => new { s.RollNumber, s.AdmissionNumber, s.FullName, s.Gender, s.DateOfBirth, Class = s.Class.Name, Division = s.Division.Name, Batch = s.Batch == null ? null : s.Batch.Name, s.Group, s.Medium, AcademicYear = s.AcademicYear.Name, s.GuardianName }).FirstOrDefaultAsync(ct) ?? throw new NotFoundException("Profile");
}
