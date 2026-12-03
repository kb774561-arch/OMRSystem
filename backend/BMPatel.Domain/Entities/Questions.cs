namespace BMPatel.Domain.Entities;

public class Question : AuditableEntity
{
    public string QuestionNo { get; set; } = "";
    public Guid SubjectId { get; set; }
    public Subject Subject { get; set; } = null!;
    public Guid ChapterId { get; set; }
    public Chapter Chapter { get; set; } = null!;
    public Guid? TopicId { get; set; }
    public Topic? Topic { get; set; }
    public Difficulty Difficulty { get; set; }
    public Language Language { get; set; }
    /// <summary>Plain text; inline LaTeX between $...$, chemistry as $\ce{...}$.</summary>
    public string Text { get; set; } = "";
    public string? Formula { get; set; }
    public string? ImagePath { get; set; }
    public string? Explanation { get; set; }
    public decimal Marks { get; set; } = 1;
    public string CorrectOption { get; set; } = "";
    public QuestionStatus Status { get; set; }
    public string? Source { get; set; }
    public List<QuestionOption> Options { get; set; } = [];
    public List<QuestionApproval> Approvals { get; set; } = [];
}
[NoAudit]
public class QuestionOption : Entity
{
    public Guid QuestionId { get; set; }
    public string Label { get; set; } = "";
    public string Text { get; set; } = "";
    public string? ImagePath { get; set; }
}
public class QuestionApproval : Entity
{
    public Guid QuestionId { get; set; }
    public QuestionStatus FromStatus { get; set; }
    public QuestionStatus ToStatus { get; set; }
    public string? Remarks { get; set; }
    public Guid UserId { get; set; }
    public string UserName { get; set; } = "";
    public DateTime At { get; set; }
}
