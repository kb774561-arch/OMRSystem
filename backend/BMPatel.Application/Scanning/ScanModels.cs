using BMPatel.Application.Common;
using BMPatel.Domain.Entities;
using BMPatel.Domain.Services;

namespace BMPatel.Application.Scanning;

// ---------- worker contract ----------
public record WorkerOptions(double FillThreshold, double BlankThreshold, double MinConfidence, int QuestionCount);
public record WorkerBubble(string Label, double Fill, double X, double Y, double R);
public record WorkerMark(string Class, string Options, double Confidence, List<WorkerBubble> Bubbles);
public record WorkerAnswer(int No, string Class, string Options, double Confidence, List<WorkerBubble> Bubbles);
public record WorkerPage(bool Ok, string? ErrorCode, string? Error, List<string> Log, System.Text.Json.JsonElement? Quality, bool LowQuality, string? Qr, int? PageNo, int Rotation, double Confidence, double PxPerMm,
    List<WorkerMark>? Roll, WorkerMark? Set, List<WorkerAnswer>? Answers, string? NormalizedJpeg, string? OriginalJpeg);
public interface IOmrWorker
{
    Task<int> PageCountAsync(byte[] file, string name, CancellationToken ct);
    Task<WorkerPage> ProcessAsync(byte[] file, string name, int page, OmrLayout layout, WorkerOptions options, CancellationToken ct);
    Task<bool> HealthyAsync(CancellationToken ct);
}

// ---------- DTOs ----------
public class BatchRow : IRow
{
    public Guid Id { get; init; }
    public uint Version { get; init; }
    [Col("Batch")] public string BatchNo { get; init; } = "";
    public Guid ExaminationId { get; init; }
    [Col("Exam code")] public string ExamCode { get; init; } = "";
    [Col("Examination")] public string ExamName { get; init; } = "";
    public Guid? ScannerDeviceId { get; init; }
    [Col("Scanner")] public string? ScannerName { get; init; }
    [Col("Status")] public BatchStatus Status { get; init; }
    public string? Notes { get; init; }
    [Col("Files")] public int Files { get; init; }
    public int FilesPending { get; init; }
    public int FilesFailed { get; init; }
    public int PagesTotal { get; init; }
    public int PagesDone { get; init; }
    [Col("Sheets read")] public int Total { get; init; }
    [Col("Processed")] public int Processed { get; init; }
    [Col("Pending review")] public int NeedsReview { get; init; }
    [Col("Failed")] public int Failed { get; init; }
    [Col("Duplicate")] public int Duplicate { get; init; }
    [Col("Unknown roll")] public int UnknownRoll { get; init; }
    [Col("Multiple marks")] public int MultipleMarks { get; init; }
    [Col("Created by")] public string? CreatedByName { get; init; }
    [Col("Created at")] public DateTime CreatedAt { get; init; }
}
public class FileRow : IRow
{
    public Guid Id { get; init; }
    public uint Version { get; init; }
    public string OriginalName { get; init; } = "";
    public long SizeBytes { get; init; }
    public int PageCount { get; init; }
    public int PagesDone { get; init; }
    public int Attempts { get; init; }
    public FileStatus Status { get; init; }
    public string? Error { get; init; }
    public DateTime CreatedAt { get; init; }
}
public class ResultRow : IRow
{
    public Guid Id { get; init; }
    public uint Version { get; init; }
    public Guid ExaminationId { get; init; }
    [Col("Exam")] public string ExamCode { get; init; } = "";
    public Guid ScanBatchId { get; init; }
    [Col("Batch")] public string BatchNo { get; init; } = "";
    [Col("File")] public string FileName { get; init; } = "";
    [Col("File page")] public int FilePageNo { get; init; }
    [Col("Sheet ID")] public string? SheetNo { get; init; }
    [Col("Sheet page")] public int? SheetPageNo { get; init; }
    [Col("Roll read")] public string? DetectedRoll { get; init; }
    [Col("Roll number")] public string? RollNumber { get; init; }
    [Col("Student")] public string? StudentName { get; init; }
    [Col("Set")] public string? SetCode { get; init; }
    [Col("Confidence")] public decimal Confidence { get; init; }
    [Col("Status")] public ScanStatus Status { get; init; }
    public bool IsActive { get; init; }
    public int OpenExceptions { get; init; }
    public int PendingReviews { get; init; }
    [Col("Problem")] public string? Problem { get; init; }
    public DateTime CreatedAt { get; init; }
}
public record ResponseDto(int QuestionNo, ResponseClass DetectedClass, string DetectedOptions, decimal Confidence, List<WorkerBubble> Bubbles, ResponseClass FinalClass, string FinalOptions, bool NeedsReview, bool IsCorrected);
public record ExceptionDto(Guid Id, ExceptionType Type, string Message, DateTime CreatedAt, DateTime? ResolvedAt, string? Resolution);
public record ReviewDto(Guid Id, string Field, string? OldValue, string? NewValue, string Reason, string ReviewerName, DateTime At, ReviewStatus Status, string? ApproverName, DateTime? ApprovedAt);
public class ResultDetail
{
    public ResultRow Result { get; init; } = null!;
    public string ExamName { get; init; } = "";
    public string? DetectedSheetNo { get; init; }
    public string? DetectedSet { get; init; }
    public bool IsPreprinted { get; init; }
    public decimal? PixelsPerMm { get; init; }
    public bool HasNormalized { get; init; }
    public bool HasOriginal { get; init; }
    public string? ProcessingLog { get; init; }
    public string? QualityJson { get; init; }
    public int Attempt { get; init; }
    public List<ResponseDto> Responses { get; init; } = [];
    public List<ExceptionDto> Exceptions { get; init; } = [];
    public List<ReviewDto> Reviews { get; init; } = [];
    public List<string> SetCodes { get; init; } = [];
    public Guid? ActiveDuplicateId { get; init; }
    public bool CanReview { get; init; }
    public bool NeedsApproval { get; init; }
    public Guid? PreviousId { get; init; }
    public Guid? NextId { get; init; }
}
public class BatchInput { public Guid ExaminationId { get; set; } public Guid? ScannerDeviceId { get; set; } public string? Notes { get; set; } }
public class CorrectionInput
{
    /// <summary>"Q12", "ROLL", "SET" or "SHEET".</summary>
    public string Field { get; set; } = "";
    /// <summary>Q: "" blank, "B" one answer, "BD" multiple. ROLL: roll number. SET: set letter. SHEET: sheet ID.</summary>
    public string Value { get; set; } = "";
    public string Reason { get; set; } = "";
}
public class ResolveInput { public string Reason { get; set; } = ""; }
