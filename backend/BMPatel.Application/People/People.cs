using System.Globalization;
using System.Linq.Expressions;
using BMPatel.Application.Auth;
using BMPatel.Application.Common;
using BMPatel.Application.Masters;
using BMPatel.Domain.Entities;
using BMPatel.Domain.Security;
using FluentValidation;
using Microsoft.EntityFrameworkCore;

namespace BMPatel.Application.People;

// ---------- students ----------
public class StudentRow : IRow
{
    public Guid Id { get; init; }
    public uint Version { get; init; }
    [Col("Roll number")] public string RollNumber { get; init; } = "";
    [Col("Admission number")] public string AdmissionNumber { get; init; } = "";
    [Col("Full name")] public string FullName { get; init; } = "";
    [Col("Gender")] public string? Gender { get; init; }
    [Col("Date of birth")] public DateOnly? DateOfBirth { get; init; }
    public Guid AcademicYearId { get; init; }
    [Col("Academic year")] public string AcademicYearName { get; init; } = "";
    public Guid ClassId { get; init; }
    [Col("Class")] public string ClassName { get; init; } = "";
    public Guid DivisionId { get; init; }
    [Col("Division")] public string DivisionName { get; init; } = "";
    public Guid? BatchId { get; init; }
    [Col("Batch")] public string? BatchName { get; init; }
    [Col("Group")] public StudentGroup Group { get; init; }
    [Col("Medium")] public Language Medium { get; init; }
    [Col("Guardian")] public string? GuardianName { get; init; }
    [Col("Guardian phone")] public string? GuardianPhone { get; init; }
    public bool HasPhoto { get; init; }
    [Col("Active")] public bool IsActive { get; init; }
}
public class StudentInput : InputBase
{
    public string RollNumber { get; set; } = "";
    public string AdmissionNumber { get; set; } = "";
    public string FullName { get; set; } = "";
    public string? Gender { get; set; }
    public DateOnly? DateOfBirth { get; set; }
    public Guid AcademicYearId { get; set; }
    public Guid ClassId { get; set; }
    public Guid DivisionId { get; set; }
    public Guid? BatchId { get; set; }
    public StudentGroup Group { get; set; }
    public Language Medium { get; set; }
    public string? GuardianName { get; set; }
    public string? GuardianPhone { get; set; }
    public bool IsActive { get; set; } = true;
}
public class StudentValidator : AbstractValidator<StudentInput>
{
    public StudentValidator()
    {
        RuleFor(x => x.RollNumber).NotEmpty().Matches("^[0-9]{1,10}$").WithMessage("Roll number must be 1 to 10 digits, because it is bubbled on the OMR sheet.");
        RuleFor(x => x.AdmissionNumber).NotEmpty().MaximumLength(30);
        RuleFor(x => x.FullName).NotEmpty().MaximumLength(150);
        RuleFor(x => x.AcademicYearId).NotEmpty().WithMessage("Select an academic year.");
        RuleFor(x => x.ClassId).NotEmpty().WithMessage("Select a class.");
        RuleFor(x => x.DivisionId).NotEmpty().WithMessage("Select a division.");
        RuleFor(x => x.GuardianPhone).Matches("^[0-9+ -]{7,15}$").When(x => !string.IsNullOrEmpty(x.GuardianPhone)).WithMessage("Enter a valid phone number.");
    }
}
public class StudentService(IAppDbContext db, IExcelService x, IFileStorage files, IAuditService audit) : CrudService<Student, StudentRow, StudentInput>(db, x)
{
    protected override string EntityLabel => "Students";
    protected override string[] SearchFields => ["RollNumber", "AdmissionNumber", "FullName"];
    protected override string DefaultSort => "rollNumber";
    protected override Expression<Func<Student, StudentRow>> Projection => e => new()
    {
        Id = e.Id, Version = e.RowVersion, RollNumber = e.RollNumber, AdmissionNumber = e.AdmissionNumber, FullName = e.FullName, Gender = e.Gender, DateOfBirth = e.DateOfBirth,
        AcademicYearId = e.AcademicYearId, AcademicYearName = e.AcademicYear.Name, ClassId = e.ClassId, ClassName = e.Class.Name, DivisionId = e.DivisionId, DivisionName = e.Division.Name,
        BatchId = e.BatchId, BatchName = e.Batch == null ? null : e.Batch.Name, Group = e.Group, Medium = e.Medium, GuardianName = e.GuardianName, GuardianPhone = e.GuardianPhone, HasPhoto = e.PhotoPath != null, IsActive = e.IsActive,
    };
    protected override async Task ApplyAsync(Student e, StudentInput i, bool isNew, CancellationToken ct)
    {
        await UniqueAsync(s => s.RollNumber == i.RollNumber && s.AcademicYearId == i.AcademicYearId && s.Id != e.Id, "rollNumber", "This roll number is already used in this academic year.", ct);
        await UniqueAsync(s => s.AdmissionNumber == i.AdmissionNumber && s.Id != e.Id, "admissionNumber", "This admission number is already in use.", ct);
        await ExistsAsync<AcademicYear>(i.AcademicYearId, "academicYearId", "academic year", ct);
        if (!await Db.Set<Division>().AnyAsync(d => d.Id == i.DivisionId && d.ClassId == i.ClassId, ct)) throw new FieldErrorException("divisionId", "Select a division of the chosen class.");
        if (i.BatchId is { } b && !await Db.Set<Batch>().AnyAsync(d => d.Id == b && d.ClassId == i.ClassId, ct)) throw new FieldErrorException("batchId", "Select a batch of the chosen class.");
        e.RollNumber = i.RollNumber.Trim(); e.AdmissionNumber = i.AdmissionNumber.Trim(); e.FullName = i.FullName.Trim(); e.Gender = i.Gender; e.DateOfBirth = i.DateOfBirth; e.AcademicYearId = i.AcademicYearId; e.ClassId = i.ClassId;
        e.DivisionId = i.DivisionId; e.BatchId = i.BatchId; e.Group = i.Group; e.Medium = i.Medium; e.GuardianName = i.GuardianName; e.GuardianPhone = i.GuardianPhone; e.IsActive = i.IsActive;
    }
    protected override async Task BeforeDeleteAsync(Student e, CancellationToken ct)
    {
        await NotUsedAsync<StudentResult>(r => r.StudentId == e.Id, "results", ct); await NotUsedAsync<OmrSheet>(r => r.StudentId == e.Id, "OMR sheets", ct);
    }

    public async Task SetPhotoAsync(Guid id, string fileName, Stream s, CancellationToken ct)
    {
        var e = await Db.Set<Student>().GetAsync(id, ct);
        e.PhotoPath = await files.SaveAsync("photos", fileName, s, ct);
        await Db.SaveChangesAsync(ct);
    }
    public async Task<string?> PhotoPathAsync(Guid id, CancellationToken ct) => (await Db.Set<Student>().GetAsync(id, ct)).PhotoPath;

    public static readonly string[] ImportHeaders = ["Roll Number", "Admission Number", "Full Name", "Gender", "Date of Birth", "Academic Year", "Class", "Division", "Batch", "Group", "Medium", "Guardian Name", "Guardian Phone"];
    public byte[] ImportTemplate() => Excel.Template("Students", ImportHeaders,
        [["120999", "ADM-9999", "Sample Student", "Female", "2009-06-15", "2026-27", "Class 12 Science", "12-A", "12-A-ALPHA", "B", "English", "Sample Guardian", "9000000000"]],
        "Delete the sample row before importing. Academic Year, Class, Division and Batch must match existing codes or names. Group is A, B or AB. Medium is English, Gujarati or Hindi. Dates use YYYY-MM-DD.");

    /// <summary>Checks every row first. Nothing is saved unless all rows are valid.</summary>
    public async Task<ImportResult> ImportAsync(Stream s, CancellationToken ct)
    {
        var rows = Excel.Read(s);
        var errors = new List<ImportError>();
        var years = await Db.Set<AcademicYear>().ToListAsync(ct); var classes = await Db.Set<SchoolClass>().ToListAsync(ct);
        var divs = await Db.Set<Division>().ToListAsync(ct); var batches = await Db.Set<Batch>().ToListAsync(ct);
        var rolls = (await Db.Set<Student>().Select(t => new { t.RollNumber, t.AcademicYearId }).ToListAsync(ct)).Select(t => (t.RollNumber, t.AcademicYearId)).ToHashSet();
        var adms = (await Db.Set<Student>().Select(t => t.AdmissionNumber).ToListAsync(ct)).ToHashSet();
        var validator = new StudentValidator();
        static bool Match(MasterEntity m, string v) => m.Code.Equals(v, StringComparison.OrdinalIgnoreCase) || m.Name.Equals(v, StringComparison.OrdinalIgnoreCase);
        var list = new List<Student>();
        foreach (var (no, c) in rows)
        {
            string V(string k) => c.GetValueOrDefault(k, "").Trim();
            void Err(string f, string m) => errors.Add(new(no, f, m));
            var before = errors.Count;
            var year = years.FirstOrDefault(y => Match(y, V("academicyear"))); if (year is null) Err("Academic Year", $"'{V("academicyear")}' does not exist.");
            var cls = classes.FirstOrDefault(y => Match(y, V("class"))); if (cls is null) Err("Class", $"'{V("class")}' does not exist.");
            var div = divs.FirstOrDefault(y => Match(y, V("division")) && y.ClassId == cls?.Id); if (div is null) Err("Division", $"'{V("division")}' does not exist in this class.");
            Batch? batch = null;
            if (V("batch") != "") { batch = batches.FirstOrDefault(y => Match(y, V("batch")) && y.ClassId == cls?.Id); if (batch is null) Err("Batch", $"'{V("batch")}' does not exist in this class."); }
            if (!Enum.TryParse<StudentGroup>(V("group"), true, out var grp) || !Enum.IsDefined(grp)) Err("Group", "Use A, B or AB.");
            var medium = Language.English;
            if (V("medium") != "" && (!Enum.TryParse(V("medium"), true, out medium) || !Enum.IsDefined(medium))) Err("Medium", "Use English, Gujarati or Hindi.");
            DateOnly? dob = null;
            if (V("dateofbirth") != "") { if (DateOnly.TryParse(V("dateofbirth").Split(' ')[0], CultureInfo.InvariantCulture, out var d)) dob = d; else Err("Date of Birth", "Use YYYY-MM-DD."); }
            var input = new StudentInput { RollNumber = V("rollnumber"), AdmissionNumber = V("admissionnumber"), FullName = V("fullname"), AcademicYearId = year?.Id ?? Guid.NewGuid(), ClassId = cls?.Id ?? Guid.NewGuid(), DivisionId = div?.Id ?? Guid.NewGuid(), GuardianPhone = V("guardianphone") };
            foreach (var f in validator.Validate(input).Errors) Err(f.PropertyName, f.ErrorMessage);
            if (year is not null && !rolls.Add((input.RollNumber, year.Id))) Err("Roll Number", "Duplicate roll number in this academic year.");
            if (!adms.Add(input.AdmissionNumber)) Err("Admission Number", "Duplicate admission number.");
            if (errors.Count > before) continue;
            list.Add(new Student { RollNumber = input.RollNumber, AdmissionNumber = input.AdmissionNumber, FullName = input.FullName, Gender = V("gender") is "" ? null : V("gender"), DateOfBirth = dob, AcademicYearId = year!.Id, ClassId = cls!.Id, DivisionId = div!.Id, BatchId = batch?.Id, Group = grp, Medium = medium, GuardianName = V("guardianname") is "" ? null : V("guardianname"), GuardianPhone = V("guardianphone") is "" ? null : V("guardianphone") });
        }
        if (rows.Count == 0) errors.Add(new(1, "File", "The file has no data rows."));
        if (errors.Count > 0) return new(rows.Count, 0, errors.Select(e => e.Row).Distinct().Count(), errors);
        Db.Set<Student>().AddRange(list);
        audit.Log("Import", "Student", null, $"Imported {list.Count} students from Excel");
        await Db.SaveChangesAsync(ct);
        return new(rows.Count, list.Count, 0, errors);
    }
}

// ---------- teachers ----------
public class TeacherRow : MasterRow
{
    [Col("Designation")] public string? Designation { get; init; }
    [Col("Email")] public string? Email { get; init; }
    [Col("Phone")] public string? Phone { get; init; }
    public List<Guid> SubjectIds { get; init; } = [];
    public List<string> SubjectNames { get; init; } = [];
}
public class TeacherInput : MasterInput { public string? Designation { get; set; } public string? Email { get; set; } public string? Phone { get; set; } public List<Guid> SubjectIds { get; set; } = []; }
public class TeacherValidator : MasterInputValidator<TeacherInput>
{
    public TeacherValidator() { RuleFor(x => x.Email).EmailAddress().When(x => !string.IsNullOrEmpty(x.Email)); RuleFor(x => x.SubjectIds).NotEmpty().WithMessage("Assign at least one subject."); }
}
public class TeacherService(IAppDbContext db, IExcelService x) : MasterService<Teacher, TeacherRow, TeacherInput>(db, x)
{
    protected override string EntityLabel => "Teacher";
    protected override IQueryable<Teacher> ForEdit() => Db.Set<Teacher>().Include(t => t.Subjects);
    protected override Expression<Func<Teacher, TeacherRow>> Projection => e => new() { Id = e.Id, Version = e.RowVersion, Code = e.Code, Name = e.Name, IsActive = e.IsActive, Designation = e.Designation, Email = e.Email, Phone = e.Phone, SubjectIds = e.Subjects.Select(s => s.SubjectId).ToList(), SubjectNames = e.Subjects.Select(s => s.Subject.Name).ToList() };
    protected override async Task ApplyAsync(Teacher e, TeacherInput i, bool isNew, CancellationToken ct)
    {
        await base.ApplyAsync(e, i, isNew, ct);
        var ids = i.SubjectIds.Distinct().ToList();
        if (await Db.Set<Subject>().CountAsync(s => ids.Contains(s.Id), ct) != ids.Count) throw new FieldErrorException("subjectIds", "Select valid subjects.");
        e.Designation = i.Designation; e.Email = i.Email; e.Phone = i.Phone;
        e.Subjects.RemoveAll(s => !ids.Contains(s.SubjectId));
        foreach (var id in ids.Where(id => e.Subjects.All(s => s.SubjectId != id))) e.Subjects.Add(new TeacherSubject { TeacherId = e.Id, SubjectId = id });
    }
    protected override Task BeforeDeleteAsync(Teacher e, CancellationToken ct) => NotUsedAsync<User>(u => u.TeacherId == e.Id, "a user account", ct);
}

// ---------- users ----------
public class UserRow : IRow
{
    public Guid Id { get; init; }
    public uint Version { get; init; }
    [Col("User name")] public string UserName { get; init; } = "";
    [Col("Full name")] public string FullName { get; init; } = "";
    [Col("Email")] public string? Email { get; init; }
    [Col("Phone")] public string? Phone { get; init; }
    public Guid RoleId { get; init; }
    [Col("Role")] public string RoleName { get; init; } = "";
    public Guid? TeacherId { get; init; }
    public Guid? StudentId { get; init; }
    [Col("Active")] public bool IsActive { get; init; }
    [Col("Last login")] public DateTime? LastLoginAt { get; init; }
    public bool IsLocked { get; init; }
}
public class UserInput : InputBase
{
    public string UserName { get; set; } = "";
    public string FullName { get; set; } = "";
    public string? Email { get; set; }
    public string? Phone { get; set; }
    public Guid RoleId { get; set; }
    public Guid? TeacherId { get; set; }
    public Guid? StudentId { get; set; }
    public bool IsActive { get; set; } = true;
    /// <summary>Required for a new user. On edit, a value resets the password.</summary>
    public string? Password { get; set; }
}
public class UserValidator : AbstractValidator<UserInput>
{
    public UserValidator()
    {
        RuleFor(x => x.UserName).NotEmpty().Matches("^[A-Za-z0-9._-]{3,50}$").WithMessage("Use 3 to 50 letters, numbers, . _ or -.");
        RuleFor(x => x.FullName).NotEmpty().MaximumLength(150);
        RuleFor(x => x.Email).EmailAddress().When(x => !string.IsNullOrEmpty(x.Email));
        RuleFor(x => x.RoleId).NotEmpty().WithMessage("Select a role.");
        RuleFor(x => x.Password!).StrongPassword().When(x => !string.IsNullOrEmpty(x.Password));
    }
}
public class UserService(IAppDbContext db, IExcelService x, IPasswordService passwords, ICurrentUser me, IAuditService audit) : CrudService<User, UserRow, UserInput>(db, x)
{
    protected override string EntityLabel => "Users";
    protected override string[] SearchFields => ["UserName", "FullName", "Email"];
    protected override string DefaultSort => "fullName";
    protected override Expression<Func<User, UserRow>> Projection => e => new() { Id = e.Id, Version = e.RowVersion, UserName = e.UserName, FullName = e.FullName, Email = e.Email, Phone = e.Phone, RoleId = e.RoleId, RoleName = e.Role.Name, TeacherId = e.TeacherId, StudentId = e.StudentId, IsActive = e.IsActive, LastLoginAt = e.LastLoginAt, IsLocked = e.LockedUntil != null && e.LockedUntil > DateTime.UtcNow };
    protected override async Task ApplyAsync(User e, UserInput i, bool isNew, CancellationToken ct)
    {
        var name = i.UserName.Trim().ToLowerInvariant();
        await UniqueAsync(u => u.UserName == name && u.Id != e.Id, "userName", "This user name is already in use.", ct);
        var role = await Db.Set<Role>().FirstOrDefaultAsync(r => r.Id == i.RoleId, ct) ?? throw new FieldErrorException("roleId", "Select a valid role.");
        if (role.Code == RoleCodes.Teacher && i.TeacherId is null) throw new FieldErrorException("teacherId", "Link a teacher record.");
        if (role.Code == RoleCodes.Student && i.StudentId is null) throw new FieldErrorException("studentId", "Link a student record.");
        if (isNew && string.IsNullOrEmpty(i.Password)) throw new FieldErrorException("password", "Enter a first password.");
        if (!isNew && e.Id == me.UserId && (!i.IsActive || e.RoleId != i.RoleId)) throw new BusinessException("You cannot deactivate your own account or change your own role.");
        if (!isNew && e.RoleId != i.RoleId) await KeepOneOwnerAsync(e, ct);
        if (!isNew && e.IsActive && !i.IsActive) await KeepOneOwnerAsync(e, ct);
        if (!isNew && (e.RoleId != i.RoleId || e.IsActive != i.IsActive)) { e.SecurityStamp = Guid.NewGuid().ToString("N"); }
        e.UserName = name; e.FullName = i.FullName.Trim(); e.Email = string.IsNullOrWhiteSpace(i.Email) ? null : i.Email.Trim().ToLowerInvariant(); e.Phone = i.Phone; e.RoleId = i.RoleId; e.IsActive = i.IsActive;
        e.TeacherId = role.Code == RoleCodes.Teacher ? i.TeacherId : null; e.StudentId = role.Code == RoleCodes.Student ? i.StudentId : null;
        if (!string.IsNullOrEmpty(i.Password))
        {
            e.PasswordHash = passwords.Hash(i.Password); e.MustChangePassword = true; e.SecurityStamp = Guid.NewGuid().ToString("N"); e.FailedLogins = 0; e.LockedUntil = null;
            if (!isNew) audit.Log("PasswordReset", "User", e.Id, $"Password of {e.UserName} was reset by an administrator");
        }
    }
    protected override async Task BeforeDeleteAsync(User e, CancellationToken ct)
    {
        if (e.Id == me.UserId) throw new BusinessException("You cannot delete your own account.");
        await KeepOneOwnerAsync(e, ct);
        e.SecurityStamp = Guid.NewGuid().ToString("N");
    }
    private async Task KeepOneOwnerAsync(User e, CancellationToken ct)
    {
        var owner = await Db.Set<Role>().Where(r => r.Code == RoleCodes.Owner).Select(r => r.Id).FirstAsync(ct);
        if (e.RoleId == owner && !await Db.Set<User>().AnyAsync(u => u.RoleId == owner && u.IsActive && u.Id != e.Id, ct)) throw new BusinessException("At least one active Owner account must remain.");
    }
    public async Task UnlockAsync(Guid id, CancellationToken ct)
    {
        var e = await Db.Set<User>().GetAsync(id, ct); e.FailedLogins = 0; e.LockedUntil = null; await Db.SaveChangesAsync(ct);
    }
}

// ---------- roles ----------
public class RoleRow : MasterRow { [Col("Description")] public string? Description { get; init; } public bool IsSystem { get; init; } [Col("Users")] public int UserCount { get; init; } public List<string> Permissions { get; init; } = []; }
public class RoleInput : MasterInput { public string? Description { get; set; } public List<string> Permissions { get; set; } = []; }
public class RoleValidator : MasterInputValidator<RoleInput>;
public class RoleService(IAppDbContext db, IExcelService x, IPermissionCache cache) : MasterService<Role, RoleRow, RoleInput>(db, x)
{
    protected override string EntityLabel => "Role";
    protected override string DefaultSort => "name";
    protected override IQueryable<Role> ForEdit() => Db.Set<Role>().Include(r => r.Permissions);
    protected override Expression<Func<Role, RoleRow>> Projection => e => new() { Id = e.Id, Version = e.RowVersion, Code = e.Code, Name = e.Name, IsActive = e.IsActive, Description = e.Description, IsSystem = e.IsSystem, UserCount = Db.Set<User>().Count(u => u.RoleId == e.Id), Permissions = e.Permissions.Select(p => p.Permission.Code).ToList() };
    protected override async Task ApplyAsync(Role e, RoleInput i, bool isNew, CancellationToken ct)
    {
        if (e.IsSystem) { i.Code = e.Code; i.IsActive = true; }
        if (e.Code == RoleCodes.Owner) throw new BusinessException("The Owner role always has every permission and cannot be changed.");
        await base.ApplyAsync(e, i, isNew, ct);
        e.Description = i.Description;
        var perms = await Db.Set<Permission>().Where(p => i.Permissions.Contains(p.Code)).ToListAsync(ct);
        e.Permissions.RemoveAll(rp => perms.All(p => p.Id != rp.PermissionId));
        foreach (var p in perms.Where(p => e.Permissions.All(rp => rp.PermissionId != p.Id))) e.Permissions.Add(new RolePermission { RoleId = e.Id, PermissionId = p.Id });
        // Touch the role so that a permission-only change still appears in the audit log.
        e.UpdatedAt = DateTime.UtcNow;
    }
    protected override Task AfterSaveAsync(Role e, RoleInput i, bool isNew, CancellationToken ct) { cache.Clear(); return Task.CompletedTask; }
    protected override async Task BeforeDeleteAsync(Role e, CancellationToken ct)
    {
        if (e.IsSystem) throw new BusinessException("Built-in roles cannot be deleted.");
        await NotUsedAsync<User>(u => u.RoleId == e.Id, "user accounts", ct);
    }
}
