using System.Linq.Expressions;
using BMPatel.Application.Common;
using BMPatel.Domain.Entities;
using FluentValidation;
using Microsoft.EntityFrameworkCore;

namespace BMPatel.Application.Masters;

// ---------- shared ----------
public abstract class MasterRow : IRow
{
    public Guid Id { get; init; }
    public uint Version { get; init; }
    [Col("Code")] public string Code { get; init; } = "";
    [Col("Name")] public string Name { get; init; } = "";
    [Col("Active")] public bool IsActive { get; init; }
}
public abstract class MasterInput : InputBase
{
    public string Code { get; set; } = "";
    public string Name { get; set; } = "";
    public bool IsActive { get; set; } = true;
}
public abstract class MasterInputValidator<T> : AbstractValidator<T> where T : MasterInput
{
    protected MasterInputValidator()
    {
        RuleFor(x => x.Code).NotEmpty().MaximumLength(40).Matches("^[A-Za-z0-9/_.-]+$").WithMessage("Use letters, numbers, / _ . - only.");
        RuleFor(x => x.Name).NotEmpty().MaximumLength(200);
    }
}
public abstract class MasterService<TE, TR, TI>(IAppDbContext db, IExcelService x) : CrudService<TE, TR, TI>(db, x)
    where TE : MasterEntity, new() where TR : MasterRow where TI : MasterInput
{
    protected override string[] SearchFields => ["Code", "Name"];
    protected override string DefaultSort => "code";
    protected override async Task ApplyAsync(TE e, TI i, bool isNew, CancellationToken ct)
    {
        var code = i.Code.Trim().ToUpperInvariant();
        await UniqueAsync(x => x.Code == code && x.Id != e.Id, "code", "This code is already in use.", ct);
        e.Code = code; e.Name = i.Name.Trim(); e.IsActive = i.IsActive;
    }
}

// ---------- academic year ----------
public class AcademicYearRow : MasterRow
{
    [Col("Start date")] public DateOnly StartDate { get; init; }
    [Col("End date")] public DateOnly EndDate { get; init; }
    [Col("Current")] public bool IsCurrent { get; init; }
}
public class AcademicYearInput : MasterInput { public DateOnly StartDate { get; set; } public DateOnly EndDate { get; set; } public bool IsCurrent { get; set; } }
public class AcademicYearValidator : MasterInputValidator<AcademicYearInput>
{
    public AcademicYearValidator() { RuleFor(x => x.StartDate).NotEmpty(); RuleFor(x => x.EndDate).GreaterThan(x => x.StartDate).WithMessage("End date must be after the start date."); }
}
public class AcademicYearService(IAppDbContext db, IExcelService x) : MasterService<AcademicYear, AcademicYearRow, AcademicYearInput>(db, x)
{
    protected override string EntityLabel => "Academic year";
    protected override string DefaultSort => "-startDate";
    protected override Expression<Func<AcademicYear, AcademicYearRow>> Projection => e => new() { Id = e.Id, Version = e.RowVersion, Code = e.Code, Name = e.Name, IsActive = e.IsActive, StartDate = e.StartDate, EndDate = e.EndDate, IsCurrent = e.IsCurrent };
    protected override async Task ApplyAsync(AcademicYear e, AcademicYearInput i, bool isNew, CancellationToken ct)
    {
        await base.ApplyAsync(e, i, isNew, ct);
        if (i.IsCurrent)
            foreach (var o in await Db.Set<AcademicYear>().Where(a => a.IsCurrent && a.Id != e.Id).ToListAsync(ct)) o.IsCurrent = false;
        e.StartDate = i.StartDate; e.EndDate = i.EndDate; e.IsCurrent = i.IsCurrent;
    }
    protected override Task BeforeDeleteAsync(AcademicYear e, CancellationToken ct) => NotUsedAsync<Student>(s => s.AcademicYearId == e.Id, "students", ct);
}

// ---------- class ----------
public class ClassRow : MasterRow { [Col("Standard")] public int Standard { get; init; } [Col("Stream")] public string Stream { get; init; } = ""; [Col("Students")] public int StudentCount { get; init; } }
public class ClassInput : MasterInput { public int Standard { get; set; } public string Stream { get; set; } = "Science"; }
public class ClassValidator : MasterInputValidator<ClassInput>
{
    public ClassValidator() { RuleFor(x => x.Standard).Must(s => s is 11 or 12).WithMessage("Standard must be 11 or 12."); RuleFor(x => x.Stream).NotEmpty(); }
}
public class ClassService(IAppDbContext db, IExcelService x) : MasterService<SchoolClass, ClassRow, ClassInput>(db, x)
{
    protected override string EntityLabel => "Class";
    protected override Expression<Func<SchoolClass, ClassRow>> Projection => e => new() { Id = e.Id, Version = e.RowVersion, Code = e.Code, Name = e.Name, IsActive = e.IsActive, Standard = e.Standard, Stream = e.Stream, StudentCount = Db.Set<Student>().Count(s => s.ClassId == e.Id) };
    protected override async Task ApplyAsync(SchoolClass e, ClassInput i, bool isNew, CancellationToken ct) { await base.ApplyAsync(e, i, isNew, ct); e.Standard = i.Standard; e.Stream = i.Stream; }
    protected override async Task BeforeDeleteAsync(SchoolClass e, CancellationToken ct)
    {
        await NotUsedAsync<Division>(s => s.ClassId == e.Id, "divisions", ct); await NotUsedAsync<Student>(s => s.ClassId == e.Id, "students", ct);
    }
}

// ---------- division ----------
public class DivisionRow : MasterRow { public Guid ClassId { get; init; } [Col("Class")] public string ClassName { get; init; } = ""; }
public class DivisionInput : MasterInput { public Guid ClassId { get; set; } }
public class DivisionValidator : MasterInputValidator<DivisionInput> { public DivisionValidator() => RuleFor(x => x.ClassId).NotEmpty().WithMessage("Select a class."); }
public class DivisionService(IAppDbContext db, IExcelService x) : MasterService<Division, DivisionRow, DivisionInput>(db, x)
{
    protected override string EntityLabel => "Division";
    protected override Expression<Func<Division, DivisionRow>> Projection => e => new() { Id = e.Id, Version = e.RowVersion, Code = e.Code, Name = e.Name, IsActive = e.IsActive, ClassId = e.ClassId, ClassName = e.Class.Name };
    protected override string[] SearchFields => ["Code", "Name", "ClassName"];
    protected override async Task ApplyAsync(Division e, DivisionInput i, bool isNew, CancellationToken ct) { await ExistsAsync<SchoolClass>(i.ClassId, "classId", "class", ct); await base.ApplyAsync(e, i, isNew, ct); e.ClassId = i.ClassId; }
    protected override Task BeforeDeleteAsync(Division e, CancellationToken ct) => NotUsedAsync<Student>(s => s.DivisionId == e.Id, "students", ct);
}

// ---------- batch ----------
public class BatchRow : MasterRow
{
    public Guid ClassId { get; init; }
    [Col("Class")] public string ClassName { get; init; } = "";
    public Guid AcademicYearId { get; init; }
    [Col("Academic year")] public string AcademicYearName { get; init; } = "";
    [Col("Group")] public StudentGroup? Group { get; init; }
    [Col("Students")] public int StudentCount { get; init; }
}
public class BatchInput : MasterInput { public Guid ClassId { get; set; } public Guid AcademicYearId { get; set; } public StudentGroup? Group { get; set; } }
public class BatchValidator : MasterInputValidator<BatchInput> { public BatchValidator() { RuleFor(x => x.ClassId).NotEmpty().WithMessage("Select a class."); RuleFor(x => x.AcademicYearId).NotEmpty().WithMessage("Select an academic year."); } }
public class BatchService(IAppDbContext db, IExcelService x) : MasterService<Batch, BatchRow, BatchInput>(db, x)
{
    protected override string EntityLabel => "Batch";
    protected override string[] SearchFields => ["Code", "Name", "ClassName"];
    protected override Expression<Func<Batch, BatchRow>> Projection => e => new() { Id = e.Id, Version = e.RowVersion, Code = e.Code, Name = e.Name, IsActive = e.IsActive, ClassId = e.ClassId, ClassName = e.Class.Name, AcademicYearId = e.AcademicYearId, AcademicYearName = e.AcademicYear.Name, Group = e.Group, StudentCount = Db.Set<Student>().Count(s => s.BatchId == e.Id) };
    protected override async Task ApplyAsync(Batch e, BatchInput i, bool isNew, CancellationToken ct)
    {
        await ExistsAsync<SchoolClass>(i.ClassId, "classId", "class", ct); await ExistsAsync<AcademicYear>(i.AcademicYearId, "academicYearId", "academic year", ct);
        await base.ApplyAsync(e, i, isNew, ct); e.ClassId = i.ClassId; e.AcademicYearId = i.AcademicYearId; e.Group = i.Group;
    }
    protected override async Task BeforeDeleteAsync(Batch e, CancellationToken ct)
    {
        await NotUsedAsync<Student>(s => s.BatchId == e.Id, "students", ct); await NotUsedAsync<ExaminationBatch>(s => s.BatchId == e.Id, "examinations", ct);
    }
}

// ---------- subject ----------
public class SubjectRow : MasterRow { [Col("Gujarati name")] public string? NameGu { get; init; } [Col("Hindi name")] public string? NameHi { get; init; } public string Color { get; init; } = ""; public int DisplayOrder { get; init; } [Col("Chapters")] public int ChapterCount { get; init; } }
public class SubjectInput : MasterInput { public string? NameGu { get; set; } public string? NameHi { get; set; } public string Color { get; set; } = "#1769AA"; public int DisplayOrder { get; set; } }
public class SubjectValidator : MasterInputValidator<SubjectInput> { public SubjectValidator() => RuleFor(x => x.Color).Matches("^#[0-9A-Fa-f]{6}$").WithMessage("Use a colour like #1769AA."); }
public class SubjectService(IAppDbContext db, IExcelService x) : MasterService<Subject, SubjectRow, SubjectInput>(db, x)
{
    protected override string EntityLabel => "Subject";
    protected override string DefaultSort => "displayOrder";
    protected override Expression<Func<Subject, SubjectRow>> Projection => e => new() { Id = e.Id, Version = e.RowVersion, Code = e.Code, Name = e.Name, IsActive = e.IsActive, NameGu = e.NameGu, NameHi = e.NameHi, Color = e.Color, DisplayOrder = e.DisplayOrder, ChapterCount = Db.Set<Chapter>().Count(c => c.SubjectId == e.Id) };
    protected override async Task ApplyAsync(Subject e, SubjectInput i, bool isNew, CancellationToken ct) { await base.ApplyAsync(e, i, isNew, ct); e.NameGu = i.NameGu; e.NameHi = i.NameHi; e.Color = i.Color; e.DisplayOrder = i.DisplayOrder; }
    protected override async Task BeforeDeleteAsync(Subject e, CancellationToken ct) { await NotUsedAsync<Chapter>(s => s.SubjectId == e.Id, "chapters", ct); await NotUsedAsync<Question>(s => s.SubjectId == e.Id, "questions", ct); }
}

// ---------- chapter ----------
public class ChapterRow : MasterRow { public Guid SubjectId { get; init; } [Col("Subject")] public string SubjectName { get; init; } = ""; [Col("Standard")] public int Standard { get; init; } [Col("Number")] public int Number { get; init; } [Col("Questions")] public int QuestionCount { get; init; } }
public class ChapterInput : MasterInput { public Guid SubjectId { get; set; } public int Standard { get; set; } public int Number { get; set; } }
public class ChapterValidator : MasterInputValidator<ChapterInput> { public ChapterValidator() { RuleFor(x => x.SubjectId).NotEmpty().WithMessage("Select a subject."); RuleFor(x => x.Standard).Must(s => s is 11 or 12).WithMessage("Standard must be 11 or 12."); RuleFor(x => x.Number).InclusiveBetween(1, 99); } }
public class ChapterService(IAppDbContext db, IExcelService x) : MasterService<Chapter, ChapterRow, ChapterInput>(db, x)
{
    protected override string EntityLabel => "Chapter";
    protected override string[] SearchFields => ["Code", "Name", "SubjectName"];
    protected override string DefaultSort => "subjectName,standard,number";
    protected override Expression<Func<Chapter, ChapterRow>> Projection => e => new() { Id = e.Id, Version = e.RowVersion, Code = e.Code, Name = e.Name, IsActive = e.IsActive, SubjectId = e.SubjectId, SubjectName = e.Subject.Name, Standard = e.Standard, Number = e.Number, QuestionCount = Db.Set<Question>().Count(q => q.ChapterId == e.Id) };
    protected override async Task ApplyAsync(Chapter e, ChapterInput i, bool isNew, CancellationToken ct) { await ExistsAsync<Subject>(i.SubjectId, "subjectId", "subject", ct); await base.ApplyAsync(e, i, isNew, ct); e.SubjectId = i.SubjectId; e.Standard = i.Standard; e.Number = i.Number; }
    protected override async Task BeforeDeleteAsync(Chapter e, CancellationToken ct) { await NotUsedAsync<Question>(s => s.ChapterId == e.Id, "questions", ct); await NotUsedAsync<Topic>(s => s.ChapterId == e.Id, "topics", ct); }
}

// ---------- topic ----------
public class TopicRow : MasterRow { public Guid ChapterId { get; init; } [Col("Chapter")] public string ChapterName { get; init; } = ""; public Guid SubjectId { get; init; } [Col("Subject")] public string SubjectName { get; init; } = ""; }
public class TopicInput : MasterInput { public Guid ChapterId { get; set; } }
public class TopicValidator : MasterInputValidator<TopicInput> { public TopicValidator() => RuleFor(x => x.ChapterId).NotEmpty().WithMessage("Select a chapter."); }
public class TopicService(IAppDbContext db, IExcelService x) : MasterService<Topic, TopicRow, TopicInput>(db, x)
{
    protected override string EntityLabel => "Topic";
    protected override string[] SearchFields => ["Code", "Name", "ChapterName", "SubjectName"];
    protected override Expression<Func<Topic, TopicRow>> Projection => e => new() { Id = e.Id, Version = e.RowVersion, Code = e.Code, Name = e.Name, IsActive = e.IsActive, ChapterId = e.ChapterId, ChapterName = e.Chapter.Name, SubjectId = e.Chapter.SubjectId, SubjectName = e.Chapter.Subject.Name };
    protected override async Task ApplyAsync(Topic e, TopicInput i, bool isNew, CancellationToken ct) { await ExistsAsync<Chapter>(i.ChapterId, "chapterId", "chapter", ct); await base.ApplyAsync(e, i, isNew, ct); e.ChapterId = i.ChapterId; }
    protected override Task BeforeDeleteAsync(Topic e, CancellationToken ct) => NotUsedAsync<Question>(s => s.TopicId == e.Id, "questions", ct);
}

// ---------- exam type ----------
public class ExamTypeRow : MasterRow { [Col("Description")] public string? Description { get; init; } [Col("Patterns")] public int PatternCount { get; init; } }
public class ExamTypeInput : MasterInput { public string? Description { get; set; } }
public class ExamTypeValidator : MasterInputValidator<ExamTypeInput>;
public class ExamTypeService(IAppDbContext db, IExcelService x) : MasterService<ExamType, ExamTypeRow, ExamTypeInput>(db, x)
{
    protected override string EntityLabel => "Exam type";
    protected override Expression<Func<ExamType, ExamTypeRow>> Projection => e => new() { Id = e.Id, Version = e.RowVersion, Code = e.Code, Name = e.Name, IsActive = e.IsActive, Description = e.Description, PatternCount = Db.Set<ExamPatternVersion>().Count(p => p.ExamTypeId == e.Id) };
    protected override async Task ApplyAsync(ExamType e, ExamTypeInput i, bool isNew, CancellationToken ct) { await base.ApplyAsync(e, i, isNew, ct); e.Description = i.Description; }
    protected override async Task BeforeDeleteAsync(ExamType e, CancellationToken ct) { await NotUsedAsync<ExamPatternVersion>(s => s.ExamTypeId == e.Id, "patterns", ct); await NotUsedAsync<Examination>(s => s.ExamTypeId == e.Id, "examinations", ct); }
}

// ---------- scanner ----------
public class ScannerRow : MasterRow
{
    [Col("Type")] public DeviceType Type { get; init; }
    [Col("Folder")] public string? WatchFolder { get; init; }
    [Col("DPI")] public int Dpi { get; init; }
    public bool Duplex { get; init; }
    [Col("Fill threshold")] public decimal FillThreshold { get; init; }
    [Col("Blank threshold")] public decimal BlankThreshold { get; init; }
    [Col("Minimum confidence")] public decimal MinConfidence { get; init; }
    [Col("Last seen")] public DateTime? LastSeenAt { get; init; }
}
public class ScannerInput : MasterInput { public DeviceType Type { get; set; } public string? WatchFolder { get; set; } public int Dpi { get; set; } = 200; public bool Duplex { get; set; } public decimal FillThreshold { get; set; } public decimal BlankThreshold { get; set; } public decimal MinConfidence { get; set; } }
public class ScannerValidator : MasterInputValidator<ScannerInput>
{
    public ScannerValidator()
    {
        RuleFor(x => x.Dpi).InclusiveBetween(100, 600);
        RuleFor(x => x.WatchFolder).Matches("^[A-Za-z0-9_-]{1,40}$").When(x => !string.IsNullOrEmpty(x.WatchFolder)).WithMessage("Use a simple folder name: letters, numbers, _ and -.");
        RuleFor(x => x.WatchFolder).NotEmpty().When(x => x.Type != DeviceType.Upload).WithMessage("Enter the folder name this scanner saves into.");
        RuleFor(x => x.BlankThreshold).InclusiveBetween(0.05m, 0.60m);
        RuleFor(x => x.FillThreshold).InclusiveBetween(0.10m, 0.95m).GreaterThan(x => x.BlankThreshold).WithMessage("Fill threshold must be above the blank threshold.");
        RuleFor(x => x.MinConfidence).InclusiveBetween(0m, 1m);
    }
}
public class ScannerService(IAppDbContext db, IExcelService x) : MasterService<ScannerDevice, ScannerRow, ScannerInput>(db, x)
{
    protected override string EntityLabel => "Scanner";
    protected override Expression<Func<ScannerDevice, ScannerRow>> Projection => e => new() { Id = e.Id, Version = e.RowVersion, Code = e.Code, Name = e.Name, IsActive = e.IsActive, Type = e.Type, WatchFolder = e.WatchFolder, Dpi = e.Dpi, Duplex = e.Duplex, FillThreshold = e.FillThreshold, BlankThreshold = e.BlankThreshold, MinConfidence = e.MinConfidence, LastSeenAt = e.LastSeenAt };
    protected override async Task ApplyAsync(ScannerDevice e, ScannerInput i, bool isNew, CancellationToken ct)
    {
        await base.ApplyAsync(e, i, isNew, ct);
        e.Type = i.Type; e.WatchFolder = string.IsNullOrWhiteSpace(i.WatchFolder) ? null : i.WatchFolder; e.Dpi = i.Dpi; e.Duplex = i.Duplex; e.FillThreshold = i.FillThreshold; e.BlankThreshold = i.BlankThreshold; e.MinConfidence = i.MinConfidence;
    }
    protected override Task BeforeDeleteAsync(ScannerDevice e, CancellationToken ct) => NotUsedAsync<ScanBatch>(b => b.ScannerDeviceId == e.Id, "scan batches", ct);
}

// ---------- pattern ----------
public class PatternSectionDto
{
    public string PaperCode { get; set; } = "";
    public string PaperName { get; set; } = "";
    public int PaperDurationMinutes { get; set; }
    public string ApplicableGroups { get; set; } = "A,B,AB";
    public Guid SubjectId { get; set; }
    public string? SubjectName { get; set; }
    public int SortOrder { get; set; }
    public int QuestionCount { get; set; }
    public decimal PositiveMarks { get; set; }
    public decimal NegativeMarks { get; set; }
    public decimal UnansweredMarks { get; set; }
}
public class PatternRow : IRow
{
    public Guid Id { get; init; }
    public uint Version { get; init; }
    public Guid ExamTypeId { get; init; }
    [Col("Exam type")] public string ExamTypeName { get; init; } = "";
    public string ExamTypeCode { get; init; } = "";
    [Col("Name")] public string Name { get; init; } = "";
    [Col("Year")] public int Year { get; init; }
    [Col("Pattern version")] public int PatternVersion { get; init; }
    public int OptionCount { get; init; }
    [Col("Active")] public bool IsActive { get; init; }
    [Col("Notes")] public string? Notes { get; init; }
    [Col("Questions")] public int TotalQuestions { get; init; }
    public bool InUse { get; init; }
    public List<PatternSectionDto> Sections { get; init; } = [];
}
public class PatternInput : InputBase { public Guid ExamTypeId { get; set; } public string Name { get; set; } = ""; public int Year { get; set; } public int OptionCount { get; set; } = 4; public bool IsActive { get; set; } = true; public string? Notes { get; set; } public List<PatternSectionDto> Sections { get; set; } = []; }
public class PatternValidator : AbstractValidator<PatternInput>
{
    public PatternValidator()
    {
        RuleFor(x => x.ExamTypeId).NotEmpty().WithMessage("Select an exam type.");
        RuleFor(x => x.Name).NotEmpty().MaximumLength(200);
        RuleFor(x => x.Year).InclusiveBetween(2020, 2100);
        RuleFor(x => x.OptionCount).Equal(4).WithMessage("Papers use four answer options.");
        RuleFor(x => x.Sections).NotEmpty().WithMessage("Add at least one subject section.");
        RuleForEach(x => x.Sections).ChildRules(s =>
        {
            s.RuleFor(y => y.PaperCode).NotEmpty().MaximumLength(10);
            s.RuleFor(y => y.PaperName).NotEmpty();
            s.RuleFor(y => y.SubjectId).NotEmpty().WithMessage("Select a subject.");
            s.RuleFor(y => y.PaperDurationMinutes).InclusiveBetween(5, 600);
            s.RuleFor(y => y.QuestionCount).InclusiveBetween(1, 200);
            s.RuleFor(y => y.PositiveMarks).GreaterThan(0);
            s.RuleFor(y => y.NegativeMarks).GreaterThanOrEqualTo(0).WithMessage("Enter negative marks as a positive number, e.g. 0.25.");
        });
    }
}
public class PatternService(IAppDbContext db, IExcelService x) : CrudService<ExamPatternVersion, PatternRow, PatternInput>(db, x)
{
    protected override string EntityLabel => "Examination pattern";
    protected override string[] SearchFields => ["Name", "ExamTypeName"];
    protected override string DefaultSort => "examTypeName,-year,-patternVersion";
    protected override IQueryable<ExamPatternVersion> ForEdit() => Db.Set<ExamPatternVersion>().Include(p => p.Sections);
    protected override Expression<Func<ExamPatternVersion, PatternRow>> Projection => e => new()
    {
        Id = e.Id, Version = e.RowVersion, ExamTypeId = e.ExamTypeId, ExamTypeName = e.ExamType.Name, ExamTypeCode = e.ExamType.Code, Name = e.Name, Year = e.Year, PatternVersion = e.Version, OptionCount = e.OptionCount, IsActive = e.IsActive, Notes = e.Notes,
        TotalQuestions = e.Sections.Sum(s => s.QuestionCount), InUse = Db.Set<Examination>().Any(x => x.PatternVersionId == e.Id),
        Sections = e.Sections.OrderBy(s => s.SortOrder).Select(s => new PatternSectionDto { PaperCode = s.PaperCode, PaperName = s.PaperName, PaperDurationMinutes = s.PaperDurationMinutes, ApplicableGroups = s.ApplicableGroups, SubjectId = s.SubjectId, SubjectName = s.Subject.Name, SortOrder = s.SortOrder, QuestionCount = s.QuestionCount, PositiveMarks = s.PositiveMarks, NegativeMarks = s.NegativeMarks, UnansweredMarks = s.UnansweredMarks }).ToList(),
    };
    /// <summary>A pattern that an examination already uses is never changed. Editing it saves a new version.</summary>
    public override async Task<PatternRow> UpdateAsync(Guid id, PatternInput i, CancellationToken ct = default)
    {
        if (!await Db.Set<Examination>().AnyAsync(e => e.PatternVersionId == id, ct)) return await base.UpdateAsync(id, i, ct);
        var old = await Db.Set<ExamPatternVersion>().GetAsync(id, ct);
        Db.CheckVersion(old, i.Version);
        old.IsActive = false;
        var e = new ExamPatternVersion { Version = await NextVersionAsync(i, ct) };
        Fill(e, i);
        Db.Set<ExamPatternVersion>().Add(e);
        await Db.SaveChangesAsync(ct);
        return await GetAsync(e.Id, ct);
    }
    protected override async Task ApplyAsync(ExamPatternVersion e, PatternInput i, bool isNew, CancellationToken ct)
    {
        await ExistsAsync<ExamType>(i.ExamTypeId, "examTypeId", "exam type", ct);
        if (isNew) e.Version = await NextVersionAsync(i, ct);
        Db.Set<ExamPatternSection>().RemoveRange(e.Sections);
        e.Sections.Clear();
        Fill(e, i);
        if (!isNew) Db.Set<ExamPatternSection>().AddRange(e.Sections);
    }
    private async Task<int> NextVersionAsync(PatternInput i, CancellationToken ct) =>
        (await Db.Set<ExamPatternVersion>().IgnoreQueryFilters().Where(p => p.ExamTypeId == i.ExamTypeId && p.Year == i.Year).MaxAsync(p => (int?)p.Version, ct) ?? 0) + 1;
    private static void Fill(ExamPatternVersion e, PatternInput i)
    {
        e.ExamTypeId = i.ExamTypeId; e.Name = i.Name.Trim(); e.Year = i.Year; e.OptionCount = i.OptionCount; e.IsActive = i.IsActive; e.Notes = i.Notes;
        e.Sections = i.Sections.Select((s, n) => new ExamPatternSection { PatternVersionId = e.Id, PaperCode = s.PaperCode.Trim().ToUpperInvariant(), PaperName = s.PaperName, PaperDurationMinutes = s.PaperDurationMinutes, ApplicableGroups = s.ApplicableGroups, SubjectId = s.SubjectId, SortOrder = n + 1, QuestionCount = s.QuestionCount, PositiveMarks = s.PositiveMarks, NegativeMarks = s.NegativeMarks, UnansweredMarks = s.UnansweredMarks }).ToList();
    }
    protected override Task BeforeDeleteAsync(ExamPatternVersion e, CancellationToken ct) => NotUsedAsync<Examination>(x => x.PatternVersionId == e.Id, "examinations", ct);
}
