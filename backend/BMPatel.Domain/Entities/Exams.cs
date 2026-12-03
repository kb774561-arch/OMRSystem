namespace BMPatel.Domain.Entities;

public class ExamType : MasterEntity
{
    public string? Description { get; set; }
}
/// <summary>One year's rules for an exam type. Never edited after use: create a new version instead.</summary>
public class ExamPatternVersion : AuditableEntity
{
    public Guid ExamTypeId { get; set; }
    public ExamType ExamType { get; set; } = null!;
    public string Name { get; set; } = "";
    public int Year { get; set; }
    public int Version { get; set; } = 1;
    public int OptionCount { get; set; } = 4;
    public bool IsActive { get; set; } = true;
    public string? Notes { get; set; }
    public List<ExamPatternSection> Sections { get; set; } = [];
}
public class ExamPatternSection : Entity
{
    public Guid PatternVersionId { get; set; }
    /// <summary>Sections with the same paper code are printed in one paper, e.g. GUJCET "PC".</summary>
    public string PaperCode { get; set; } = "";
    public string PaperName { get; set; } = "";
    public int PaperDurationMinutes { get; set; }
    public string ApplicableGroups { get; set; } = "A,B,AB";
    public Guid SubjectId { get; set; }
    public Subject Subject { get; set; } = null!;
    public int SortOrder { get; set; }
    public int QuestionCount { get; set; }
    public decimal PositiveMarks { get; set; }
    public decimal NegativeMarks { get; set; }
    public decimal UnansweredMarks { get; set; }
}
public class Examination : AuditableEntity
{
    public string Code { get; set; } = "";
    public string Name { get; set; } = "";
    public string? SeriesName { get; set; }
    public Guid ExamTypeId { get; set; }
    public ExamType ExamType { get; set; } = null!;
    public Guid? PatternVersionId { get; set; }
    public ExamPatternVersion? PatternVersion { get; set; }
    public string? PaperCode { get; set; }
    public Guid AcademicYearId { get; set; }
    public AcademicYear AcademicYear { get; set; } = null!;
    public Guid ClassId { get; set; }
    public SchoolClass Class { get; set; } = null!;
    public string StudentGroups { get; set; } = "A,B,AB";
    public DateOnly ExamDate { get; set; }
    public TimeOnly? StartTime { get; set; }
    public int DurationMinutes { get; set; }
    public decimal TotalMarks { get; set; }
    public int TotalQuestions { get; set; }
    public Language Medium { get; set; }
    public int NumberOfSets { get; set; } = 1;
    public bool ShuffleQuestions { get; set; } = true;
    public bool ShuffleOptions { get; set; } = true;
    public int EasyPercent { get; set; } = 30;
    public int MediumPercent { get; set; } = 50;
    public int HardPercent { get; set; } = 20;
    public MultipleMarkPolicy MultipleMarkPolicy { get; set; }
    public string? Instructions { get; set; }
    public ExamStatus Status { get; set; }
    public Guid? OmrTemplateVersionId { get; set; }
    public OmrTemplateVersion? OmrTemplateVersion { get; set; }
    public DateTime? ApprovedAt { get; set; }
    public Guid? ApprovedBy { get; set; }
    public DateTime? LockedAt { get; set; }
    public DateTime? PrintedAt { get; set; }
    public List<ExaminationBatch> Batches { get; set; } = [];
    public List<ExaminationSubject> Subjects { get; set; } = [];
    public List<ExaminationQuestion> Questions { get; set; } = [];
    public List<PaperSet> PaperSets { get; set; } = [];
}
public class ExaminationBatch
{
    public Guid ExaminationId { get; set; }
    public Guid BatchId { get; set; }
    public Batch Batch { get; set; } = null!;
}
public class ExaminationSubject : Entity
{
    public Guid ExaminationId { get; set; }
    public Guid SubjectId { get; set; }
    public Subject Subject { get; set; } = null!;
    public int SortOrder { get; set; }
    public int QuestionCount { get; set; }
    public decimal PositiveMarks { get; set; }
    public decimal NegativeMarks { get; set; }
    public decimal UnansweredMarks { get; set; }
    public List<Guid> ChapterIds { get; set; } = [];
}
[NoAudit]
public class ExaminationQuestion : Entity
{
    public Guid ExaminationId { get; set; }
    public Guid ExaminationSubjectId { get; set; }
    public ExaminationSubject ExaminationSubject { get; set; } = null!;
    public Guid QuestionId { get; set; }
    public Question Question { get; set; } = null!;
    public int OrderNo { get; set; }
    /// <summary>Frozen copy of the question, written when the paper is locked.</summary>
    public string? SnapshotJson { get; set; }
}
public class PaperSet : AuditableEntity
{
    public Guid ExaminationId { get; set; }
    public Examination Examination { get; set; } = null!;
    public string SetCode { get; set; } = "";
    public int Version { get; set; } = 1;
    public string PaperCode { get; set; } = "";
    public long Seed { get; set; }
    public bool IsActive { get; set; } = true;
    public string ContentHash { get; set; } = "";
    public DateTime? PrintedAt { get; set; }
    public List<PaperSetQuestion> Questions { get; set; } = [];
}
[NoAudit]
public class PaperSetQuestion : Entity
{
    public Guid PaperSetId { get; set; }
    public Guid ExaminationQuestionId { get; set; }
    public ExaminationQuestion ExaminationQuestion { get; set; } = null!;
    public Guid OriginalQuestionId { get; set; }
    public Guid ExaminationSubjectId { get; set; }
    public int Position { get; set; }
    public List<PaperSetOptionMapping> Options { get; set; } = [];
}
[NoAudit]
public class PaperSetOptionMapping : Entity
{
    public Guid PaperSetQuestionId { get; set; }
    public string DisplayLabel { get; set; } = "";
    public string OriginalLabel { get; set; } = "";
}
public class AnswerKey : AuditableEntity
{
    public Guid ExaminationId { get; set; }
    public Guid PaperSetId { get; set; }
    public PaperSet PaperSet { get; set; } = null!;
    public int Version { get; set; }
    public AnswerKeyStatus Status { get; set; }
    public string? Reason { get; set; }
    public DateTime? ApprovedAt { get; set; }
    public Guid? ApprovedBy { get; set; }
    public List<AnswerKeyEntry> Entries { get; set; } = [];
}
[NoAudit]
public class AnswerKeyEntry : Entity
{
    public Guid AnswerKeyId { get; set; }
    public Guid PaperSetQuestionId { get; set; }
    public Guid OriginalQuestionId { get; set; }
    public int Position { get; set; }
    /// <summary>Printed option letter(s) accepted as correct in this set, e.g. "D" or "BD".</summary>
    public string CorrectOptions { get; set; } = "";
    public KeyDisposition Disposition { get; set; }
}
