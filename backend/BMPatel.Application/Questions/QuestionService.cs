using System.Globalization;
using BMPatel.Application.Common;
using BMPatel.Domain.Entities;
using BMPatel.Domain.Security;
using FluentValidation;
using Microsoft.EntityFrameworkCore;

namespace BMPatel.Application.Questions;

public class QuestionRow : IRow
{
    public Guid Id { get; init; }
    public uint Version { get; init; }
    [Col("Question ID")] public string QuestionNo { get; init; } = "";
    public Guid SubjectId { get; init; }
    [Col("Subject")] public string SubjectName { get; init; } = "";
    public Guid ChapterId { get; init; }
    [Col("Chapter")] public string ChapterName { get; init; } = "";
    public int Standard { get; init; }
    public Guid? TopicId { get; init; }
    [Col("Topic")] public string? TopicName { get; init; }
    [Col("Difficulty")] public Difficulty Difficulty { get; init; }
    [Col("Language")] public Language Language { get; init; }
    [Col("Question")] public string Text { get; init; } = "";
    public string? Formula { get; init; }
    [Col("Marks")] public decimal Marks { get; init; }
    [Col("Status")] public QuestionStatus Status { get; init; }
    [Col("Source")] public string? Source { get; init; }
    public bool HasImage { get; init; }
    public Guid? CreatedById { get; init; }
    [Col("Created by")] public string? CreatedByName { get; init; }
    [Col("Created at")] public DateTime CreatedAt { get; init; }
}
public record OptionDto(string Label, string Text, bool HasImage);
public record ApprovalDto(QuestionStatus From, QuestionStatus To, string? Remarks, string UserName, DateTime At);
public class QuestionDetail
{
    public QuestionRow Question { get; init; } = null!;
    public List<OptionDto> Options { get; init; } = [];
    /// <summary>Null when the user may not see answers.</summary>
    public string? CorrectOption { get; init; }
    public string? Explanation { get; init; }
    public List<ApprovalDto> History { get; init; } = [];
    public int UsedInExams { get; init; }
    public bool CanEdit { get; init; }
}
public class QuestionInput : InputBase
{
    public Guid SubjectId { get; set; }
    public Guid ChapterId { get; set; }
    public Guid? TopicId { get; set; }
    public Difficulty Difficulty { get; set; } = Difficulty.Medium;
    public Language Language { get; set; }
    public string Text { get; set; } = "";
    public string? Formula { get; set; }
    public string OptionA { get; set; } = "";
    public string OptionB { get; set; } = "";
    public string OptionC { get; set; } = "";
    public string OptionD { get; set; } = "";
    public string CorrectOption { get; set; } = "";
    public string? Explanation { get; set; }
    public decimal Marks { get; set; } = 1;
    public string? Source { get; set; }
}
public class QuestionValidator : AbstractValidator<QuestionInput>
{
    public QuestionValidator()
    {
        RuleFor(x => x.SubjectId).NotEmpty().WithMessage("Select a subject.");
        RuleFor(x => x.ChapterId).NotEmpty().WithMessage("Select a chapter.");
        RuleFor(x => x.Text).NotEmpty().MaximumLength(4000);
        RuleFor(x => x.OptionA).NotEmpty().MaximumLength(1000); RuleFor(x => x.OptionB).NotEmpty().MaximumLength(1000);
        RuleFor(x => x.OptionC).NotEmpty().MaximumLength(1000); RuleFor(x => x.OptionD).NotEmpty().MaximumLength(1000);
        RuleFor(x => x.CorrectOption).Must(c => c is "A" or "B" or "C" or "D").WithMessage("Choose the correct option.");
        RuleFor(x => x).Must(x => new[] { x.OptionA, x.OptionB, x.OptionC, x.OptionD }.Select(o => o.Trim()).Distinct().Count() == 4).WithName("optionD").WithMessage("The four options must all be different.");
        RuleFor(x => x.Marks).GreaterThan(0).LessThanOrEqualTo(100);
        RuleFor(x => x.Text).Must(t => (t ?? "").Count(c => c == '$') % 2 == 0).WithMessage("A $ sign that marks a formula is not closed.");
    }
}
public class StatusInput { public List<Guid> Ids { get; set; } = []; public QuestionStatus To { get; set; } public string? Remarks { get; set; } }

public class QuestionService(IAppDbContext db, ICurrentUser me, IExcelService excel, IFileStorage files, IAuditService audit, INotifier notifier)
{
    private static readonly string[] Search = ["QuestionNo", "Text", "ChapterName", "TopicName"];
    private bool SeesAll => me.Has(Perms.QuestionsAllSubjects);

    /// <summary>Teachers only work with the subjects assigned to them.</summary>
    private IQueryable<Question> Scope()
    {
        var q = db.Set<Question>().AsNoTracking();
        if (SeesAll) return q;
        var tid = me.TeacherId ?? Guid.Empty;
        return q.Where(x => db.Set<TeacherSubject>().Any(t => t.TeacherId == tid && t.SubjectId == x.SubjectId));
    }
    private async Task RequireSubjectAsync(Guid subjectId, CancellationToken ct)
    {
        if (SeesAll) return;
        if (!await db.Set<TeacherSubject>().AnyAsync(t => t.TeacherId == me.TeacherId && t.SubjectId == subjectId, ct)) throw new ForbiddenException("This subject is not assigned to you.");
    }
    private IQueryable<QuestionRow> Rows(IQueryable<Question> q) => q.Select(e => new QuestionRow
    {
        Id = e.Id, Version = e.RowVersion, QuestionNo = e.QuestionNo, SubjectId = e.SubjectId, SubjectName = e.Subject.Name, ChapterId = e.ChapterId, ChapterName = e.Chapter.Name, Standard = e.Chapter.Standard, TopicId = e.TopicId, TopicName = e.Topic == null ? null : e.Topic.Name,
        Difficulty = e.Difficulty, Language = e.Language, Text = e.Text, Formula = e.Formula, Marks = e.Marks, Status = e.Status, Source = e.Source, HasImage = e.ImagePath != null, CreatedById = e.CreatedBy, CreatedAt = e.CreatedAt,
        CreatedByName = db.Set<User>().Where(u => u.Id == e.CreatedBy).Select(u => u.FullName).FirstOrDefault(),
    });

    public Task<PagedResult<QuestionRow>> ListAsync(PageRequest r, CancellationToken ct) => Rows(Scope()).PageAsync(r, Search, "-createdAt,questionNo", ct);
    public async Task<byte[]> ExportAsync(PageRequest r, CancellationToken ct) => ExcelRows.Export(excel, "Question bank", await Rows(Scope()).AllAsync(r, Search, "questionNo", ct));

    public async Task<QuestionDetail> GetAsync(Guid id, CancellationToken ct)
    {
        var row = await Rows(Scope().Where(q => q.Id == id)).FirstOrDefaultAsync(ct) ?? throw new NotFoundException("Question");
        var q = await db.Set<Question>().AsNoTracking().Include(x => x.Options).Include(x => x.Approvals).FirstAsync(x => x.Id == id, ct);
        var answers = me.Has(Perms.QuestionsAnswers);
        return new()
        {
            Question = row, Options = q.Options.OrderBy(o => o.Label).Select(o => new OptionDto(o.Label, o.Text, o.ImagePath != null)).ToList(),
            CorrectOption = answers ? q.CorrectOption : null, Explanation = answers ? q.Explanation : null,
            History = q.Approvals.OrderByDescending(a => a.At).Select(a => new ApprovalDto(a.FromStatus, a.ToStatus, a.Remarks, a.UserName, a.At)).ToList(),
            UsedInExams = await db.Set<ExaminationQuestion>().Where(e => e.QuestionId == id).Select(e => e.ExaminationId).Distinct().CountAsync(ct),
            CanEdit = CanEdit(q),
        };
    }
    private bool CanEdit(Question q) => me.Has(Perms.QuestionsCreate) && (q.Status is QuestionStatus.Draft or QuestionStatus.Rejected) && (SeesAll || q.CreatedBy == me.UserId);

    public async Task<QuestionDetail> CreateAsync(QuestionInput i, CancellationToken ct)
    {
        await RequireSubjectAsync(i.SubjectId, ct);
        var q = new Question { Status = QuestionStatus.Draft, QuestionNo = await NextNoAsync(i.SubjectId, ct) };
        await FillAsync(q, i, ct);
        db.Set<Question>().Add(q);
        await db.SaveChangesAsync(ct);
        return await GetAsync(q.Id, ct);
    }
    public async Task<QuestionDetail> UpdateAsync(Guid id, QuestionInput i, CancellationToken ct)
    {
        var q = await db.Set<Question>().Include(x => x.Options).GetAsync(id, ct);
        await RequireSubjectAsync(q.SubjectId, ct); await RequireSubjectAsync(i.SubjectId, ct);
        if (!CanEdit(q)) throw new BusinessException("Only draft or rejected questions can be edited. Send the question back to draft first.");
        db.CheckVersion(q, i.Version);
        await FillAsync(q, i, ct);
        await db.SaveChangesAsync(ct);
        return await GetAsync(id, ct);
    }
    private async Task FillAsync(Question q, QuestionInput i, CancellationToken ct)
    {
        if (!await db.Set<Chapter>().AnyAsync(c => c.Id == i.ChapterId && c.SubjectId == i.SubjectId, ct)) throw new FieldErrorException("chapterId", "Select a chapter of the chosen subject.");
        if (i.TopicId is { } t && !await db.Set<Topic>().AnyAsync(x => x.Id == t && x.ChapterId == i.ChapterId, ct)) throw new FieldErrorException("topicId", "Select a topic of the chosen chapter.");
        q.SubjectId = i.SubjectId; q.ChapterId = i.ChapterId; q.TopicId = i.TopicId; q.Difficulty = i.Difficulty; q.Language = i.Language; q.Text = i.Text.Trim(); q.Formula = string.IsNullOrWhiteSpace(i.Formula) ? null : i.Formula.Trim(); q.CorrectOption = i.CorrectOption; q.Explanation = i.Explanation; q.Marks = i.Marks; q.Source = i.Source;
        foreach (var (l, text) in new[] { ("A", i.OptionA), ("B", i.OptionB), ("C", i.OptionC), ("D", i.OptionD) })
        {
            var o = q.Options.FirstOrDefault(x => x.Label == l);
            if (o is null) { o = new QuestionOption { QuestionId = q.Id, Label = l }; q.Options.Add(o); if (db.Entry(q).State != EntityState.Detached) db.Set<QuestionOption>().Add(o); }
            o.Text = text.Trim();
        }
    }
    private async Task<string> NextNoAsync(Guid subjectId, CancellationToken ct, int offset = 0)
    {
        var code = await db.Set<Subject>().Where(s => s.Id == subjectId).Select(s => s.Code).FirstOrDefaultAsync(ct) ?? throw new FieldErrorException("subjectId", "Select a valid subject.");
        var prefix = code + "-";
        var last = await db.Set<Question>().IgnoreQueryFilters().Where(q => q.QuestionNo.StartsWith(prefix)).OrderByDescending(q => q.QuestionNo).Select(q => q.QuestionNo).FirstOrDefaultAsync(ct);
        var n = last is null ? 0 : int.Parse(last[prefix.Length..]);
        return $"{prefix}{n + 1 + offset:D6}";
    }

    public async Task DeleteAsync(Guid id, CancellationToken ct)
    {
        var q = await db.Set<Question>().GetAsync(id, ct);
        await RequireSubjectAsync(q.SubjectId, ct);
        if (!SeesAll && q.CreatedBy != me.UserId) throw new ForbiddenException();
        if (await db.Set<ExaminationQuestion>().AnyAsync(e => e.QuestionId == id, ct)) throw new BusinessException("This question is used in an examination, so it cannot be deleted. Retire it instead.");
        if (!SeesAll && q.Status is not (QuestionStatus.Draft or QuestionStatus.Rejected)) throw new BusinessException("Only draft or rejected questions can be deleted.");
        q.IsDeleted = true;
        await db.SaveChangesAsync(ct);
    }

    private static readonly Dictionary<(QuestionStatus From, QuestionStatus To), string> Moves = new()
    {
        [(QuestionStatus.Draft, QuestionStatus.Submitted)] = Perms.QuestionsCreate,
        [(QuestionStatus.Rejected, QuestionStatus.Submitted)] = Perms.QuestionsCreate,
        [(QuestionStatus.Submitted, QuestionStatus.Reviewed)] = Perms.QuestionsReview,
        [(QuestionStatus.Submitted, QuestionStatus.Rejected)] = Perms.QuestionsReview,
        [(QuestionStatus.Reviewed, QuestionStatus.Approved)] = Perms.QuestionsApprove,
        [(QuestionStatus.Reviewed, QuestionStatus.Rejected)] = Perms.QuestionsApprove,
        [(QuestionStatus.Approved, QuestionStatus.Available)] = Perms.QuestionsApprove,
        [(QuestionStatus.Approved, QuestionStatus.Rejected)] = Perms.QuestionsApprove,
        [(QuestionStatus.Available, QuestionStatus.Retired)] = Perms.QuestionsApprove,
        [(QuestionStatus.Available, QuestionStatus.Draft)] = Perms.QuestionsApprove,
        [(QuestionStatus.Retired, QuestionStatus.Available)] = Perms.QuestionsApprove,
        [(QuestionStatus.Submitted, QuestionStatus.Draft)] = Perms.QuestionsCreate,
    };

    /// <summary>Draft → Submitted → Reviewed → Approved → Available. Every step is recorded.</summary>
    public async Task<int> MoveAsync(StatusInput i, CancellationToken ct)
    {
        if (i.Ids.Count is 0 or > 500) throw new BusinessException("Select between 1 and 500 questions.");
        if (i.To == QuestionStatus.Rejected && string.IsNullOrWhiteSpace(i.Remarks)) throw new FieldErrorException("remarks", "Give a reason for rejecting.");
        var list = await db.Set<Question>().Where(q => i.Ids.Contains(q.Id)).ToListAsync(ct);
        if (list.Count != i.Ids.Distinct().Count()) throw new NotFoundException("One of the questions");
        foreach (var q in list)
        {
            await RequireSubjectAsync(q.SubjectId, ct);
            if (!Moves.TryGetValue((q.Status, i.To), out var need)) throw new BusinessException($"{q.QuestionNo} is {q.Status}, so it cannot move to {i.To}.");
            if (!me.Has(need)) throw new ForbiddenException();
            db.Set<QuestionApproval>().Add(new() { QuestionId = q.Id, FromStatus = q.Status, ToStatus = i.To, Remarks = i.Remarks, UserId = me.UserId!.Value, UserName = me.FullName, At = DateTime.UtcNow });
            q.Status = i.To;
        }
        if (i.To == QuestionStatus.Submitted) await notifier.NotifyPermissionAsync(Perms.QuestionsReview, "Questions to review", $"{me.FullName} submitted {list.Count} question(s).", "/questions?status=Submitted", ct);
        if (i.To == QuestionStatus.Rejected) foreach (var by in list.Where(q => q.CreatedBy != null).Select(q => q.CreatedBy!.Value).Distinct()) await notifier.NotifyUserAsync(by, "Question rejected", i.Remarks!, "/questions?status=Rejected", ct);
        await db.SaveChangesAsync(ct);
        return list.Count;
    }

    public async Task SetImageAsync(Guid id, string? option, string fileName, Stream s, CancellationToken ct)
    {
        var q = await db.Set<Question>().Include(x => x.Options).GetAsync(id, ct);
        await RequireSubjectAsync(q.SubjectId, ct);
        if (!CanEdit(q)) throw new BusinessException("Only draft or rejected questions can be edited.");
        var path = await files.SaveAsync("questions", fileName, s, ct);
        if (string.IsNullOrEmpty(option)) q.ImagePath = path; else (q.Options.FirstOrDefault(o => o.Label == option) ?? throw new NotFoundException("Option")).ImagePath = path;
        await db.SaveChangesAsync(ct);
    }
    public async Task RemoveImageAsync(Guid id, string? option, CancellationToken ct)
    {
        var q = await db.Set<Question>().Include(x => x.Options).GetAsync(id, ct);
        await RequireSubjectAsync(q.SubjectId, ct);
        if (!CanEdit(q)) throw new BusinessException("Only draft or rejected questions can be edited.");
        if (string.IsNullOrEmpty(option)) q.ImagePath = null; else (q.Options.FirstOrDefault(o => o.Label == option) ?? throw new NotFoundException("Option")).ImagePath = null;
        await db.SaveChangesAsync(ct);
    }
    public async Task<string?> ImagePathAsync(Guid id, string? option, CancellationToken ct)
    {
        var q = await Scope().Include(x => x.Options).GetAsync(id, ct);
        return string.IsNullOrEmpty(option) ? q.ImagePath : q.Options.FirstOrDefault(o => o.Label == option)?.ImagePath;
    }

    public static readonly string[] ImportHeaders = ["Subject", "Standard", "Chapter", "Topic", "Difficulty", "Language", "Question Text", "Formula", "Option A", "Option B", "Option C", "Option D", "Correct Answer", "Explanation", "Marks", "Source"];
    public byte[] ImportTemplate() => excel.Template("Questions", ImportHeaders,
        [["Physics", "11", "Motion in a Straight Line", "", "Easy", "English", "A body starts from rest with acceleration $2\\,m/s^2$. What is its speed after $5\\,s$?", "", "$5\\,m/s$", "$10\\,m/s$", "$15\\,m/s$", "$20\\,m/s$", "B", "$v=u+at=0+2\\times5=10\\,m/s$", "1", "Sample row"]],
        "Delete the sample row before importing. Write formulas between $ signs, and chemistry as $\\ce{H2SO4}$. Every imported question starts as a Draft and must still be reviewed and approved.");

    /// <summary>All rows are checked first. If any row is wrong, nothing is imported.</summary>
    public async Task<ImportResult> ImportAsync(Stream s, CancellationToken ct)
    {
        var rows = excel.Read(s);
        var errors = new List<ImportError>();
        var subjects = await db.Set<Subject>().ToListAsync(ct); var chapters = await db.Set<Chapter>().ToListAsync(ct); var topics = await db.Set<Topic>().ToListAsync(ct);
        var mine = SeesAll ? null : (await db.Set<TeacherSubject>().Where(t => t.TeacherId == me.TeacherId).Select(t => t.SubjectId).ToListAsync(ct)).ToHashSet();
        var v = new QuestionValidator();
        var counters = new Dictionary<Guid, int>();
        var list = new List<Question>();
        bool Eq(string a, string b) => a.Equals(b, StringComparison.OrdinalIgnoreCase);
        foreach (var (no, c) in rows)
        {
            string V(string k) => c.GetValueOrDefault(k, "").Trim();
            void Err(string f, string m) => errors.Add(new(no, f, m));
            var before = errors.Count;
            var sub = subjects.FirstOrDefault(x => Eq(x.Name, V("subject")) || Eq(x.Code, V("subject")));
            if (sub is null) Err("Subject", $"'{V("subject")}' does not exist."); else if (mine is not null && !mine.Contains(sub.Id)) Err("Subject", "This subject is not assigned to you.");
            int.TryParse(V("standard"), out var std);
            var ch = chapters.FirstOrDefault(x => x.SubjectId == sub?.Id && (Eq(x.Name, V("chapter")) || Eq(x.Code, V("chapter"))) && (std == 0 || x.Standard == std));
            if (ch is null) Err("Chapter", $"'{V("chapter")}' does not exist for this subject and standard.");
            Topic? topic = null;
            if (V("topic") != "") { topic = topics.FirstOrDefault(x => x.ChapterId == ch?.Id && Eq(x.Name, V("topic"))); if (topic is null) Err("Topic", $"'{V("topic")}' does not exist in this chapter."); }
            if (!Enum.TryParse<Difficulty>(V("difficulty"), true, out var diff) || !Enum.IsDefined(diff)) Err("Difficulty", "Use Easy, Medium or Hard.");
            if (!Enum.TryParse<Language>(V("language"), true, out var lang) || !Enum.IsDefined(lang)) Err("Language", "Use English, Gujarati or Hindi.");
            if (!decimal.TryParse(V("marks") is "" ? "1" : V("marks"), NumberStyles.Number, CultureInfo.InvariantCulture, out var marks)) Err("Marks", "Enter a number.");
            var i = new QuestionInput { SubjectId = sub?.Id ?? Guid.NewGuid(), ChapterId = ch?.Id ?? Guid.NewGuid(), TopicId = topic?.Id, Difficulty = diff, Language = lang, Text = V("questiontext"), Formula = V("formula"), OptionA = V("optiona"), OptionB = V("optionb"), OptionC = V("optionc"), OptionD = V("optiond"), CorrectOption = V("correctanswer").ToUpperInvariant(), Explanation = V("explanation"), Marks = marks, Source = V("source") };
            foreach (var f in v.Validate(i).Errors) Err(f.PropertyName, f.ErrorMessage);
            if (errors.Count > before) continue;
            var n = counters.GetValueOrDefault(sub!.Id); counters[sub.Id] = n + 1;
            var q = new Question { Status = QuestionStatus.Draft, QuestionNo = await NextNoAsync(sub.Id, ct, n) };
            await FillAsync(q, i, ct);
            list.Add(q);
        }
        if (rows.Count == 0) errors.Add(new(1, "File", "The file has no data rows."));
        if (errors.Count > 0) return new(rows.Count, 0, errors.Select(e => e.Row).Distinct().Count(), errors);
        db.Set<Question>().AddRange(list);
        audit.Log("Import", "Question", null, $"Imported {list.Count} questions as drafts");
        await db.SaveChangesAsync(ct);
        return new(rows.Count, list.Count, 0, errors);
    }
}
