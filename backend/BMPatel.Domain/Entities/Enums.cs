namespace BMPatel.Domain.Entities;

public enum StudentGroup { A, B, AB }
public enum Language { English, Gujarati, Hindi }
public enum Difficulty { Easy, Medium, Hard }
public enum QuestionStatus { Draft, Submitted, Reviewed, Approved, Available, Rejected, Retired }
public enum ExamStatus { Draft, Submitted, Approved, Locked, Scanning, Evaluated, Verified, Published, Cancelled }
public enum MultipleMarkPolicy { Negative, Zero }
public enum AnswerKeyStatus { Draft, PendingApproval, Approved, Superseded, Rejected }
/// <summary>Normal: compare with the key. Bonus: full marks to every student. Cancelled: no marks for anyone.</summary>
public enum KeyDisposition { Normal, Bonus, Cancelled }
public enum SheetStatus { Generated, Printed, Scanned, Evaluated, Void }
public enum DeviceType { AdfScanner, Flatbed, FolderWatch, Upload }
public enum BatchStatus { Open, Processing, Completed, Closed }
public enum FileStatus { Queued, Processing, Done, Failed, Duplicate }
public enum ScanStatus { Processed, NeedsReview, Failed, Duplicate, Superseded, Rejected }
public enum ResponseClass { Answered, Blank, Multiple, Ambiguous }
public enum ExceptionType { UnreadableImage, AlignmentFailed, SheetNotIdentified, WrongExam, UnknownRoll, RollMismatch, PaperSetUnknown, DuplicateSheet, DuplicateStudent, AmbiguousMarks, MultipleMarks, LowQuality, PaperSetMismatch, NotEligible }
public enum ReviewStatus { Applied, PendingApproval, Approved, Rejected }
public enum RunStatus { Draft, Verified, Published, Superseded, Rejected }
public enum AnswerOutcome { Correct, Incorrect, Unanswered, Multiple, Bonus, Cancelled }
