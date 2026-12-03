namespace BMPatel.Domain.Entities;

public class AcademicYear : MasterEntity
{
    public DateOnly StartDate { get; set; }
    public DateOnly EndDate { get; set; }
    public bool IsCurrent { get; set; }
}
public class SchoolClass : MasterEntity
{
    public int Standard { get; set; }
    public string Stream { get; set; } = "Science";
}
public class Division : MasterEntity
{
    public Guid ClassId { get; set; }
    public SchoolClass Class { get; set; } = null!;
}
public class Batch : MasterEntity
{
    public Guid ClassId { get; set; }
    public SchoolClass Class { get; set; } = null!;
    public Guid AcademicYearId { get; set; }
    public AcademicYear AcademicYear { get; set; } = null!;
    public StudentGroup? Group { get; set; }
}
public class Subject : MasterEntity
{
    public string? NameGu { get; set; }
    public string? NameHi { get; set; }
    public string Color { get; set; } = "#1769AA";
    public int DisplayOrder { get; set; }
}
public class Chapter : MasterEntity
{
    public Guid SubjectId { get; set; }
    public Subject Subject { get; set; } = null!;
    public int Standard { get; set; }
    public int Number { get; set; }
}
public class Topic : MasterEntity
{
    public Guid ChapterId { get; set; }
    public Chapter Chapter { get; set; } = null!;
}
public class Student : AuditableEntity
{
    public string RollNumber { get; set; } = "";
    public string AdmissionNumber { get; set; } = "";
    public string FullName { get; set; } = "";
    public string? Gender { get; set; }
    public DateOnly? DateOfBirth { get; set; }
    public Guid AcademicYearId { get; set; }
    public AcademicYear AcademicYear { get; set; } = null!;
    public Guid ClassId { get; set; }
    public SchoolClass Class { get; set; } = null!;
    public Guid DivisionId { get; set; }
    public Division Division { get; set; } = null!;
    public Guid? BatchId { get; set; }
    public Batch? Batch { get; set; }
    public StudentGroup Group { get; set; }
    public Language Medium { get; set; }
    public string? PhotoPath { get; set; }
    public string? GuardianName { get; set; }
    public string? GuardianPhone { get; set; }
    public bool IsActive { get; set; } = true;
}
public class Teacher : MasterEntity
{
    public string? Email { get; set; }
    public string? Phone { get; set; }
    public string? Designation { get; set; }
    public List<TeacherSubject> Subjects { get; set; } = [];
}
public class TeacherSubject
{
    public Guid TeacherId { get; set; }
    public Teacher Teacher { get; set; } = null!;
    public Guid SubjectId { get; set; }
    public Subject Subject { get; set; } = null!;
}
public class ScannerDevice : MasterEntity
{
    public DeviceType Type { get; set; }
    /// <summary>Folder name under the configured scan-inbox root.</summary>
    public string? WatchFolder { get; set; }
    public int Dpi { get; set; } = 200;
    public bool Duplex { get; set; }
    /// <summary>Darkness at or above this is a filled bubble.</summary>
    public decimal FillThreshold { get; set; } = 0.45m;
    /// <summary>Darkness at or below this is an empty bubble. Between the two is ambiguous.</summary>
    public decimal BlankThreshold { get; set; } = 0.25m;
    public decimal MinConfidence { get; set; } = 0.60m;
    public DateTime? LastSeenAt { get; set; }
}
