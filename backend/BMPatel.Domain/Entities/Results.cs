namespace BMPatel.Domain.Entities;

public class EvaluationRun : AuditableEntity
{
    public Guid ExaminationId { get; set; }
    public Examination Examination { get; set; } = null!;
    public int RunNo { get; set; }
    public RunStatus Status { get; set; }
    public int AnswerKeyVersion { get; set; }
    public string? Reason { get; set; }
    public int StudentsEvaluated { get; set; }
    public int SheetsExcluded { get; set; }
    public bool IsCurrent { get; set; } = true;
    public DateTime? VerifiedAt { get; set; }
    public DateTime? PublishedAt { get; set; }
}
[NoAudit]
public class StudentResult : AuditableEntity
{
    public Guid EvaluationRunId { get; set; }
    public EvaluationRun EvaluationRun { get; set; } = null!;
    public Guid ExaminationId { get; set; }
    public Examination Examination { get; set; } = null!;
    public Guid StudentId { get; set; }
    public Student Student { get; set; } = null!;
    public Guid PaperSetId { get; set; }
    public PaperSet PaperSet { get; set; } = null!;
    public Guid AnswerKeyId { get; set; }
    public int Correct { get; set; }
    public int Incorrect { get; set; }
    public int Unanswered { get; set; }
    public int MultipleMarked { get; set; }
    public int BonusCount { get; set; }
    public decimal TotalMarks { get; set; }
    public decimal MaxMarks { get; set; }
    public decimal Percentage { get; set; }
    public int Rank { get; set; }
    public int? BatchRank { get; set; }
    public int ClassRank { get; set; }
    public bool IsActive { get; set; } = true;
    public List<SubjectResult> SubjectResults { get; set; } = [];
    public List<StudentAnswer> Answers { get; set; } = [];
}
[NoAudit]
public class SubjectResult : Entity
{
    public Guid StudentResultId { get; set; }
    public Guid SubjectId { get; set; }
    public Subject Subject { get; set; } = null!;
    public int Correct { get; set; }
    public int Incorrect { get; set; }
    public int Unanswered { get; set; }
    public int MultipleMarked { get; set; }
    public decimal Marks { get; set; }
    public decimal MaxMarks { get; set; }
}
[NoAudit]
public class StudentAnswer : Entity
{
    public Guid StudentResultId { get; set; }
    public StudentResult StudentResult { get; set; } = null!;
    public int Position { get; set; }
    public Guid QuestionId { get; set; }
    public Question Question { get; set; } = null!;
    public Guid SubjectId { get; set; }
    public string Marked { get; set; } = "";
    /// <summary>The same mark expressed in the original (unshuffled) option letters.</summary>
    public string MarkedOriginal { get; set; } = "";
    public string CorrectOptions { get; set; } = "";
    public AnswerOutcome Outcome { get; set; }
    public decimal Marks { get; set; }
}
public class ResultApproval : Entity
{
    public Guid EvaluationRunId { get; set; }
    public Guid ExaminationId { get; set; }
    public string Action { get; set; } = "";
    public string? Remarks { get; set; }
    public Guid UserId { get; set; }
    public string UserName { get; set; } = "";
    public DateTime At { get; set; }
}
