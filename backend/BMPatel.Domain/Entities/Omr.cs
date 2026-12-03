namespace BMPatel.Domain.Entities;

public class OmrTemplate : MasterEntity
{
    public string? Description { get; set; }
    public List<OmrTemplateVersion> Versions { get; set; } = [];
}
public class OmrTemplateVersion : AuditableEntity
{
    public Guid OmrTemplateId { get; set; }
    public OmrTemplate OmrTemplate { get; set; } = null!;
    public int Version { get; set; }
    public int QuestionCount { get; set; }
    public int OptionCount { get; set; } = 4;
    public int RollDigits { get; set; } = 6;
    public int SetCount { get; set; } = 26;
    public int Columns { get; set; } = 4;
    public int QuestionsPerPage { get; set; }
    public int PageCount { get; set; }
    public string LayoutJson { get; set; } = "";
    /// <summary>True once a sheet has been printed. A locked coordinate map can never change.</summary>
    public bool IsLocked { get; set; }
}
public class OmrSheet : AuditableEntity
{
    public string SheetNo { get; set; } = "";
    public Guid ExaminationId { get; set; }
    public Examination Examination { get; set; } = null!;
    public Guid OmrTemplateVersionId { get; set; }
    public OmrTemplateVersion OmrTemplateVersion { get; set; } = null!;
    public Guid? StudentId { get; set; }
    public Student? Student { get; set; }
    public Guid? PaperSetId { get; set; }
    public PaperSet? PaperSet { get; set; }
    public bool IsPreprinted { get; set; }
    public SheetStatus Status { get; set; }
    public DateTime? PrintedAt { get; set; }
}
public class ScanBatch : AuditableEntity
{
    public string BatchNo { get; set; } = "";
    public Guid ExaminationId { get; set; }
    public Examination Examination { get; set; } = null!;
    public Guid? ScannerDeviceId { get; set; }
    public ScannerDevice? ScannerDevice { get; set; }
    public BatchStatus Status { get; set; }
    public string? Notes { get; set; }
    public List<ScanFile> Files { get; set; } = [];
}
[NoAudit]
public class ScanFile : AuditableEntity
{
    public Guid ScanBatchId { get; set; }
    public ScanBatch ScanBatch { get; set; } = null!;
    public string OriginalName { get; set; } = "";
    public string StoragePath { get; set; } = "";
    public string Sha256 { get; set; } = "";
    public long SizeBytes { get; set; }
    public int PageCount { get; set; }
    public int PagesDone { get; set; }
    public int Attempts { get; set; }
    public FileStatus Status { get; set; }
    public string? Error { get; set; }
}
[NoAudit]
public class ScanResult : AuditableEntity
{
    public Guid ExaminationId { get; set; }
    public Guid ScanBatchId { get; set; }
    public ScanBatch ScanBatch { get; set; } = null!;
    public Guid ScanFileId { get; set; }
    public ScanFile ScanFile { get; set; } = null!;
    public int FilePageNo { get; set; }
    public Guid? OmrSheetId { get; set; }
    public OmrSheet? OmrSheet { get; set; }
    public int? SheetPageNo { get; set; }
    public Guid? StudentId { get; set; }
    public Student? Student { get; set; }
    public Guid? PaperSetId { get; set; }
    public PaperSet? PaperSet { get; set; }
    public string? DetectedSheetNo { get; set; }
    public string? DetectedRoll { get; set; }
    public string? DetectedSet { get; set; }
    public decimal Confidence { get; set; }
    public ScanStatus Status { get; set; }
    /// <summary>Only one active result may exist for a sheet page. Enforced by a unique index.</summary>
    public bool IsActive { get; set; }
    public string? OriginalImagePath { get; set; }
    public string? NormalizedImagePath { get; set; }
    public decimal? PixelsPerMm { get; set; }
    public string? QualityJson { get; set; }
    public string? ProcessingLog { get; set; }
    public int Attempt { get; set; } = 1;
    public List<DetectedResponse> Responses { get; set; } = [];
    public List<ScanException> Exceptions { get; set; } = [];
    public List<ScanReview> Reviews { get; set; } = [];
}
[NoAudit]
public class DetectedResponse : Entity
{
    public Guid ScanResultId { get; set; }
    public int QuestionNo { get; set; }
    public ResponseClass DetectedClass { get; set; }
    public string DetectedOptions { get; set; } = "";
    public decimal Confidence { get; set; }
    /// <summary>Bubble darkness and pixel position for each option.</summary>
    public string BubblesJson { get; set; } = "[]";
    public ResponseClass FinalClass { get; set; }
    public string FinalOptions { get; set; } = "";
    public bool NeedsReview { get; set; }
    public bool IsCorrected { get; set; }
}
public class ScanException : Entity
{
    public Guid ScanResultId { get; set; }
    public ExceptionType Type { get; set; }
    public string Message { get; set; } = "";
    public DateTime CreatedAt { get; set; }
    public DateTime? ResolvedAt { get; set; }
    public Guid? ResolvedBy { get; set; }
    public string? Resolution { get; set; }
}
public class ScanReview : Entity
{
    public Guid ScanResultId { get; set; }
    public ScanResult ScanResult { get; set; } = null!;
    /// <summary>"Q12", "ROLL" or "SET".</summary>
    public string Field { get; set; } = "";
    public string? OldValue { get; set; }
    public string? NewValue { get; set; }
    public string Reason { get; set; } = "";
    public Guid ReviewerId { get; set; }
    public string ReviewerName { get; set; } = "";
    public DateTime At { get; set; }
    public ReviewStatus Status { get; set; }
    public Guid? ApprovedBy { get; set; }
    public string? ApproverName { get; set; }
    public DateTime? ApprovedAt { get; set; }
}
