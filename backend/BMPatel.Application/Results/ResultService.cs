using BMPatel.Application.Common;
using BMPatel.Application.Documents;
using BMPatel.Application.Exams;
using BMPatel.Domain.Entities;
using BMPatel.Domain.Security;
using BMPatel.Domain.Services;
using Microsoft.EntityFrameworkCore;

namespace BMPatel.Application.Results;

public class ResultListRow : IRow
{
    public Guid Id { get; init; }
    public uint Version { get; init; }
    public Guid ExaminationId { get; init; }
    public Guid EvaluationRunId { get; init; }
    [Col("Exam code")] public string ExamCode { get; init; } = "";
    [Col("Examination")] public string ExamName { get; init; } = "";
    public DateOnly ExamDate { get; init; }
    public Guid StudentId { get; init; }
    [Col("Rank")] public int Rank { get; init; }
    [Col("Roll number")] public string RollNumber { get; init; } = "";
    [Col("Student")] public string StudentName { get; init; } = "";
    [Col("Class")] public string ClassName { get; init; } = "";
    public Guid DivisionId { get; init; }
    [Col("Division")] public string DivisionName { get; init; } = "";
    public Guid? BatchId { get; init; }
    [Col("Batch")] public string? BatchName { get; init; }
    [Col("Group")] public StudentGroup Group { get; init; }
    [Col("Set")] public string SetCode { get; init; } = "";
    [Col("Correct")] public int Correct { get; init; }
    [Col("Incorrect")] public int Incorrect { get; init; }
    [Col("Unanswered")] public int Unanswered { get; init; }
    [Col("Multiple")] public int MultipleMarked { get; init; }
    [Col("Marks")] public decimal TotalMarks { get; init; }
    [Col("Out of")] public decimal MaxMarks { get; init; }
    [Col("Percent")] public decimal Percentage { get; init; }
    [Col("Batch rank")] public int? BatchRank { get; init; }
    [Col("Division rank")] public int ClassRank { get; init; }
    public RunStatus RunStatus { get; init; }
    public int RunNo { get; init; }
}
public record RunDto(Guid Id, int RunNo, RunStatus Status, int AnswerKeyVersion, string? Reason, int StudentsEvaluated, int SheetsExcluded, bool IsCurrent, DateTime CreatedAt, DateTime? VerifiedAt, DateTime? PublishedAt, List<ResultActionDto> Actions);
public record ResultActionDto(string Action, string? Remarks, string UserName, DateTime At);
public record Readiness(int Eligible, int SheetsScanned, int Ready, int NeedsReview, int MissingPages, int NotScanned, bool KeysApproved, int? KeyVersion, bool NewerKeyThanRun, List<string> Problems);
public record AnswerLine(int Position, string QuestionNo, string SubjectName, string ChapterName, string Marked, string CorrectOptions, AnswerOutcome Outcome, decimal Marks);
public class ResultView
{
    public ResultListRow Result { get; init; } = null!;
    public List<ScoreSubject> Subjects { get; init; } = [];
    public List<ScoreChapter> Chapters { get; init; } = [];
    public List<AnswerLine>? Answers { get; init; }
    public int OutOf { get; init; }
    public DateTime? PublishedAt { get; init; }
}
public class EvaluateInput { public string? Reason { get; set; } public bool ExcludeUnresolved { get; set; } }

public class ResultService(IAppDbContext db, ICurrentUser me, IExcelService excel, IPdfService pdf, ISettings settings, IAuditService audit, INotifier notifier, ExamService exams)
{
    private static readonly string[] Search = ["RollNumber", "StudentName", "ExamName", "ExamCode"];

    // ---------- evaluation ----------
    private sealed record Ready(Guid StudentId, Guid PaperSetId, Guid SheetId, Dictionary<int, (ResponseClass, string)> Responses);

    private async Task<(List<Ready> Ready, int NeedsReview, int MissingPages, int Scanned)> CollectAsync(Examination e, CancellationToken ct)
    {
        var rows = await db.Set<ScanResult>().AsNoTracking().AsSplitQuery().Include(r => r.Responses).Where(r => r.ExaminationId == e.Id && (r.IsActive || r.Status == ScanStatus.NeedsReview)).ToListAsync(ct);
        var ready = new List<Ready>(); int review = 0, missing = 0;
        review += rows.Count(r => !r.IsActive);
        foreach (var g in rows.Where(r => r.IsActive).GroupBy(r => r.OmrSheetId!.Value))
        {
            if (g.Any(r => r.Status != ScanStatus.Processed || r.StudentId is null || r.PaperSetId is null)) { review++; continue; }
            var resp = g.SelectMany(r => r.Responses).GroupBy(x => x.QuestionNo).ToDictionary(x => x.Key, x => (x.First().FinalClass, x.First().FinalOptions));
            if (Enumerable.Range(1, e.TotalQuestions).Any(n => !resp.ContainsKey(n))) { missing++; continue; }
            ready.Add(new(g.First().StudentId!.Value, g.First().PaperSetId!.Value, g.Key, resp));
        }
        return (ready, review, missing, rows.Where(r => r.IsActive).Select(r => r.OmrSheetId).Distinct().Count());
    }

    /// <summary>The newest key version, but only if every active set has it approved.</summary>
    private async Task<(int? Version, List<AnswerKey> Keys)> ApprovedKeysAsync(Guid examId, CancellationToken ct)
    {
        var sets = await db.Set<PaperSet>().Where(p => p.ExaminationId == examId && p.IsActive).Select(p => p.Id).ToListAsync(ct);
        var keys = await db.Set<AnswerKey>().AsNoTracking().Include(k => k.Entries).Where(k => k.ExaminationId == examId && k.PaperSet.IsActive && k.Status == AnswerKeyStatus.Approved).ToListAsync(ct);
        if (keys.Count == 0) return (null, []);
        var v = keys.Max(k => k.Version);
        var mine = keys.Where(k => k.Version == v).ToList();
        return mine.Count == sets.Count ? (v, mine) : (null, []);
    }

    public async Task<Readiness> ReadinessAsync(Guid examId, CancellationToken ct)
    {
        await exams.RequireAccessAsync(examId, ct);
        var e = await db.Set<Examination>().AsNoTracking().GetAsync(examId, ct);
        var (ready, review, missing, scanned) = await CollectAsync(e, ct);
        var (v, _) = await ApprovedKeysAsync(examId, ct);
        var eligible = await exams.Eligible(e).CountAsync(ct);
        var run = await db.Set<EvaluationRun>().Where(r => r.ExaminationId == examId && r.IsCurrent).FirstOrDefaultAsync(ct);
        var problems = new List<string>();
        if (v is null) problems.Add("The answer key is not approved yet.");
        if (review > 0) problems.Add($"{review} sheet(s) still need review.");
        if (missing > 0) problems.Add($"{missing} sheet(s) are missing a page.");
        if (ready.Count == 0) problems.Add("No sheet is ready to be marked.");
        return new(eligible, scanned, ready.Count, review, missing, Math.Max(0, eligible - scanned), v is not null, v, run is not null && v > run.AnswerKeyVersion, problems);
    }

    /// <summary>Marks every ready sheet with the key of its own paper set. Earlier runs are kept.</summary>
    public async Task<Guid> EvaluateAsync(Guid examId, EvaluateInput i, CancellationToken ct)
    {
        await exams.RequireAccessAsync(examId, ct);
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        var e = await db.Set<Examination>().Include(x => x.Subjects).GetAsync(examId, ct);
        if (e.LockedAt is null || e.Status == ExamStatus.Cancelled) throw new BusinessException("This examination cannot be evaluated.");
        // Two people pressing the button together must not make two runs.
        await db.Database.ExecuteSqlAsync($"select pg_advisory_xact_lock(hashtext({examId.ToString()}))", ct);
        var prior = await db.Set<EvaluationRun>().Where(r => r.ExaminationId == examId).ToListAsync(ct);
        if (prior.Count > 0 && string.IsNullOrWhiteSpace(i.Reason)) throw new FieldErrorException("reason", "Give a reason for evaluating again.");
        var (version, keys) = await ApprovedKeysAsync(examId, ct);
        if (version is null) throw new BusinessException("The answer key is not approved yet.");
        var (ready, review, missing, _) = await CollectAsync(e, ct);
        if (ready.Count == 0) throw new BusinessException("No sheet is ready to be marked.");
        if (review + missing > 0 && !i.ExcludeUnresolved) throw new BusinessException($"{review} sheet(s) need review and {missing} are missing a page. Settle them first, or choose to leave them out.");
        var twice = ready.GroupBy(r => r.StudentId).FirstOrDefault(g => g.Count() > 1);
        if (twice is not null) throw new BusinessException("A student has two sheets. Settle the duplicate first.");

        foreach (var r in prior.Where(r => r.IsCurrent)) { r.IsCurrent = false; if (r.Status is RunStatus.Draft or RunStatus.Verified) r.Status = RunStatus.Superseded; }
        await db.Set<StudentResult>().Where(r => r.ExaminationId == examId && r.IsActive).ExecuteUpdateAsync(s => s.SetProperty(r => r.IsActive, false), ct);
        var run = new EvaluationRun { ExaminationId = examId, RunNo = prior.Count == 0 ? 1 : prior.Max(r => r.RunNo) + 1, AnswerKeyVersion = version.Value, Reason = i.Reason, StudentsEvaluated = ready.Count, SheetsExcluded = review + missing };
        db.Set<EvaluationRun>().Add(run);
        var rules = e.Subjects.ToDictionary(s => s.SubjectId, s => new SectionRule(s.SubjectId, s.PositiveMarks, s.NegativeMarks, s.UnansweredMarks));
        var secToSub = e.Subjects.ToDictionary(s => s.Id, s => s.SubjectId);
        var psq = await db.Set<PaperSetQuestion>().AsNoTracking().Include(q => q.Options).Where(q => q.ExaminationQuestion.ExaminationId == examId && db.Set<PaperSet>().Any(p => p.Id == q.PaperSetId && p.IsActive)).ToDictionaryAsync(q => q.Id, ct);
        var lines = keys.ToDictionary(k => k.PaperSetId, k => (Key: k, Lines: k.Entries.Select(x => new KeyLine(x.Position, x.OriginalQuestionId, secToSub[psq[x.PaperSetQuestionId].ExaminationSubjectId], x.CorrectOptions, x.Disposition)).ToList(), Map: k.Entries.ToDictionary(x => x.Position, x => psq[x.PaperSetQuestionId].Options.ToDictionary(o => o.DisplayLabel[0], o => o.OriginalLabel[0]))));
        var results = new List<StudentResult>();
        foreach (var r in ready)
        {
            var (key, kl, map) = lines[r.PaperSetId];
            var s = Evaluator.Score(kl, r.Responses.ToDictionary(x => x.Key, x => (x.Value.Item1, x.Value.Item2)), rules, e.MultipleMarkPolicy);
            results.Add(new()
            {
                EvaluationRunId = run.Id, ExaminationId = examId, StudentId = r.StudentId, PaperSetId = r.PaperSetId, AnswerKeyId = key.Id, Correct = s.Correct, Incorrect = s.Incorrect, Unanswered = s.Unanswered, MultipleMarked = s.Multiple, BonusCount = s.Bonus, TotalMarks = s.Total, MaxMarks = s.Max, Percentage = s.Percentage,
                SubjectResults = s.Subjects.Select(x => new SubjectResult { SubjectId = x.SubjectId, Correct = x.Correct, Incorrect = x.Incorrect, Unanswered = x.Unanswered, MultipleMarked = x.Multiple, Marks = x.Marks, MaxMarks = x.MaxMarks }).ToList(),
                Answers = s.Answers.Select(x => new StudentAnswer { Position = x.Position, QuestionId = x.QuestionId, SubjectId = x.SubjectId, Marked = x.Marked, MarkedOriginal = new string(x.Marked.Select(c => map[x.Position][c]).Order().ToArray()), CorrectOptions = x.CorrectOptions, Outcome = x.Outcome, Marks = x.Marks }).ToList(),
            });
        }
        var people = await db.Set<Student>().AsNoTracking().Where(s => results.Select(r => r.StudentId).Contains(s.Id)).ToDictionaryAsync(s => s.Id, ct);
        var overall = Evaluator.Rank(results.Select(r => (r.StudentId, r.TotalMarks)));
        var byDiv = results.GroupBy(r => people[r.StudentId].DivisionId).SelectMany(g => Evaluator.Rank(g.Select(r => (r.StudentId, r.TotalMarks)))).ToDictionary(x => x.Key, x => x.Value);
        var byBatch = results.Where(r => people[r.StudentId].BatchId != null).GroupBy(r => people[r.StudentId].BatchId).SelectMany(g => Evaluator.Rank(g.Select(r => (r.StudentId, r.TotalMarks)))).ToDictionary(x => x.Key, x => x.Value);
        foreach (var r in results) { r.Rank = overall[r.StudentId]; r.ClassRank = byDiv[r.StudentId]; r.BatchRank = byBatch.TryGetValue(r.StudentId, out var b) ? b : null; }
        db.Set<StudentResult>().AddRange(results);
        e.Status = ExamStatus.Evaluated;
        Act(run, "Evaluated", i.Reason);
        audit.Log("Evaluate", "Examination", examId, $"{e.Code}: run {run.RunNo}, {ready.Count} students, key version {version}{(review + missing > 0 ? $", {review + missing} sheet(s) left out" : "")}");
        await notifier.NotifyPermissionAsync(Perms.ResultsVerify, "Results ready to verify", $"{e.Code} {e.Name}", $"/results/{examId}", ct);
        await db.SaveChangesAsync(ct);
        await db.Set<OmrSheet>().Where(s => ready.Select(r => r.SheetId).Contains(s.Id)).ExecuteUpdateAsync(s => s.SetProperty(x => x.Status, SheetStatus.Evaluated), ct);
        await tx.CommitAsync(ct);
        return run.Id;
    }
    private void Act(EvaluationRun run, string action, string? remarks) => db.Set<ResultApproval>().Add(new() { EvaluationRunId = run.Id, ExaminationId = run.ExaminationId, Action = action, Remarks = remarks, UserId = me.UserId!.Value, UserName = me.FullName, At = DateTime.UtcNow });

    private async Task<(Examination, EvaluationRun)> CurrentAsync(Guid examId, CancellationToken ct)
    {
        await exams.RequireAccessAsync(examId, ct);
        var e = await db.Set<Examination>().GetAsync(examId, ct);
        var run = await db.Set<EvaluationRun>().FirstOrDefaultAsync(r => r.ExaminationId == examId && r.IsCurrent, ct) ?? throw new BusinessException("This examination has not been evaluated yet.");
        return (e, run);
    }
    public async Task VerifyAsync(Guid examId, string? remarks, CancellationToken ct)
    {
        var (e, run) = await CurrentAsync(examId, ct);
        if (run.Status != RunStatus.Draft) throw new BusinessException($"These results are {run.Status}.");
        var (v, _) = await ApprovedKeysAsync(examId, ct);
        if (v != run.AnswerKeyVersion) throw new BusinessException("The answer key changed after this evaluation. Evaluate again first.");
        run.Status = RunStatus.Verified; run.VerifiedAt = DateTime.UtcNow; e.Status = ExamStatus.Verified;
        Act(run, "Verified", remarks);
        audit.Log("VerifyResults", "Examination", examId, $"{e.Code} run {run.RunNo} verified");
        await db.SaveChangesAsync(ct);
    }
    public async Task RejectAsync(Guid examId, string? reason, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(reason)) throw new FieldErrorException("reason", "Give a reason.");
        var (e, run) = await CurrentAsync(examId, ct);
        if (run.Status is not (RunStatus.Draft or RunStatus.Verified)) throw new BusinessException($"These results are {run.Status}.");
        run.Status = RunStatus.Rejected; e.Status = ExamStatus.Evaluated;
        Act(run, "Rejected", reason);
        audit.Log("RejectResults", "Examination", examId, $"{e.Code} run {run.RunNo} rejected: {reason}");
        await db.SaveChangesAsync(ct);
    }
    public async Task PublishAsync(Guid examId, string? remarks, CancellationToken ct)
    {
        var (e, run) = await CurrentAsync(examId, ct);
        if (run.Status != RunStatus.Verified) throw new BusinessException("Verify the results before publishing them.");
        var (v, _) = await ApprovedKeysAsync(examId, ct);
        if (v != run.AnswerKeyVersion) throw new BusinessException("The answer key changed after this evaluation. Evaluate again first.");
        foreach (var old in await db.Set<EvaluationRun>().Where(r => r.ExaminationId == examId && r.Status == RunStatus.Published).ToListAsync(ct)) old.Status = RunStatus.Superseded;
        run.Status = RunStatus.Published; run.PublishedAt = DateTime.UtcNow; e.Status = ExamStatus.Published;
        Act(run, "Published", remarks);
        audit.Log("PublishResults", "Examination", examId, $"{e.Code} run {run.RunNo} published");
        foreach (var uid in await db.Set<User>().Where(u => u.StudentId != null && db.Set<StudentResult>().Any(r => r.EvaluationRunId == run.Id && r.StudentId == u.StudentId)).Select(u => u.Id).ToListAsync(ct))
            await notifier.NotifyUserAsync(uid, "Result published", e.Name, "/my-results", ct);
        await db.SaveChangesAsync(ct);
    }
    public async Task<List<RunDto>> RunsAsync(Guid examId, CancellationToken ct)
    {
        await exams.RequireAccessAsync(examId, ct);
        var runs = await db.Set<EvaluationRun>().AsNoTracking().Where(r => r.ExaminationId == examId).OrderByDescending(r => r.RunNo).ToListAsync(ct);
        var acts = (await db.Set<ResultApproval>().AsNoTracking().Where(a => a.ExaminationId == examId).OrderByDescending(a => a.At).ToListAsync(ct)).ToLookup(a => a.EvaluationRunId);
        return runs.Select(r => new RunDto(r.Id, r.RunNo, r.Status, r.AnswerKeyVersion, r.Reason, r.StudentsEvaluated, r.SheetsExcluded, r.IsCurrent, r.CreatedAt, r.VerifiedAt, r.PublishedAt, acts[r.Id].Select(a => new ResultActionDto(a.Action, a.Remarks, a.UserName, a.At)).ToList())).ToList();
    }

    // ---------- lists ----------
    private IQueryable<ResultListRow> Rows(IQueryable<StudentResult> q) => q.Select(r => new ResultListRow
    {
        Id = r.Id, Version = r.RowVersion, ExaminationId = r.ExaminationId, EvaluationRunId = r.EvaluationRunId, ExamCode = r.Examination.Code, ExamName = r.Examination.Name, ExamDate = r.Examination.ExamDate, StudentId = r.StudentId, Rank = r.Rank, RollNumber = r.Student.RollNumber, StudentName = r.Student.FullName, ClassName = r.Student.Class.Name,
        DivisionId = r.Student.DivisionId, DivisionName = r.Student.Division.Name, BatchId = r.Student.BatchId, BatchName = r.Student.Batch == null ? null : r.Student.Batch.Name, Group = r.Student.Group, SetCode = r.PaperSet.SetCode, Correct = r.Correct, Incorrect = r.Incorrect, Unanswered = r.Unanswered, MultipleMarked = r.MultipleMarked,
        TotalMarks = r.TotalMarks, MaxMarks = r.MaxMarks, Percentage = r.Percentage, BatchRank = r.BatchRank, ClassRank = r.ClassRank, RunStatus = r.EvaluationRun.Status, RunNo = r.EvaluationRun.RunNo,
    });
    private IQueryable<StudentResult> ForRun(Guid examId, Guid? runId) => db.Set<StudentResult>().AsNoTracking().Where(r => r.ExaminationId == examId && (runId == null ? r.IsActive : r.EvaluationRunId == runId));
    public async Task<PagedResult<ResultListRow>> ListAsync(Guid examId, Guid? runId, PageRequest p, CancellationToken ct)
    {
        await exams.RequireAccessAsync(examId, ct);
        return await Rows(ForRun(examId, runId)).PageAsync(p, Search, "rank,rollNumber", ct);
    }
    public async Task<byte[]> ExportAsync(Guid examId, PageRequest p, CancellationToken ct)
    {
        await exams.RequireAccessAsync(examId, ct);
        return ExcelRows.Export(excel, "Results", await Rows(ForRun(examId, null)).AllAsync(p, Search, "rank,rollNumber", ct));
    }
    public async Task<byte[]> RankListPdfAsync(Guid examId, CancellationToken ct)
    {
        await exams.RequireAccessAsync(examId, ct);
        var rows = await Rows(ForRun(examId, null)).OrderBy(r => r.Rank).ThenBy(r => r.RollNumber).ToListAsync(ct);
        if (rows.Count == 0) throw new BusinessException("There are no results yet.");
        return pdf.Table(await settings.SchoolAsync(ct), "Rank list – " + rows[0].ExamName, $"{rows[0].ExamCode} · {rows[0].ExamDate:dd-MM-yyyy} · {rows.Count} students · {rows[0].RunStatus}", ["Rank", "Roll no.", "Student", "Division", "Batch", "Correct", "Wrong", "Blank", "Marks", "%"],
            rows.Select(r => (IReadOnlyList<string>)[r.Rank.ToString(), r.RollNumber, r.StudentName, r.DivisionName, r.BatchName ?? "", r.Correct.ToString(), (r.Incorrect + r.MultipleMarked).ToString(), r.Unanswered.ToString(), $"{r.TotalMarks:0.##} / {r.MaxMarks:0.##}", r.Percentage.ToString("0.00")]).ToList());
    }

    /// <summary>Marks of several papers of one series added together (for example, GUJCET PC + Maths).</summary>
    public async Task<(string[] Headers, List<string[]> Rows)> SeriesAsync(string series, CancellationToken ct)
    {
        var ids = await exams.Scope().Where(e => e.SeriesName == series).OrderBy(e => e.ExamDate).ThenBy(e => e.Code).Select(e => new { e.Id, e.Name, e.PaperCode }).ToListAsync(ct);
        if (ids.Count == 0) throw new NotFoundException("Series");
        var examIds = ids.Select(x => x.Id).ToList();
        var res = await db.Set<StudentResult>().AsNoTracking().Where(r => r.IsActive && examIds.Contains(r.ExaminationId)).Select(r => new { r.ExaminationId, r.StudentId, r.Student.RollNumber, r.Student.FullName, Batch = r.Student.Batch == null ? "" : r.Student.Batch.Name, r.Student.Group, r.TotalMarks, r.MaxMarks }).ToListAsync(ct);
        var totals = res.GroupBy(r => r.StudentId).Select(g => new { g.Key, S = g.First(), Total = g.Sum(x => x.TotalMarks), Max = g.Sum(x => x.MaxMarks), By = g.ToDictionary(x => x.ExaminationId, x => x.TotalMarks) }).ToList();
        // Groups sit different papers, so each group has its own ranking.
        var ranks = totals.GroupBy(t => t.S.Group).SelectMany(g => Evaluator.Rank(g.Select(t => (t.Key, t.Total)))).ToDictionary(x => x.Key, x => x.Value);
        string[] headers = ["Group", "Rank", "Roll no.", "Student", "Batch", .. ids.Select(x => x.PaperCode ?? x.Name), "Total", "Out of"];
        return (headers, totals.OrderBy(t => t.S.Group).ThenBy(t => ranks[t.Key]).ThenBy(t => t.S.RollNumber).Select(t => (string[])[t.S.Group.ToString(), ranks[t.Key].ToString(), t.S.RollNumber, t.S.FullName, t.S.Batch, .. ids.Select(x => t.By.TryGetValue(x.Id, out var m) ? m.ToString("0.##") : "–"), t.Total.ToString("0.##"), t.Max.ToString("0.##")]).ToList());
    }
    public Task<List<string>> SeriesNamesAsync(CancellationToken ct) => exams.Scope().Where(e => e.SeriesName != null).Select(e => e.SeriesName!).Distinct().OrderBy(s => s).ToListAsync(ct);

    // ---------- one student ----------
    /// <summary>Staff see examinations they have access to. A student sees only their own published result.</summary>
    private async Task<StudentResult> LoadAsync(Guid resultId, CancellationToken ct)
    {
        var r = await db.Set<StudentResult>().AsNoTracking().AsSplitQuery().Include(x => x.EvaluationRun).Include(x => x.Examination).Include(x => x.Student).ThenInclude(s => s.Class).Include(x => x.Student).ThenInclude(s => s.Division).Include(x => x.Student).ThenInclude(s => s.Batch)
            .Include(x => x.PaperSet).Include(x => x.SubjectResults).ThenInclude(s => s.Subject).Include(x => x.Answers).ThenInclude(a => a.Question).ThenInclude(q => q.Chapter).FirstOrDefaultAsync(x => x.Id == resultId, ct) ?? throw new NotFoundException("Result");
        if (me.Has(Perms.ResultsView)) { await exams.RequireAccessAsync(r.ExaminationId, ct); return r; }
        if (!me.Has(Perms.SelfResults) || r.StudentId != me.StudentId || r.EvaluationRun.Status != RunStatus.Published) throw new NotFoundException("Result");
        return r;
    }
    public async Task<ResultView> ViewAsync(Guid resultId, CancellationToken ct)
    {
        var r = await LoadAsync(resultId, ct);
        var showAnswers = me.Has(Perms.KeysView) || await settings.GetAsync("results.showAnswers", ct) == "true";
        var names = r.SubjectResults.ToDictionary(s => s.SubjectId, s => s.Subject.Name);
        return new()
        {
            Result = await Rows(db.Set<StudentResult>().AsNoTracking().Where(x => x.Id == resultId)).FirstAsync(ct), Subjects = Subjects(r), Chapters = Chapters(r, names), OutOf = await db.Set<StudentResult>().CountAsync(x => x.EvaluationRunId == r.EvaluationRunId, ct), PublishedAt = r.EvaluationRun.PublishedAt,
            Answers = showAnswers ? r.Answers.OrderBy(a => a.Position).Select(a => new AnswerLine(a.Position, a.Question.QuestionNo, names[a.SubjectId], a.Question.Chapter.Name, a.Marked, a.CorrectOptions, a.Outcome, a.Marks)).ToList() : null,
        };
    }
    private static List<ScoreSubject> Subjects(StudentResult r) => r.SubjectResults.OrderBy(s => s.Subject.DisplayOrder).Select(s => new ScoreSubject(s.Subject.Name, s.Correct, s.Incorrect, s.Unanswered, s.MultipleMarked, s.Marks, s.MaxMarks)).ToList();
    private static List<ScoreChapter> Chapters(StudentResult r, Dictionary<Guid, string> names) => r.Answers.GroupBy(a => (Sub: names[a.SubjectId], Ch: a.Question.Chapter.Name)).OrderBy(g => g.Key.Sub).ThenBy(g => g.Key.Ch)
        .Select(g => new ScoreChapter(g.Key.Sub, g.Key.Ch, g.Count(), g.Count(a => a.Outcome == AnswerOutcome.Correct), g.Count(a => a.Outcome is AnswerOutcome.Incorrect or AnswerOutcome.Multiple), g.Count(a => a.Outcome == AnswerOutcome.Unanswered))).ToList();
    private async Task<ScoreDoc> DocAsync(StudentResult r, SchoolInfo school, CancellationToken ct) => new(school, r.Examination.Name, r.Examination.ExamDate.ToString("dd-MM-yyyy"), r.Student.FullName, r.Student.RollNumber, $"{r.Student.Class.Name} / {r.Student.Division.Name}", r.Student.Batch?.Name, r.PaperSet.SetCode, r.TotalMarks, r.MaxMarks, r.Percentage, r.Rank,
        await db.Set<StudentResult>().CountAsync(x => x.EvaluationRunId == r.EvaluationRunId, ct), r.BatchRank, r.ClassRank, r.Correct, r.Incorrect, r.Unanswered, r.MultipleMarked, Subjects(r), Chapters(r, r.SubjectResults.ToDictionary(s => s.SubjectId, s => s.Subject.Name)), r.EvaluationRun.RunNo, r.EvaluationRun.PublishedAt?.ToString("dd-MM-yyyy") ?? "NOT PUBLISHED");
    public async Task<(byte[] Pdf, string Name)> ScorecardAsync(Guid resultId, CancellationToken ct)
    {
        var r = await LoadAsync(resultId, ct);
        return (pdf.Scorecard(await DocAsync(r, await settings.SchoolAsync(ct), ct)), $"scorecard-{r.Examination.Code}-{r.Student.RollNumber}.pdf");
    }
    public async Task<byte[]> ScorecardsAsync(Guid examId, Guid? batchId, CancellationToken ct)
    {
        await exams.RequireAccessAsync(examId, ct);
        var ids = await db.Set<StudentResult>().Where(r => r.ExaminationId == examId && r.IsActive && (batchId == null || r.Student.BatchId == batchId)).OrderBy(r => r.Student.RollNumber).Select(r => r.Id).ToListAsync(ct);
        if (ids.Count == 0) throw new BusinessException("There are no results yet.");
        var school = await settings.SchoolAsync(ct);
        var docs = new List<ScoreDoc>();
        foreach (var id in ids) docs.Add(await DocAsync(await LoadAsync(id, ct), school, ct));
        return pdf.Scorecards(docs);
    }
    public Task<PagedResult<ResultListRow>> MineAsync(PageRequest p, CancellationToken ct)
    {
        var sid = me.StudentId ?? Guid.Empty;
        return Rows(db.Set<StudentResult>().AsNoTracking().Where(r => r.StudentId == sid && r.EvaluationRun.Status == RunStatus.Published)).PageAsync(p, Search, "-examDate", ct);
    }
}
