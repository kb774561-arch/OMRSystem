using BMPatel.Application.Auth;
using BMPatel.Application.Common;
using BMPatel.Application.Masters;
using BMPatel.Application.People;
using BMPatel.Domain.Entities;
using BMPatel.Domain.Security;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace BMPatel.Api.Controllers;

[ApiController]
public abstract class ApiBase : ControllerBase
{
    protected const string Xlsx = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";
    protected ICurrentUser Me => HttpContext.RequestServices.GetRequiredService<ICurrentUser>();
    /// <summary>page, pageSize, search, sort, and column filters written as f_column=value.</summary>
    protected PageRequest Paging()
    {
        var q = Request.Query;
        var r = new PageRequest { Page = int.TryParse(q["page"], out var p) ? p : 1, PageSize = int.TryParse(q["pageSize"], out var s) ? s : 20, Search = q["search"], Sort = q["sort"] };
        foreach (var (key, v) in q) if (key.StartsWith("f_")) r.Filters[key[2..]] = v.ToString();
        return r;
    }
    protected FileContentResult Excel(byte[] b, string name) => File(b, Xlsx, name + ".xlsx");
    protected FileContentResult Pdf(byte[] b, string name) => File(b, "application/pdf", name.EndsWith(".pdf") ? name : name + ".pdf");
    protected IActionResult Image(IFileStorage files, string? path)
    {
        if (!files.Exists(path)) return NotFound(new ApiError("The image was not found."));
        var type = Path.GetExtension(path!) switch { ".png" => "image/png", ".webp" => "image/webp", _ => "image/jpeg" };
        return File(files.OpenRead(path!), type);
    }
    /// <summary>Accepts only real PNG, JPEG or WebP pictures up to 5 MB.</summary>
    protected static async Task<(string Name, Stream Content)> CheckImageAsync(IFormFile f, CancellationToken ct)
    {
        if (f.Length is 0 or > 5 * 1024 * 1024) throw new FieldErrorException("file", "Choose a picture up to 5 MB.");
        var ms = new MemoryStream(); await f.CopyToAsync(ms, ct);
        var h = ms.ToArray().AsSpan(0, (int)Math.Min(12, ms.Length)).ToArray();
        var ext = h.Length < 12 ? null : h[0] == 0x89 && h[1] == 0x50 ? ".png" : h[0] == 0xFF && h[1] == 0xD8 ? ".jpg" : h[8] == 'W' && h[9] == 'E' && h[10] == 'B' && h[11] == 'P' ? ".webp" : null;
        ms.Position = 0;
        return (ext is null ? throw new FieldErrorException("file", "Only PNG, JPEG or WebP pictures are accepted.") : "image" + ext, ms);
    }
}

/// <summary>List, view, create, edit, delete and export, with one permission to look and one to change.</summary>
public abstract class CrudController<TEntity, TRow, TInput>(CrudService<TEntity, TRow, TInput> svc, string view, string manage, string exportName) : ApiBase
    where TEntity : AuditableEntity, new() where TRow : class, IRow where TInput : InputBase
{
    private void Need(params string[] any) { if (!any.Any(Me.Has)) throw new ForbiddenException(); }
    [HttpGet] public async Task<PagedResult<TRow>> List(CancellationToken ct) { Need(view, manage); return await svc.ListAsync(Paging(), ct); }
    [HttpGet("{id:guid}")] public async Task<TRow> Get(Guid id, CancellationToken ct) { Need(view, manage); return await svc.GetAsync(id, ct); }
    [HttpGet("export")] public async Task<IActionResult> Export(CancellationToken ct) { Need(view, manage); return Excel(await svc.ExportAsync(Paging(), ct), exportName); }
    [HttpPost] public async Task<IActionResult> Create(TInput i, CancellationToken ct) { Need(manage); var r = await svc.CreateAsync(i, ct); return CreatedAtAction(nameof(Get), new { id = r.Id }, r); }
    [HttpPut("{id:guid}")] public async Task<TRow> Update(Guid id, TInput i, CancellationToken ct) { Need(manage); return await svc.UpdateAsync(id, i, ct); }
    [HttpDelete("{id:guid}")] public async Task<IActionResult> Delete(Guid id, CancellationToken ct) { Need(manage); await svc.DeleteAsync(id, ct); return NoContent(); }
}

[Route("api/academic-years")] public class AcademicYearsController(AcademicYearService s) : CrudController<AcademicYear, AcademicYearRow, AcademicYearInput>(s, Perms.MastersView, Perms.MastersManage, "academic-years");
[Route("api/classes")] public class ClassesController(ClassService s) : CrudController<SchoolClass, ClassRow, ClassInput>(s, Perms.MastersView, Perms.MastersManage, "classes");
[Route("api/divisions")] public class DivisionsController(DivisionService s) : CrudController<Division, DivisionRow, DivisionInput>(s, Perms.MastersView, Perms.MastersManage, "divisions");
[Route("api/batches")] public class BatchesController(BatchService s) : CrudController<Batch, BatchRow, BatchInput>(s, Perms.MastersView, Perms.MastersManage, "batches");
[Route("api/subjects")] public class SubjectsController(SubjectService s) : CrudController<Subject, SubjectRow, SubjectInput>(s, Perms.MastersView, Perms.MastersManage, "subjects");
[Route("api/chapters")] public class ChaptersController(ChapterService s) : CrudController<Chapter, ChapterRow, ChapterInput>(s, Perms.MastersView, Perms.MastersManage, "chapters");
[Route("api/topics")] public class TopicsController(TopicService s) : CrudController<Topic, TopicRow, TopicInput>(s, Perms.MastersView, Perms.MastersManage, "topics");
[Route("api/exam-types")] public class ExamTypesController(ExamTypeService s) : CrudController<ExamType, ExamTypeRow, ExamTypeInput>(s, Perms.MastersView, Perms.PatternsManage, "exam-types");
[Route("api/exam-patterns")] public class PatternsController(PatternService s) : CrudController<ExamPatternVersion, PatternRow, PatternInput>(s, Perms.MastersView, Perms.PatternsManage, "exam-patterns");
[Route("api/scanners")] public class ScannersController(ScannerService s) : CrudController<ScannerDevice, ScannerRow, ScannerInput>(s, Perms.ScanView, Perms.ScannerConfig, "scanners");
[Route("api/teachers")] public class TeachersController(TeacherService s) : CrudController<Teacher, TeacherRow, TeacherInput>(s, Perms.TeachersView, Perms.TeachersManage, "teachers");
[Route("api/roles")] public class RolesController(RoleService s) : CrudController<Role, RoleRow, RoleInput>(s, Perms.RolesManage, Perms.RolesManage, "roles")
{
    [HttpGet("/api/permissions"), Has(Perms.RolesManage)] public object Permissions() => Perms.All.Select(p => new { p.Code, p.Module, p.Name });
    [HttpGet("options"), Has(Perms.UsersManage)] public async Task<object> Options([FromServices] IAppDbContext db, CancellationToken ct) => (await s.ListAsync(new() { PageSize = 100 }, ct)).Items.Select(r => new { r.Id, r.Code, r.Name });
}
[Route("api/users")] public class UsersController(UserService s) : CrudController<User, UserRow, UserInput>(s, Perms.UsersManage, Perms.UsersManage, "users")
{
    [HttpPost("{id:guid}/unlock"), Has(Perms.UsersManage)] public async Task<IActionResult> Unlock(Guid id, CancellationToken ct) { await s.UnlockAsync(id, ct); return NoContent(); }
}
[Route("api/students")] public class StudentsController(StudentService s, IFileStorage files) : CrudController<Student, StudentRow, StudentInput>(s, Perms.StudentsView, Perms.StudentsManage, "students")
{
    [HttpGet("import-template"), Has(Perms.StudentsManage)] public IActionResult Template() => Excel(s.ImportTemplate(), "students-import-template");
    [HttpPost("import"), Has(Perms.StudentsManage), RequestSizeLimit(20_000_000)] public async Task<ImportResult> Import(IFormFile file, CancellationToken ct) { await using var f = file.OpenReadStream(); return await s.ImportAsync(f, ct); }
    [HttpGet("{id:guid}/photo"), Has(Perms.StudentsView, Perms.StudentsManage)] public async Task<IActionResult> Photo(Guid id, CancellationToken ct) => Image(files, await s.PhotoPathAsync(id, ct));
    [HttpPost("{id:guid}/photo"), Has(Perms.StudentsManage)] public async Task<IActionResult> SetPhoto(Guid id, IFormFile file, CancellationToken ct) { var (n, c) = await CheckImageAsync(file, ct); await s.SetPhotoAsync(id, n, c, ct); return NoContent(); }
}

[Route("api/auth")]
public class AuthController(AuthService s, IConfiguration cfg) : ApiBase
{
    [HttpPost("login"), AllowAnonymous, EnableRateLimiting("login")] public Task<AuthResult> Login(LoginInput i, CancellationToken ct) => s.LoginAsync(i, ct);
    [HttpPost("refresh"), AllowAnonymous] public Task<AuthResult> Refresh(RefreshInput i, CancellationToken ct) => s.RefreshAsync(i.RefreshToken, ct);
    [HttpPost("logout"), AllowAnonymous] public async Task<IActionResult> Logout(RefreshInput i, CancellationToken ct) { await s.LogoutAsync(i.RefreshToken, ct); return NoContent(); }
    [HttpPost("forgot-password"), AllowAnonymous, EnableRateLimiting("login")] public async Task<IActionResult> Forgot(ForgotInput i, CancellationToken ct) { await s.ForgotAsync(i, cfg["App:PublicUrl"] ?? "http://localhost:5180", ct); return Ok(new { message = "If the account exists and has an email address, a reset link has been sent. Otherwise ask the administrator to reset the password." }); }
    [HttpPost("reset-password"), AllowAnonymous, EnableRateLimiting("login")] public async Task<IActionResult> Reset(ResetInput i, CancellationToken ct) { await s.ResetAsync(i, ct); return NoContent(); }
    [HttpPost("change-password")] public async Task<IActionResult> Change(ChangePasswordInput i, CancellationToken ct) { await s.ChangePasswordAsync(i, ct); return NoContent(); }
    [HttpGet("me")] public Task<MeDto> MyAccount(CancellationToken ct) => s.MeAsync(ct);
}
