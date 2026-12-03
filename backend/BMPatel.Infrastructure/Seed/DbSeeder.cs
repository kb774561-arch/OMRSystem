using System.Security.Cryptography;
using BMPatel.Application.Auth;
using BMPatel.Application.Documents;
using BMPatel.Application.Omr;
using BMPatel.Domain.Entities;
using BMPatel.Domain.Security;
using BMPatel.Domain.Services;
using BMPatel.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace BMPatel.Infrastructure.Seed;

/// <summary>Safe to run on every start: it only adds what is missing.</summary>
public class DbSeeder(AppDbContext db, IPasswordService passwords, ILogger<DbSeeder> log)
{
    public const string DemoPassword = "Demo@2026";

    public async Task RunAsync(bool demo, string? ownerPassword, CancellationToken ct = default)
    {
        await PermissionsAsync(ct);
        await SettingsAsync(ct);
        await MastersAsync(ct);
        if (!await db.Users.IgnoreQueryFilters().AnyAsync(ct)) await FirstOwnerAsync(demo, ownerPassword, ct);
        if (demo && !await db.Students.IgnoreQueryFilters().AnyAsync(ct)) await DemoAsync(ct);
    }

    private async Task PermissionsAsync(CancellationToken ct)
    {
        var have = await db.Permissions.ToListAsync(ct);
        foreach (var (code, module, name) in Perms.All)
        {
            var p = have.FirstOrDefault(x => x.Code == code);
            if (p is null) db.Permissions.Add(new() { Code = code, Module = module, Name = name }); else { p.Module = module; p.Name = name; }
        }
        await db.SaveChangesAsync(ct);
        var all = await db.Permissions.ToDictionaryAsync(p => p.Code, p => p.Id, ct);
        foreach (var (code, name, desc) in new[] { (RoleCodes.Owner, "Owner / Super Admin", "Complete system administration"), (RoleCodes.Head, "Science Department Head", "Schedules, approvals, verification and publishing"), (RoleCodes.Teacher, "Subject Teacher", "Questions and papers of assigned subjects"), (RoleCodes.Helper, "Helper Staff", "Printing, scanning and scan exceptions"), (RoleCodes.Student, "Student", "Own published results") })
        {
            var role = await db.Roles.Include(r => r.Permissions).FirstOrDefaultAsync(r => r.Code == code, ct);
            if (role is null) { role = new Role { Code = code, Name = name, Description = desc, IsSystem = true, Permissions = Perms.Defaults[code].Select(c => new RolePermission { PermissionId = all[c] }).ToList() }; db.Roles.Add(role); }
            // The Owner always receives new permissions. Other roles keep what the school chose.
            else if (code == RoleCodes.Owner) foreach (var c in Perms.Defaults[code].Where(c => role.Permissions.All(p => p.PermissionId != all[c]))) role.Permissions.Add(new() { RoleId = role.Id, PermissionId = all[c] });
        }
        await db.SaveChangesAsync(ct);
    }

    private async Task SettingsAsync(CancellationToken ct)
    {
        var have = await db.ApplicationSettings.Select(s => s.Key).ToListAsync(ct);
        foreach (var d in SettingsService.Defaults.Where(d => !have.Contains(d.Key))) db.ApplicationSettings.Add(new() { Key = d.Key, Value = d.Value, Group = d.Group, Label = d.Label, DataType = d.Type });
        await db.SaveChangesAsync(ct);
    }

    private static readonly (string Sub, int Std, string[] Names)[] Chapters =
    [
        ("PHY", 11, ["Units and Measurements", "Motion in a Straight Line", "Motion in a Plane", "Laws of Motion", "Work, Energy and Power", "System of Particles and Rotational Motion", "Gravitation", "Mechanical Properties of Solids", "Mechanical Properties of Fluids", "Thermal Properties of Matter", "Thermodynamics", "Kinetic Theory", "Oscillations", "Waves"]),
        ("PHY", 12, ["Electric Charges and Fields", "Electrostatic Potential and Capacitance", "Current Electricity", "Moving Charges and Magnetism", "Magnetism and Matter", "Electromagnetic Induction", "Alternating Current", "Electromagnetic Waves", "Ray Optics and Optical Instruments", "Wave Optics", "Dual Nature of Radiation and Matter", "Atoms", "Nuclei", "Semiconductor Electronics"]),
        ("CHE", 11, ["Some Basic Concepts of Chemistry", "Structure of Atom", "Classification of Elements and Periodicity in Properties", "Chemical Bonding and Molecular Structure", "Thermodynamics", "Equilibrium", "Redox Reactions", "Organic Chemistry: Some Basic Principles and Techniques", "Hydrocarbons"]),
        ("CHE", 12, ["Solutions", "Electrochemistry", "Chemical Kinetics", "The d- and f-Block Elements", "Coordination Compounds", "Haloalkanes and Haloarenes", "Alcohols, Phenols and Ethers", "Aldehydes, Ketones and Carboxylic Acids", "Amines", "Biomolecules"]),
        ("MAT", 11, ["Sets", "Relations and Functions", "Trigonometric Functions", "Complex Numbers and Quadratic Equations", "Linear Inequalities", "Permutations and Combinations", "Binomial Theorem", "Sequences and Series", "Straight Lines", "Conic Sections", "Introduction to Three Dimensional Geometry", "Limits and Derivatives", "Statistics", "Probability"]),
        ("MAT", 12, ["Relations and Functions", "Inverse Trigonometric Functions", "Matrices", "Determinants", "Continuity and Differentiability", "Application of Derivatives", "Integrals", "Application of Integrals", "Differential Equations", "Vector Algebra", "Three Dimensional Geometry", "Linear Programming", "Probability"]),
        ("BIO", 11, ["The Living World", "Biological Classification", "Plant Kingdom", "Animal Kingdom", "Morphology of Flowering Plants", "Anatomy of Flowering Plants", "Structural Organisation in Animals", "Cell: The Unit of Life", "Biomolecules", "Cell Cycle and Cell Division", "Photosynthesis in Higher Plants", "Respiration in Plants", "Plant Growth and Development", "Breathing and Exchange of Gases", "Body Fluids and Circulation", "Excretory Products and their Elimination", "Locomotion and Movement", "Neural Control and Coordination", "Chemical Coordination and Integration"]),
        ("BIO", 12, ["Sexual Reproduction in Flowering Plants", "Human Reproduction", "Reproductive Health", "Principles of Inheritance and Variation", "Molecular Basis of Inheritance", "Evolution", "Human Health and Disease", "Microbes in Human Welfare", "Biotechnology: Principles and Processes", "Biotechnology and its Applications", "Organisms and Populations", "Ecosystem", "Biodiversity and Conservation"]),
    ];

    private async Task MastersAsync(CancellationToken ct)
    {
        if (!await db.AcademicYears.IgnoreQueryFilters().AnyAsync(ct)) db.AcademicYears.Add(new() { Code = "2026-27", Name = "2026-27", StartDate = new(2026, 6, 1), EndDate = new(2027, 5, 31), IsCurrent = true });
        if (!await db.Classes.IgnoreQueryFilters().AnyAsync(ct))
            foreach (var std in new[] { 11, 12 })
            {
                var c = new SchoolClass { Code = $"STD{std}-SCI", Name = $"Class {std} Science", Standard = std };
                db.Classes.Add(c);
                foreach (var d in "AB") db.Divisions.Add(new() { Code = $"{std}-{d}", Name = $"{std}-{d}", Class = c });
            }
        if (!await db.Subjects.IgnoreQueryFilters().AnyAsync(ct))
        {
            // Colours checked for colour-blind safety; see frontend/src/lib/chart.ts.
            Subject[] subs = [new() { Code = "PHY", Name = "Physics", NameGu = "ભૌતિક વિજ્ઞાન", NameHi = "भौतिक विज्ञान", Color = "#1769AA", DisplayOrder = 1 }, new() { Code = "CHE", Name = "Chemistry", NameGu = "રસાયણ વિજ્ઞાન", NameHi = "रसायन विज्ञान", Color = "#C84646", DisplayOrder = 2 }, new() { Code = "MAT", Name = "Mathematics", NameGu = "ગણિત", NameHi = "गणित", Color = "#7C5CBF", DisplayOrder = 3 }, new() { Code = "BIO", Name = "Biology", NameGu = "જીવ વિજ્ઞાન", NameHi = "जीव विज्ञान", Color = "#1E8E6A", DisplayOrder = 4 }];
            db.Subjects.AddRange(subs);
            foreach (var (s, std, names) in Chapters)
                for (var i = 0; i < names.Length; i++) db.Chapters.Add(new() { Code = $"{s}{std}-{i + 1:D2}", Name = names[i], Number = i + 1, Standard = std, Subject = subs.First(x => x.Code == s) });
        }
        await db.SaveChangesAsync(ct);
        if (!await db.ExamTypes.IgnoreQueryFilters().AnyAsync(ct))
        {
            var sid = await db.Subjects.ToDictionaryAsync(s => s.Code, s => s.Id, ct);
            ExamType gj = new() { Code = "GUJCET", Name = "GUJCET", Description = "Practice for the Gujarat Common Entrance Test" }, nt = new() { Code = "NEET", Name = "NEET", Description = "Practice for NEET UG" }, wk = new() { Code = "WEEKLY", Name = "Weekly / Custom Test", Description = "School tests with free settings" };
            db.ExamTypes.AddRange(gj, nt, wk);
            ExamPatternSection S(string sub, int n, string paper, string pname, int min, string groups, int count, decimal pos, decimal neg) => new() { SubjectId = sid[sub], SortOrder = n, PaperCode = paper, PaperName = pname, PaperDurationMinutes = min, ApplicableGroups = groups, QuestionCount = count, PositiveMarks = pos, NegativeMarks = neg };
            db.ExamPatternVersions.AddRange(
                new() { ExamType = gj, Year = 2026, Name = "GUJCET 2026", Notes = "School practice template. Check the official notice before each year's use.", Sections = [S("PHY", 1, "PC", "Physics + Chemistry", 120, "A,B,AB", 40, 1, .25m), S("CHE", 2, "PC", "Physics + Chemistry", 120, "A,B,AB", 40, 1, .25m), S("MAT", 3, "M", "Mathematics", 60, "A,AB", 40, 1, .25m), S("BIO", 4, "B", "Biology", 60, "B,AB", 40, 1, .25m)] },
                new() { ExamType = nt, Year = 2026, Name = "NEET UG 2026", Notes = "School practice template. 180 compulsory questions, 720 marks.", Sections = [S("PHY", 1, "NEET", "NEET UG", 180, "B,AB", 45, 4, 1), S("CHE", 2, "NEET", "NEET UG", 180, "B,AB", 45, 4, 1), S("BIO", 3, "NEET", "NEET UG", 180, "B,AB", 90, 4, 1)] });
        }
        if (!await db.OmrTemplates.IgnoreQueryFilters().AnyAsync(ct))
            foreach (var (n, cols, per) in new[] { (20, 2, 120), (40, 4, 120), (50, 5, 120), (80, 4, 120), (100, 4, 120), (120, 4, 120), (180, 5, 90) })
            {
                var t = new OmrTemplate { Code = $"OMR-{n}", Name = $"{n} questions", Description = n > 120 ? "Two pages" : "One page" };
                t.Versions.Add(OmrService.NewVersion(t.Id, 1, new TemplateInput { QuestionCount = n, Columns = cols, QuestionsPerPage = per }));
                db.OmrTemplates.Add(t);
            }
        if (!await db.ScannerDevices.IgnoreQueryFilters().AnyAsync(ct))
            db.ScannerDevices.AddRange(new ScannerDevice { Code = "UPLOAD", Name = "Manual upload", Type = DeviceType.Upload }, new ScannerDevice { Code = "ADF-1", Name = "Office ADF scanner (scan to folder)", Type = DeviceType.AdfScanner, WatchFolder = "adf1" }, new ScannerDevice { Code = "FLAT-1", Name = "Flatbed scanner (scan to folder)", Type = DeviceType.Flatbed, WatchFolder = "flatbed1" });
        await db.SaveChangesAsync(ct);
    }

    private async Task FirstOwnerAsync(bool demo, string? ownerPassword, CancellationToken ct)
    {
        var pw = demo ? DemoPassword : ownerPassword;
        if (string.IsNullOrEmpty(pw)) { pw = "Own3r-" + Convert.ToHexString(RandomNumberGenerator.GetBytes(6)); log.LogWarning("First Owner account created. User name: owner, one-time password: {Password}", pw); }
        db.Users.Add(new() { UserName = "owner", FullName = "School Owner", Email = "owner@example.invalid", PasswordHash = passwords.Hash(pw), MustChangePassword = !demo, RoleId = (await db.Roles.FirstAsync(r => r.Code == RoleCodes.Owner, ct)).Id });
        await db.SaveChangesAsync(ct);
    }

    private async Task DemoAsync(CancellationToken ct)
    {
        var roles = await db.Roles.ToDictionaryAsync(r => r.Code, r => r.Id, ct);
        var subs = await db.Subjects.ToDictionaryAsync(s => s.Code, ct);
        var hash = passwords.Hash(DemoPassword);
        User U(string name, string full, string role) => new() { UserName = name, FullName = full, Email = $"{name}@example.invalid", PasswordHash = hash, RoleId = roles[role] };
        db.Users.AddRange(U("maulik", "Maulik Sir", RoleCodes.Head), U("nitisha", "Nitisha Bhensdadiya", RoleCodes.Helper));
        foreach (var (u, full, code, sub) in new[] { ("phy.teacher", "Demo Physics Teacher", "T-PHY", "PHY"), ("che.teacher", "Demo Chemistry Teacher", "T-CHE", "CHE"), ("mat.teacher", "Demo Mathematics Teacher", "T-MAT", "MAT"), ("bio.teacher", "Demo Biology Teacher", "T-BIO", "BIO") })
        {
            var t = new Teacher { Code = code, Name = full, Designation = "Subject Teacher", Email = $"{u}@example.invalid", Subjects = [new() { SubjectId = subs[sub].Id }] };
            db.Teachers.Add(t);
            var user = U(u, full, RoleCodes.Teacher); user.Teacher = t; db.Users.Add(user);
        }
        // Students: 50 in each class, names mixed from lists, so nobody real is shown.
        string[] first = ["Aarav", "Diya", "Kavya", "Harsh", "Isha", "Jay", "Krisha", "Meet", "Nidhi", "Om", "Pooja", "Rudra", "Sneha", "Tirth", "Urvi", "Vraj", "Yashvi", "Dev", "Esha", "Parth"];
        string[] last = ["Sampleval", "Demoria", "Testani", "Mockwala", "Trialiya"];
        var year = await db.AcademicYears.FirstAsync(y => y.IsCurrent, ct);
        var rng = new SeededRandom(77);
        var classes = await db.Classes.OrderBy(c => c.Standard).ToListAsync(ct);
        var divs = await db.Divisions.ToListAsync(ct);
        foreach (var c in classes)
        {
            var batches = new[] { ("GROUP-A", "Group A batch", (StudentGroup?)StudentGroup.A), ("GROUP-B", "Group B batch", StudentGroup.B), ("GROUP-AB", "Group AB batch", StudentGroup.AB) }.Select(b => new Batch { Code = $"{c.Standard}-{b.Item1}", Name = $"{c.Standard} {b.Item2}", ClassId = c.Id, AcademicYearId = year.Id, Group = b.Item3 }).ToList();
            db.Batches.AddRange(batches);
            for (var i = 0; i < 50; i++)
            {
                var g = i % 5 < 2 ? StudentGroup.A : i % 5 < 4 ? StudentGroup.B : StudentGroup.AB;
                var n = (c.Standard - 11) * 50 + i;
                db.Students.Add(new()
                {
                    RollNumber = $"{c.Standard}{i + 1:D4}", AdmissionNumber = $"DEMO-{n + 1:D4}", FullName = $"{first[n % 20]} {last[n / 20 % 5]}", Gender = n % 2 == 0 ? "Male" : "Female", DateOfBirth = new DateOnly(2026 - c.Standard - 5, 1 + rng.Next(12), 1 + rng.Next(28)), AcademicYearId = year.Id, ClassId = c.Id,
                    Division = divs.Where(d => d.ClassId == c.Id).OrderBy(d => d.Code).ElementAt(i < 25 ? 0 : 1), Batch = batches.First(b => b.Group == g), Group = g, GuardianName = $"Guardian of {first[n % 20]}", GuardianPhone = $"90000{n:D5}",
                });
            }
        }
        await db.SaveChangesAsync(ct);
        foreach (var s in await db.Students.Where(s => s.RollNumber == "120001" || s.RollNumber == "120003" || s.RollNumber == "120005").ToListAsync(ct)) { var u = U("student" + s.RollNumber, s.FullName, RoleCodes.Student); u.StudentId = s.Id; db.Users.Add(u); }
        // Question bank
        var ch = await db.Chapters.ToDictionaryAsync(c => c.Code, ct);
        var owner = await db.Users.FirstAsync(u => u.UserName == "maulik", ct);
        var teachers = (await db.Users.Where(u => u.TeacherId != null).ToListAsync(ct)).ToDictionary(u => u.UserName[..3].ToUpperInvariant(), u => u.Id);
        var counter = new Dictionary<string, int>();
        var at = DateTime.UtcNow.AddDays(-20);
        foreach (var d in DemoQuestions.Build())
        {
            var no = counter[d.Subject] = counter.GetValueOrDefault(d.Subject) + 1;
            // Most questions are ready to use; a few wait at earlier steps so that the review screens have something to show.
            var status = no % 47 == 0 ? QuestionStatus.Draft : no % 43 == 0 ? QuestionStatus.Submitted : no % 41 == 0 ? QuestionStatus.Reviewed : QuestionStatus.Available;
            var q = new Question { QuestionNo = $"{d.Subject}-{no:D6}", SubjectId = subs[d.Subject].Id, ChapterId = ch[d.Chapter].Id, Difficulty = d.Difficulty, Language = d.Language, Text = d.Text, CorrectOption = d.Correct, Explanation = d.Explanation, Marks = 1, Status = status, Source = "Demo: calculated", CreatedBy = teachers[d.Subject], CreatedAt = at.AddMinutes(no), Options = d.Options.Select((o, i) => new QuestionOption { Label = "ABCD"[i].ToString(), Text = o }).ToList() };
            if (status == QuestionStatus.Available)
                foreach (var (f, t) in new[] { (QuestionStatus.Draft, QuestionStatus.Submitted), (QuestionStatus.Submitted, QuestionStatus.Reviewed), (QuestionStatus.Reviewed, QuestionStatus.Approved), (QuestionStatus.Approved, QuestionStatus.Available) })
                    q.Approvals.Add(new() { FromStatus = f, ToStatus = t, UserId = owner.Id, UserName = owner.FullName, At = at.AddHours(1), Remarks = "Demo data" });
            db.QuestionBank.Add(q);
        }
        await db.SaveChangesAsync(ct);
        log.LogInformation("Demo data added. All demo accounts use the password {Password}", DemoPassword);
    }
}
