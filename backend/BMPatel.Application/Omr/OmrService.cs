using System.Security.Cryptography;
using BMPatel.Application.Common;
using BMPatel.Application.Documents;
using BMPatel.Application.Exams;
using BMPatel.Domain.Entities;
using BMPatel.Domain.Services;
using FluentValidation;
using Microsoft.EntityFrameworkCore;

namespace BMPatel.Application.Omr;

public class TemplateRow : IRow
{
    public Guid Id { get; init; }
    public uint Version { get; init; }
    [Col("Code")] public string Code { get; init; } = "";
    [Col("Name")] public string Name { get; init; } = "";
    [Col("Description")] public string? Description { get; init; }
    [Col("Active")] public bool IsActive { get; init; }
    public Guid LatestVersionId { get; init; }
    [Col("Version")] public int LatestVersion { get; init; }
    [Col("Questions")] public int QuestionCount { get; init; }
    [Col("Pages")] public int PageCount { get; init; }
    [Col("Roll digits")] public int RollDigits { get; init; }
    [Col("Sets")] public int SetCount { get; init; }
    public int Columns { get; init; }
    public int QuestionsPerPage { get; init; }
    [Col("Locked")] public bool IsLocked { get; init; }
}
public class TemplateInput : InputBase
{
    public string Code { get; set; } = "";
    public string Name { get; set; } = "";
    public string? Description { get; set; }
    public bool IsActive { get; set; } = true;
    public int QuestionCount { get; set; }
    public int RollDigits { get; set; } = 6;
    public int SetCount { get; set; } = 26;
    public int Columns { get; set; } = 4;
    public int QuestionsPerPage { get; set; } = 120;
    public OmrLayoutSpec Spec() => new(QuestionCount, 4, RollDigits, SetCount, Columns, QuestionsPerPage);
}
public class TemplateValidator : AbstractValidator<TemplateInput>
{
    public TemplateValidator()
    {
        RuleFor(x => x.Code).NotEmpty().MaximumLength(40).Matches("^[A-Za-z0-9/_.-]+$").WithMessage("Use letters, numbers, / _ . - only.");
        RuleFor(x => x.Name).NotEmpty().MaximumLength(200);
        RuleFor(x => x.QuestionCount).InclusiveBetween(1, 400);
        RuleFor(x => x.RollDigits).InclusiveBetween(1, 10);
        RuleFor(x => x.SetCount).InclusiveBetween(1, 26);
        RuleFor(x => x.Columns).InclusiveBetween(2, 5);
        RuleFor(x => x.QuestionsPerPage).InclusiveBetween(10, 180);
    }
}
public record TemplateOption(Guid VersionId, string Name, int QuestionCount, int SetCount, int PageCount, int RollDigits);
public class SheetRow : IRow
{
    public Guid Id { get; init; }
    public uint Version { get; init; }
    [Col("Sheet ID")] public string SheetNo { get; init; } = "";
    [Col("Roll number")] public string? RollNumber { get; init; }
    [Col("Student")] public string? StudentName { get; init; }
    public Guid? BatchId { get; init; }
    [Col("Batch")] public string? BatchName { get; init; }
    [Col("Division")] public string? DivisionName { get; init; }
    [Col("Set")] public string? SetCode { get; init; }
    [Col("Pre-printed")] public bool IsPreprinted { get; init; }
    [Col("Status")] public SheetStatus Status { get; init; }
    [Col("Printed at")] public DateTime? PrintedAt { get; init; }
}
public class GenerateSheetsInput
{
    /// <summary>True: one sheet per eligible student. False: blank sheets with a bubbled roll number.</summary>
    public bool Preprinted { get; set; } = true;
    /// <summary>Give each student a paper set in turn (A, B, C, D, A ...) in roll-number order.</summary>
    public bool AssignSets { get; set; } = true;
    public int BlankCount { get; set; }
    public List<Guid> BatchIds { get; set; } = [];
}

public class OmrService(IAppDbContext db, IExcelService excel, IAuditService audit, IPdfService pdf, ISettings settings, ExamService exams)
{
    // ---------- templates ----------
    private IQueryable<TemplateRow> Rows() => db.Set<OmrTemplate>().AsNoTracking().Select(t => new { t, v = t.Versions.OrderByDescending(v => v.Version).First() }).Select(x => new TemplateRow
    {
        Id = x.t.Id, Version = x.t.RowVersion, Code = x.t.Code, Name = x.t.Name, Description = x.t.Description, IsActive = x.t.IsActive, LatestVersionId = x.v.Id, LatestVersion = x.v.Version, QuestionCount = x.v.QuestionCount, PageCount = x.v.PageCount,
        RollDigits = x.v.RollDigits, SetCount = x.v.SetCount, Columns = x.v.Columns, QuestionsPerPage = x.v.QuestionsPerPage, IsLocked = x.v.IsLocked,
    });
    public Task<PagedResult<TemplateRow>> ListAsync(PageRequest r, CancellationToken ct) => Rows().PageAsync(r, ["Code", "Name"], "questionCount", ct);
    public async Task<byte[]> ExportAsync(PageRequest r, CancellationToken ct) => ExcelRows.Export(excel, "OMR templates", await Rows().AllAsync(r, ["Code", "Name"], "questionCount", ct));
    public async Task<TemplateRow> GetAsync(Guid id, CancellationToken ct) => await Rows().FirstOrDefaultAsync(t => t.Id == id, ct) ?? throw new NotFoundException("OMR template");
    public Task<List<TemplateOption>> OptionsAsync(CancellationToken ct) => db.Set<OmrTemplate>().AsNoTracking().Where(t => t.IsActive).Select(t => new { t, v = t.Versions.OrderByDescending(v => v.Version).First() })
        .OrderBy(x => x.v.QuestionCount).Select(x => new TemplateOption(x.v.Id, x.t.Name + " (version " + x.v.Version + ")", x.v.QuestionCount, x.v.SetCount, x.v.PageCount, x.v.RollDigits)).ToListAsync(ct);
    public static OmrLayout Preview(TemplateInput i)
    {
        try { return OmrLayoutBuilder.Build(i.Spec()); } catch (ArgumentException e) { throw new BusinessException(e.Message); }
    }
    public async Task<OmrLayout> LayoutAsync(Guid versionId, CancellationToken ct) => AppJson.From<OmrLayout>((await db.Set<OmrTemplateVersion>().AsNoTracking().GetAsync(versionId, ct)).LayoutJson);

    public async Task<TemplateRow> CreateAsync(TemplateInput i, CancellationToken ct)
    {
        var t = new OmrTemplate();
        await FillAsync(t, i, ct);
        t.Versions.Add(NewVersion(t.Id, 1, i));
        db.Set<OmrTemplate>().Add(t);
        await db.SaveChangesAsync(ct);
        return await GetAsync(t.Id, ct);
    }
    /// <summary>A printed coordinate map never changes. A different layout becomes a new version.</summary>
    public async Task<TemplateRow> UpdateAsync(Guid id, TemplateInput i, CancellationToken ct)
    {
        var t = await db.Set<OmrTemplate>().Include(x => x.Versions).GetAsync(id, ct);
        db.CheckVersion(t, i.Version);
        await FillAsync(t, i, ct);
        var last = t.Versions.MaxBy(v => v.Version)!;
        if (last.LayoutJson != AppJson.To(Preview(i))) db.Set<OmrTemplateVersion>().Add(NewVersion(t.Id, last.Version + 1, i));
        await db.SaveChangesAsync(ct);
        return await GetAsync(id, ct);
    }
    private async Task FillAsync(OmrTemplate t, TemplateInput i, CancellationToken ct)
    {
        var code = i.Code.Trim().ToUpperInvariant();
        if (await db.Set<OmrTemplate>().AnyAsync(x => x.Code == code && x.Id != t.Id, ct)) throw new FieldErrorException("code", "This code is already in use.");
        t.Code = code; t.Name = i.Name.Trim(); t.Description = i.Description; t.IsActive = i.IsActive;
    }
    public static OmrTemplateVersion NewVersion(Guid templateId, int version, TemplateInput i)
    {
        var l = Preview(i);
        return new() { OmrTemplateId = templateId, Version = version, QuestionCount = i.QuestionCount, OptionCount = 4, RollDigits = i.RollDigits, SetCount = i.SetCount, Columns = i.Columns, QuestionsPerPage = i.QuestionsPerPage, PageCount = l.Pages.Length, LayoutJson = AppJson.To(l) };
    }
    public async Task DeleteAsync(Guid id, CancellationToken ct)
    {
        var t = await db.Set<OmrTemplate>().Include(x => x.Versions).GetAsync(id, ct);
        var ids = t.Versions.Select(v => v.Id).ToList();
        if (await db.Set<Examination>().AnyAsync(e => e.OmrTemplateVersionId != null && ids.Contains(e.OmrTemplateVersionId.Value), ct)) throw new BusinessException("This template is used by an examination. Make it inactive instead.");
        t.IsDeleted = true;
        await db.SaveChangesAsync(ct);
    }

    // ---------- sheets ----------
    private static IQueryable<SheetRow> SheetRows(IQueryable<OmrSheet> q) => q.Select(s => new SheetRow
    {
        Id = s.Id, Version = s.RowVersion, SheetNo = s.SheetNo, RollNumber = s.Student == null ? null : s.Student.RollNumber, StudentName = s.Student == null ? null : s.Student.FullName, BatchId = s.Student == null ? null : s.Student.BatchId,
        BatchName = s.Student == null || s.Student.Batch == null ? null : s.Student.Batch.Name, DivisionName = s.Student == null ? null : s.Student.Division.Name, SetCode = s.PaperSet == null ? null : s.PaperSet.SetCode, IsPreprinted = s.IsPreprinted, Status = s.Status, PrintedAt = s.PrintedAt,
    });
    public async Task<PagedResult<SheetRow>> SheetsAsync(Guid examId, PageRequest r, CancellationToken ct)
    {
        await exams.RequireAccessAsync(examId, ct);
        return await SheetRows(db.Set<OmrSheet>().AsNoTracking().Where(s => s.ExaminationId == examId)).PageAsync(r, ["SheetNo", "RollNumber", "StudentName"], "rollNumber,sheetNo", ct);
    }
    public async Task<byte[]> SheetsExportAsync(Guid examId, PageRequest r, CancellationToken ct)
    {
        await exams.RequireAccessAsync(examId, ct);
        return ExcelRows.Export(excel, "OMR sheets", await SheetRows(db.Set<OmrSheet>().AsNoTracking().Where(s => s.ExaminationId == examId)).AllAsync(r, ["SheetNo", "RollNumber", "StudentName"], "rollNumber", ct));
    }

    public async Task<int> GenerateAsync(Guid examId, GenerateSheetsInput i, CancellationToken ct)
    {
        await exams.RequireAccessAsync(examId, ct);
        var e = await db.Set<Examination>().Include(x => x.OmrTemplateVersion).GetAsync(examId, ct);
        if (e.Status is not (ExamStatus.Locked or ExamStatus.Scanning)) throw new BusinessException("Lock the paper and generate the sets first.");
        if (e.OmrTemplateVersion is null) throw new BusinessException("Choose an OMR template for this examination first.");
        var sets = await db.Set<PaperSet>().Where(p => p.ExaminationId == examId && p.IsActive).OrderBy(p => p.SetCode).ToListAsync(ct);
        var list = new List<OmrSheet>();
        OmrSheet New() => new() { SheetNo = NewSheetNo(), ExaminationId = examId, OmrTemplateVersionId = e.OmrTemplateVersionId!.Value, Status = SheetStatus.Generated };
        if (i.Preprinted)
        {
            var q = exams.Eligible(e);
            if (i.BatchIds.Count > 0) q = q.Where(s => s.BatchId != null && i.BatchIds.Contains(s.BatchId.Value));
            var all = await exams.Eligible(e).OrderBy(s => s.RollNumber).Select(s => s.Id).ToListAsync(ct);
            var students = await q.Where(s => !db.Set<OmrSheet>().Any(o => o.ExaminationId == examId && o.StudentId == s.Id && o.Status != SheetStatus.Void)).OrderBy(s => s.RollNumber).ToListAsync(ct);
            var tooLong = students.FirstOrDefault(s => s.RollNumber.Length > e.OmrTemplateVersion.RollDigits);
            if (tooLong is not null) throw new BusinessException($"Roll number {tooLong.RollNumber} has more digits than this template ({e.OmrTemplateVersion.RollDigits}).");
            foreach (var s in students)
            {
                var o = New(); o.StudentId = s.Id; o.IsPreprinted = true;
                if (i.AssignSets && sets.Count > 0) o.PaperSetId = sets[all.IndexOf(s.Id) % sets.Count].Id;
                list.Add(o);
            }
        }
        else
        {
            if (i.BlankCount is < 1 or > 1000) throw new FieldErrorException("blankCount", "Enter 1 to 1000 blank sheets.");
            for (var n = 0; n < i.BlankCount; n++) list.Add(New());
        }
        db.Set<OmrSheet>().AddRange(list);
        audit.Log("GenerateSheets", "OmrSheet", examId, $"{list.Count} {(i.Preprinted ? "pre-printed" : "blank")} OMR sheets made for {e.Code}");
        await db.SaveChangesAsync(ct);
        return list.Count;
    }
    private static string NewSheetNo()
    {
        const string a = "23456789ABCDEFGHJKLMNPQRSTUVWXYZ"; // no 0/O or 1/I
        return new string(RandomNumberGenerator.GetBytes(10).Select(b => a[b % 32]).ToArray());
    }
    public async Task VoidAsync(Guid examId, Guid sheetId, string? reason, CancellationToken ct)
    {
        await exams.RequireAccessAsync(examId, ct);
        if (string.IsNullOrWhiteSpace(reason)) throw new FieldErrorException("reason", "Give a reason.");
        var s = await db.Set<OmrSheet>().FirstOrDefaultAsync(x => x.Id == sheetId && x.ExaminationId == examId, ct) ?? throw new NotFoundException("OMR sheet");
        if (await db.Set<ScanResult>().AnyAsync(r => r.OmrSheetId == sheetId && r.IsActive, ct)) throw new BusinessException("This sheet has been scanned, so it cannot be voided.");
        s.Status = SheetStatus.Void;
        audit.Log("VoidSheet", "OmrSheet", sheetId, $"Sheet {s.SheetNo} voided: {reason}");
        await db.SaveChangesAsync(ct);
    }

    /// <summary>Prints sheets and locks the coordinate map they were printed from.</summary>
    public async Task<byte[]> PdfAsync(Guid examId, Guid? batchId, Guid? sheetId, bool? preprinted, CancellationToken ct)
    {
        await exams.RequireAccessAsync(examId, ct);
        var e = await db.Set<Examination>().Include(x => x.Subjects).ThenInclude(s => s.Subject).GetAsync(examId, ct);
        var q = db.Set<OmrSheet>().Include(s => s.Student!).ThenInclude(s => s.Class).Include(s => s.Student!).ThenInclude(s => s.Division).Include(s => s.PaperSet).Where(s => s.ExaminationId == examId && s.Status != SheetStatus.Void);
        if (sheetId is { } sid) q = q.Where(s => s.Id == sid);
        if (batchId is { } b) q = q.Where(s => s.Student != null && s.Student.BatchId == b);
        if (preprinted is { } pp) q = q.Where(s => s.IsPreprinted == pp);
        var sheets = await q.OrderBy(s => s.Student!.RollNumber).ThenBy(s => s.SheetNo).ToListAsync(ct);
        if (sheets.Count == 0) throw new BusinessException("There are no OMR sheets to print.");
        var v = await db.Set<OmrTemplateVersion>().GetAsync(sheets[0].OmrTemplateVersionId, ct);
        v.IsLocked = true;
        foreach (var s in sheets) { if (s.Status == SheetStatus.Generated) s.Status = SheetStatus.Printed; s.PrintedAt = DateTime.UtcNow; }
        audit.Log("PrintSheets", "OmrSheet", examId, $"{sheets.Count} OMR sheets printed for {e.Code}");
        var docs = sheets.Select(s => new OmrSheetDoc(s.SheetNo, e.Code, e.Name, string.Join(", ", e.Subjects.OrderBy(x => x.SortOrder).Select(x => x.Subject.Name)), e.ExamDate.ToString("dd-MM-yyyy"),
            s.IsPreprinted ? s.Student?.FullName : null, s.IsPreprinted ? s.Student?.RollNumber : null, s.IsPreprinted && s.Student is { } st ? $"{st.Class.Name} / {st.Division.Name}" : null, s.IsPreprinted ? s.PaperSet?.SetCode : null)).ToList();
        var bytes = pdf.OmrSheets(await settings.SchoolAsync(ct), AppJson.From<OmrLayout>(v.LayoutJson), v.Version, docs);
        await db.SaveChangesAsync(ct);
        return bytes;
    }
    public async Task<byte[]> SamplePdfAsync(Guid versionId, CancellationToken ct)
    {
        var v = await db.Set<OmrTemplateVersion>().AsNoTracking().GetAsync(versionId, ct);
        return pdf.OmrSheets(await settings.SchoolAsync(ct), AppJson.From<OmrLayout>(v.LayoutJson), v.Version, [new("SAMPLE0000", "SAMPLE", "Sample sheet – not for use", "All subjects", "", null, null, null, null)]);
    }
}
