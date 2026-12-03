using BMPatel.Application.Common;
using BMPatel.Domain.Entities;
using FluentValidation;

namespace BMPatel.Application.Exams;

public class ExamRow : IRow
{
    public Guid Id { get; init; }
    public uint Version { get; init; }
    [Col("Code")] public string Code { get; init; } = "";
    [Col("Name")] public string Name { get; init; } = "";
    [Col("Series")] public string? SeriesName { get; init; }
    public Guid ExamTypeId { get; init; }
    [Col("Type")] public string ExamTypeName { get; init; } = "";
    public string ExamTypeCode { get; init; } = "";
    public Guid ClassId { get; init; }
    [Col("Class")] public string ClassName { get; init; } = "";
    public Guid AcademicYearId { get; init; }
    [Col("Academic year")] public string AcademicYearName { get; init; } = "";
    [Col("Groups")] public string StudentGroups { get; init; } = "";
    [Col("Date")] public DateOnly ExamDate { get; init; }
    public TimeOnly? StartTime { get; init; }
    [Col("Minutes")] public int DurationMinutes { get; init; }
    [Col("Questions")] public int TotalQuestions { get; init; }
    [Col("Marks")] public decimal TotalMarks { get; init; }
    [Col("Sets")] public int NumberOfSets { get; init; }
    [Col("Medium")] public Language Medium { get; init; }
    [Col("Status")] public ExamStatus Status { get; init; }
    public int SelectedQuestions { get; init; }
    public bool IsPrinted { get; init; }
}
public class ExamSubjectDto
{
    public Guid Id { get; set; }
    public Guid SubjectId { get; set; }
    public string? SubjectName { get; set; }
    public string? Color { get; set; }
    public int QuestionCount { get; set; }
    public decimal PositiveMarks { get; set; }
    public decimal NegativeMarks { get; set; }
    public decimal UnansweredMarks { get; set; }
    public List<Guid> ChapterIds { get; set; } = [];
    public int Selected { get; set; }
}
public record SetDto(Guid Id, string SetCode, int Version, string PaperCode, long Seed, bool IsActive, string ContentHash, DateTime CreatedAt, DateTime? PrintedAt);
public record KeySummary(int Version, AnswerKeyStatus Status, string? Reason, DateTime CreatedAt, DateTime? ApprovedAt, string? ApprovedByName, int Sets);
public class ExamDetail
{
    public ExamRow Exam { get; init; } = null!;
    public Guid? PatternVersionId { get; init; }
    public string? PatternName { get; init; }
    public string? PaperCode { get; init; }
    public bool ShuffleQuestions { get; init; }
    public bool ShuffleOptions { get; init; }
    public int EasyPercent { get; init; }
    public int MediumPercent { get; init; }
    public int HardPercent { get; init; }
    public MultipleMarkPolicy MultipleMarkPolicy { get; init; }
    public string? Instructions { get; init; }
    public Guid? OmrTemplateVersionId { get; init; }
    public string? OmrTemplateName { get; init; }
    public List<Guid> BatchIds { get; init; } = [];
    public List<string> BatchNames { get; init; } = [];
    public List<ExamSubjectDto> Subjects { get; init; } = [];
    public List<SetDto> Sets { get; init; } = [];
    public List<KeySummary> Keys { get; init; } = [];
    public DateTime? ApprovedAt { get; init; }
    public string? ApprovedByName { get; init; }
    public DateTime? LockedAt { get; init; }
    public DateTime? PrintedAt { get; init; }
    public int EligibleStudents { get; init; }
    public int SheetsGenerated { get; init; }
    public bool CanEdit { get; init; }
}
public class ExamInput : InputBase
{
    public string Name { get; set; } = "";
    public string? SeriesName { get; set; }
    public Guid ExamTypeId { get; set; }
    public Guid? PatternVersionId { get; set; }
    public string? PaperCode { get; set; }
    public Guid AcademicYearId { get; set; }
    public Guid ClassId { get; set; }
    public List<Guid> BatchIds { get; set; } = [];
    public string StudentGroups { get; set; } = "A,B,AB";
    public DateOnly ExamDate { get; set; }
    public TimeOnly? StartTime { get; set; }
    public int DurationMinutes { get; set; }
    public Language Medium { get; set; }
    public int NumberOfSets { get; set; } = 4;
    public bool ShuffleQuestions { get; set; } = true;
    public bool ShuffleOptions { get; set; } = true;
    public int EasyPercent { get; set; } = 30;
    public int MediumPercent { get; set; } = 50;
    public int HardPercent { get; set; } = 20;
    public MultipleMarkPolicy MultipleMarkPolicy { get; set; }
    public string? Instructions { get; set; }
    public Guid? OmrTemplateVersionId { get; set; }
    /// <summary>Ignored when a pattern is chosen, except for the chapter choice.</summary>
    public List<ExamSubjectDto> Subjects { get; set; } = [];
}
public class ExamValidator : AbstractValidator<ExamInput>
{
    public ExamValidator()
    {
        RuleFor(x => x.Name).NotEmpty().MaximumLength(200);
        RuleFor(x => x.ExamTypeId).NotEmpty().WithMessage("Select an exam type.");
        RuleFor(x => x.AcademicYearId).NotEmpty().WithMessage("Select an academic year.");
        RuleFor(x => x.ClassId).NotEmpty().WithMessage("Select a class.");
        RuleFor(x => x.ExamDate).NotEmpty().WithMessage("Choose the exam date.");
        RuleFor(x => x.NumberOfSets).InclusiveBetween(1, 26).WithMessage("Choose 1 to 26 paper sets (A to Z).");
        RuleFor(x => x.StudentGroups).Must(g => g.Csv().Length > 0 && g.Csv().All(v => v is "A" or "B" or "AB")).WithMessage("Choose at least one student group.");
        RuleFor(x => x).Must(x => x.EasyPercent >= 0 && x.MediumPercent >= 0 && x.HardPercent >= 0 && x.EasyPercent + x.MediumPercent + x.HardPercent == 100).WithName("easyPercent").WithMessage("Difficulty percentages must add up to 100.");
        When(x => x.PatternVersionId is null, () =>
        {
            RuleFor(x => x.DurationMinutes).InclusiveBetween(5, 600);
            RuleFor(x => x.Subjects).NotEmpty().WithMessage("Add at least one subject.");
            RuleForEach(x => x.Subjects).ChildRules(s =>
            {
                s.RuleFor(y => y.SubjectId).NotEmpty().WithMessage("Select a subject.");
                s.RuleFor(y => y.QuestionCount).InclusiveBetween(1, 200);
                s.RuleFor(y => y.PositiveMarks).GreaterThan(0);
                s.RuleFor(y => y.NegativeMarks).GreaterThanOrEqualTo(0).WithMessage("Enter negative marks as a positive number, e.g. 0.25.");
            });
            RuleFor(x => x.Subjects).Must(s => s.Select(y => y.SubjectId).Distinct().Count() == s.Count).WithMessage("Each subject can be added once.");
        });
        When(x => x.PatternVersionId is not null, () => RuleFor(x => x.PaperCode).NotEmpty().WithMessage("Choose which paper of the pattern."));
    }
}
public record DesignerQuestion(Guid QuestionId, string QuestionNo, string Text, string? Formula, string ChapterName, Difficulty Difficulty, QuestionStatus Status, int OrderNo, bool HasImage);
public record DesignerSection(ExamSubjectDto Subject, List<DesignerQuestion> Questions);
public class SectionQuestionsInput { public Guid ExaminationSubjectId { get; set; } public List<Guid> QuestionIds { get; set; } = []; }
public class RandomFillInput
{
    /// <summary>One section only, or every section when empty.</summary>
    public Guid? SectionId { get; set; }
    /// <summary>True: take out the present questions first. False: only fill the empty places.</summary>
    public bool Replace { get; set; }
    /// <summary>Changes the language of the whole paper. Empty keeps it.</summary>
    public Language? Medium { get; set; }
    public int? EasyPercent { get; set; }
    public int? MediumPercent { get; set; }
    public int? HardPercent { get; set; }
}
public class RandomFillValidator : AbstractValidator<RandomFillInput>
{
    public RandomFillValidator() => RuleFor(x => x).Must(x => x.EasyPercent is null && x.MediumPercent is null && x.HardPercent is null || x is { EasyPercent: >= 0, MediumPercent: >= 0, HardPercent: >= 0 } && x.EasyPercent + x.MediumPercent + x.HardPercent == 100).WithName("easyPercent").WithMessage("Difficulty percentages must add up to 100.");
}
/// <summary>How many approved questions one section could use, by language and difficulty.</summary>
public record FillStock(Guid SectionId, string SubjectName, int Need, int Selected, List<FillCount> Stock);
public record FillCount(Language Language, int Easy, int Medium, int Hard, int Total);
public class ReasonInput { public string? Reason { get; set; } }
public class KeyChange { public Guid QuestionId { get; set; } public string CorrectOptions { get; set; } = ""; public KeyDisposition Disposition { get; set; } }
public class KeyRevisionInput { public string Reason { get; set; } = ""; public List<KeyChange> Changes { get; set; } = []; }
public class KeyRevisionValidator : AbstractValidator<KeyRevisionInput>
{
    public KeyRevisionValidator()
    {
        RuleFor(x => x.Reason).NotEmpty().MaximumLength(500).WithMessage("Explain why the key is changing.");
        RuleFor(x => x.Changes).NotEmpty().WithMessage("Add at least one change.");
        RuleForEach(x => x.Changes).ChildRules(c => c.RuleFor(y => y.CorrectOptions).Matches("^[A-D]{1,4}$").When(y => y.Disposition == KeyDisposition.Normal).WithMessage("Choose the correct option(s)."));
    }
}
public record KeyLineDto(int Position, Guid QuestionId, string QuestionNo, string CorrectOptions, string OriginalOptions, KeyDisposition Disposition, string SubjectName);
public record KeySetDto(Guid PaperSetId, string SetCode, int Version, AnswerKeyStatus Status, List<KeyLineDto> Lines);
public record SetQuestionDto(int Position, Guid QuestionId, string QuestionNo, string Text, string SubjectName, List<string> Mapping);
