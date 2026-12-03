using BMPatel.Application.Common;
using BMPatel.Application.Exams;
using BMPatel.Domain.Entities;
using BMPatel.Domain.Security;
using Microsoft.EntityFrameworkCore;

namespace BMPatel.Application.Analytics;

public record Kpi(string Key, string Label, decimal Value, string? Hint = null, string? Link = null);
public record Point(string Label, decimal Value, decimal? Value2 = null, string? Color = null);
public record Activity(DateTime At, string UserName, string Action, string? Summary);
public record CalendarItem(Guid Id, string Code, string Name, DateOnly Date, TimeOnly? Time, ExamStatus Status, string ClassName);
public class DashboardDto
{
    public string Role { get; init; } = "";
    public List<Kpi> Kpis { get; init; } = [];
    public List<Point> ExamPerformance { get; init; } = [];
    public List<Point> SubjectPerformance { get; init; } = [];
    public List<Point> BatchPerformance { get; init; } = [];
    public List<Point> ScanStatus { get; init; } = [];
    public List<Point> SheetsPerDay { get; init; } = [];
    public List<Point> QuestionStatus { get; init; } = [];
    public List<Point> MyProgress { get; init; } = [];
    public List<Activity> Recent { get; init; } = [];
    public List<CalendarItem> Calendar { get; init; } = [];
}
public record Spread(string Label, int Count);
public record QuestionStat(string QuestionNo, string SubjectName, string ChapterName, int Attempts, int Correct, int Wrong, int Blank, decimal PercentCorrect);
public record ChapterStat(string SubjectName, string ChapterName, int Asked, int Correct, decimal PercentCorrect);
public class ExamAnalytics
{
    public int Students { get; init; }
    public decimal Average { get; init; }
    public decimal Highest { get; init; }
    public decimal Lowest { get; init; }
    public decimal Median { get; init; }
    public decimal MaxMarks { get; init; }
    public List<Spread> Distribution { get; init; } = [];
    public List<Point> Subjects { get; init; } = [];
    public List<Point> Batches { get; init; } = [];
    public List<Point> Divisions { get; init; } = [];
    public List<Point> Sets { get; init; } = [];
    public List<ChapterStat> Chapters { get; init; } = [];
    public List<QuestionStat> Questions { get; init; } = [];
}
public record ComparePoint(Guid ExamId, string Code, string Name, DateOnly Date, decimal AveragePercent, decimal HighestPercent, int Students);
public record ProgressPoint(string ExamCode, string ExamName, DateOnly Date, decimal Percentage, decimal ClassAverage, int Rank);

public class AnalyticsService(IAppDbContext db, ICurrentUser me, ExamService exams)
{
    private static decimal R(decimal? v) => Math.Round(v ?? 0, 2);

    public async Task<DashboardDto> DashboardAsync(CancellationToken ct)
    {
        var role = me.RoleCode;
        if (me.Has(Perms.SelfResults) && me.StudentId is not null) return await StudentAsync(ct);
        var today = DateOnly.FromDateTime(DateTime.Today);
        var from = today.AddDays(-31);
        var scope = exams.Scope();
        var calendar = await scope.Where(e => e.ExamDate >= from && e.ExamDate <= today.AddDays(92) && e.Status != ExamStatus.Cancelled).OrderBy(e => e.ExamDate).Take(200).Select(e => new CalendarItem(e.Id, e.Code, e.Name, e.ExamDate, e.StartTime, e.Status, e.Class.Name)).ToListAsync(ct);
        var kpis = new List<Kpi>();
        var dayStart = DateTime.SpecifyKind(DateTime.Today.ToUniversalTime(), DateTimeKind.Utc);
        async Task Add(string key, string label, Task<int> n, string? hint = null, string? link = null) => kpis.Add(new(key, label, await n, hint, link));
        if (role == RoleCodes.Helper)
        {
            await Add("pendingBatches", "Scan batches open", db.Set<ScanBatch>().CountAsync(b => b.Status == BatchStatus.Open || b.Status == BatchStatus.Processing, ct), null, "/scanning");
            await Add("sheetsToday", "Sheets read today", db.Set<ScanResult>().CountAsync(r => r.CreatedAt >= dayStart, ct));
            await Add("failed", "Failed sheets", db.Set<ScanResult>().CountAsync(r => r.Status == ScanStatus.Failed, ct), null, "/scanning/sheets?status=Failed");
            await Add("review", "Waiting for review", db.Set<ScanResult>().CountAsync(r => r.Status == ScanStatus.NeedsReview, ct), null, "/scanning/sheets?status=NeedsReview");
            await Add("toPrint", "Papers to print", scope.CountAsync(e => e.Status == ExamStatus.Locked && e.PrintedAt == null, ct), null, "/exams?status=Locked");
            await Add("scanners", "Active scanners", db.Set<ScannerDevice>().CountAsync(s => s.IsActive, ct));
        }
        else if (role == RoleCodes.Teacher)
        {
            var subs = db.Set<TeacherSubject>().Where(t => t.TeacherId == me.TeacherId).Select(t => t.SubjectId);
            await Add("subjects", "My subjects", subs.CountAsync(ct));
            await Add("questions", "Questions in my subjects", db.Set<Question>().CountAsync(q => subs.Contains(q.SubjectId), ct), null, "/questions");
            await Add("pendingQuestions", "My questions in progress", db.Set<Question>().CountAsync(q => q.CreatedBy == me.UserId && q.Status != QuestionStatus.Available && q.Status != QuestionStatus.Retired, ct), null, "/questions");
            await Add("upcoming", "Upcoming tests", scope.CountAsync(e => e.ExamDate >= today && e.Status != ExamStatus.Cancelled, ct), null, "/exams");
            await Add("results", "Results available", scope.CountAsync(e => e.Status == ExamStatus.Evaluated || e.Status == ExamStatus.Verified || e.Status == ExamStatus.Published, ct), null, "/results");
        }
        else
        {
            await Add("students", "Students", db.Set<Student>().CountAsync(s => s.IsActive, ct), null, "/masters/students");
            if (role == RoleCodes.Owner) await Add("teachers", "Teachers", db.Set<Teacher>().CountAsync(t => t.IsActive, ct), null, "/masters/teachers");
            await Add("exams", "Examinations", scope.CountAsync(e => e.Status != ExamStatus.Cancelled, ct), null, "/exams");
            await Add("upcoming", "Upcoming exams", scope.CountAsync(e => e.ExamDate >= today && e.Status != ExamStatus.Cancelled, ct), null, "/exams");
            await Add("sheets", "OMR sheets read", db.Set<ScanResult>().CountAsync(r => r.IsActive, ct), null, "/scanning/sheets");
            await Add("approvals", "Papers to approve", scope.CountAsync(e => e.Status == ExamStatus.Submitted, ct), null, "/exams?status=Submitted");
            await Add("verify", "Results to verify", db.Set<EvaluationRun>().CountAsync(r => r.IsCurrent && r.Status == RunStatus.Draft, ct), null, "/results");
            await Add("review", "Sheets to review", db.Set<ScanResult>().CountAsync(r => r.Status == ScanStatus.NeedsReview, ct), null, "/scanning/sheets?status=NeedsReview");
            await Add("corrections", "Corrections to approve", db.Set<ScanReview>().CountAsync(r => r.Status == ReviewStatus.PendingApproval, ct), null, "/scanning/approvals");
        }
        var showResults = me.Has(Perms.ResultsView);
        var ids = scope.Select(e => e.Id);
        var act = db.Set<StudentResult>().AsNoTracking().Where(r => r.IsActive && ids.Contains(r.ExaminationId));
        var sub = db.Set<SubjectResult>().AsNoTracking().Where(s => act.Any(r => r.Id == s.StudentResultId) && s.MaxMarks > 0);
        if (role == RoleCodes.Teacher) sub = sub.Where(s => db.Set<TeacherSubject>().Any(t => t.TeacherId == me.TeacherId && t.SubjectId == s.SubjectId));
        var weekAgo = dayStart.AddDays(-13);
        // Times are stored in UTC, so they are turned into school time before they are put into days.
        var days = me.Has(Perms.ScanView) ? (await db.Set<ScanResult>().Where(r => r.CreatedAt >= weekAgo).Select(r => r.CreatedAt).ToListAsync(ct)).GroupBy(t => t.ToLocalTime().Date).ToDictionary(g => g.Key, g => g.Count()) : [];
        return new()
        {
            Role = role, Kpis = kpis, Calendar = calendar,
            ExamPerformance = !showResults ? [] : (await act.GroupBy(r => new { r.Examination.Code, r.Examination.ExamDate }).Select(g => new { g.Key, Avg = g.Average(x => x.Percentage), Max = g.Max(x => x.Percentage) }).OrderByDescending(x => x.Key.ExamDate).Take(8).ToListAsync(ct)).OrderBy(x => x.Key.ExamDate).Select(x => new Point(x.Key.Code, R(x.Avg), R(x.Max))).ToList(),
            SubjectPerformance = !showResults ? [] : (await sub.GroupBy(s => new { s.Subject.Name, s.Subject.Color }).Select(g => new { g.Key, V = g.Sum(x => x.Marks) * 100 / g.Sum(x => x.MaxMarks) }).ToListAsync(ct)).Select(x => new Point(x.Key.Name, R(x.V), null, x.Key.Color)).OrderBy(p => p.Label).ToList(),
            BatchPerformance = !showResults ? [] : (await act.Where(r => r.Student.Batch != null).GroupBy(r => r.Student.Batch!.Name).Select(g => new { g.Key, V = g.Average(x => x.Percentage) }).ToListAsync(ct)).Select(x => new Point(x.Key, R(x.V))).OrderBy(p => p.Label).ToList(),
            ScanStatus = !me.Has(Perms.ScanView) ? [] : (await db.Set<ScanResult>().GroupBy(r => r.Status).Select(g => new { g.Key, N = g.Count() }).ToListAsync(ct)).Select(x => new Point(x.Key.ToString(), x.N)).ToList(),
            SheetsPerDay = !me.Has(Perms.ScanView) ? [] : Enumerable.Range(0, 14).Select(i => DateTime.Today.AddDays(i - 13)).Select(d => new Point(d.ToString("dd MMM"), days.GetValueOrDefault(d))).ToList(),
            QuestionStatus = !me.Has(Perms.QuestionsView) ? [] : (await db.Set<Question>().Where(q => me.Has(Perms.QuestionsAllSubjects) || db.Set<TeacherSubject>().Any(t => t.TeacherId == me.TeacherId && t.SubjectId == q.SubjectId)).GroupBy(q => q.Status).Select(g => new { g.Key, N = g.Count() }).ToListAsync(ct)).OrderBy(x => x.Key).Select(x => new Point(x.Key.ToString(), x.N)).ToList(),
            Recent = await db.Set<AuditLog>().AsNoTracking().Where(a => me.Has(Perms.AuditView) || a.UserId == me.UserId).Where(a => a.Summary != null && a.Action != "LoginFailed").OrderByDescending(a => a.At).Take(10).Select(a => new Activity(a.At, a.UserName, a.Action, a.Summary)).ToListAsync(ct),
        };
    }

    private async Task<DashboardDto> StudentAsync(CancellationToken ct)
    {
        var p = await ProgressAsync(me.StudentId!.Value, true, ct);
        var st = await db.Set<Student>().AsNoTracking().GetAsync(me.StudentId!.Value, ct);
        var g = st.Group.ToString();
        var today = DateOnly.FromDateTime(DateTime.Today);
        var sub = await db.Set<SubjectResult>().AsNoTracking().Where(s => s.MaxMarks > 0 && db.Set<StudentResult>().Any(r => r.Id == s.StudentResultId && r.StudentId == st.Id && r.EvaluationRun.Status == RunStatus.Published)).GroupBy(s => new { s.Subject.Name, s.Subject.Color }).Select(x => new { x.Key, V = x.Sum(y => y.Marks) * 100 / x.Sum(y => y.MaxMarks) }).ToListAsync(ct);
        // Students see the date and name of their exams, nothing else.
        var cal = (await db.Set<Examination>().AsNoTracking().Include(e => e.Class).Where(e => e.ClassId == st.ClassId && e.AcademicYearId == st.AcademicYearId && e.ExamDate >= today && (e.Status == ExamStatus.Locked || e.Status == ExamStatus.Approved) && (!e.Batches.Any() || e.Batches.Any(b => b.BatchId == st.BatchId))).OrderBy(e => e.ExamDate).Take(50).ToListAsync(ct)).Where(e => e.StudentGroups.Csv().Contains(g)).Select(e => new CalendarItem(e.Id, "", e.Name, e.ExamDate, e.StartTime, ExamStatus.Locked, e.Class.Name)).ToList();
        return new()
        {
            Role = RoleCodes.Student, Calendar = cal, MyProgress = p.Select(x => new Point(x.ExamCode, x.Percentage, x.ClassAverage)).ToList(), SubjectPerformance = sub.Select(x => new Point(x.Key.Name, R(x.V), null, x.Key.Color)).ToList(),
            Kpis = [new("published", "Published results", p.Count, null, "/my-results"), new("average", "My average %", p.Count == 0 ? 0 : R(p.Average(x => x.Percentage))), new("best", "Best %", p.Count == 0 ? 0 : p.Max(x => x.Percentage)), new("bestRank", "Best rank", p.Count == 0 ? 0 : p.Min(x => x.Rank))],
        };
    }

    public async Task<ExamAnalytics> ExamAsync(Guid examId, CancellationToken ct)
    {
        await exams.RequireAccessAsync(examId, ct);
        var rows = await db.Set<StudentResult>().AsNoTracking().Where(r => r.ExaminationId == examId && r.IsActive).Select(r => new { r.Id, r.TotalMarks, r.MaxMarks, r.Percentage, Batch = r.Student.Batch == null ? "No batch" : r.Student.Batch.Name, Div = r.Student.Division.Name, Set = r.PaperSet.SetCode }).ToListAsync(ct);
        if (rows.Count == 0) return new();
        var marks = rows.Select(r => r.TotalMarks).Order().ToList();
        List<Point> Avg<T>(Func<T, string> key, IEnumerable<T> src, Func<T, decimal> pct) => src.GroupBy(key).OrderBy(g => g.Key).Select(g => new Point(g.Key, R(g.Average(pct)), g.Count())).ToList();
        var ans = db.Set<StudentAnswer>().AsNoTracking().Where(a => a.StudentResult.ExaminationId == examId && a.StudentResult.IsActive);
        var subjNames = await db.Set<Subject>().ToDictionaryAsync(s => s.Id, s => s.Name, ct);
        var qs = await ans.GroupBy(a => new { a.QuestionId, a.Question.QuestionNo, a.SubjectId, Chapter = a.Question.Chapter.Name }).Select(g => new { g.Key, N = g.Count(), C = g.Count(x => x.Outcome == AnswerOutcome.Correct), W = g.Count(x => x.Outcome == AnswerOutcome.Incorrect || x.Outcome == AnswerOutcome.Multiple), B = g.Count(x => x.Outcome == AnswerOutcome.Unanswered) }).ToListAsync(ct);
        var subs = await db.Set<SubjectResult>().AsNoTracking().Where(s => db.Set<StudentResult>().Any(r => r.Id == s.StudentResultId && r.ExaminationId == examId && r.IsActive) && s.MaxMarks > 0).GroupBy(s => new { s.Subject.Name, s.Subject.Color }).Select(g => new { g.Key, V = g.Sum(x => x.Marks) * 100 / g.Sum(x => x.MaxMarks), Max = g.Max(x => x.Marks) }).ToListAsync(ct);
        return new()
        {
            Students = rows.Count, Average = R(marks.Average()), Highest = marks[^1], Lowest = marks[0], Median = marks.Count % 2 == 1 ? marks[marks.Count / 2] : R((marks[marks.Count / 2 - 1] + marks[marks.Count / 2]) / 2), MaxMarks = rows[0].MaxMarks,
            Distribution = [new("Below 0", rows.Count(r => r.Percentage < 0)), .. Enumerable.Range(0, 10).Select(i => new Spread($"{i * 10}–{i * 10 + 10}", rows.Count(r => r.Percentage >= i * 10 && (r.Percentage < i * 10 + 10 || i == 9))))],
            Subjects = subs.OrderBy(s => s.Key.Name).Select(s => new Point(s.Key.Name, R(s.V), R(s.Max), s.Key.Color)).ToList(), Batches = Avg(r => r.Batch, rows, r => r.Percentage), Divisions = Avg(r => r.Div, rows, r => r.Percentage), Sets = Avg(r => r.Set, rows, r => r.Percentage),
            Chapters = qs.GroupBy(q => (S: subjNames[q.Key.SubjectId], q.Key.Chapter)).Select(g => new ChapterStat(g.Key.S, g.Key.Chapter, g.Sum(x => x.N), g.Sum(x => x.C), R(g.Sum(x => x.C) * 100m / g.Sum(x => x.N)))).OrderBy(c => c.PercentCorrect).ToList(),
            Questions = qs.Select(q => new QuestionStat(q.Key.QuestionNo, subjNames[q.Key.SubjectId], q.Key.Chapter, q.N, q.C, q.W, q.B, R(q.C * 100m / q.N))).OrderBy(q => q.PercentCorrect).ToList(),
        };
    }

    public async Task<List<ComparePoint>> CompareAsync(Guid? classId, Guid? examTypeId, CancellationToken ct)
    {
        var ids = exams.Scope().Where(e => (classId == null || e.ClassId == classId) && (examTypeId == null || e.ExamTypeId == examTypeId)).Select(e => e.Id);
        var rows = await db.Set<StudentResult>().AsNoTracking().Where(r => r.IsActive && ids.Contains(r.ExaminationId)).GroupBy(r => new { r.ExaminationId, r.Examination.Code, r.Examination.Name, r.Examination.ExamDate }).Select(g => new { g.Key, Avg = g.Average(x => x.Percentage), Max = g.Max(x => x.Percentage), N = g.Count() }).OrderBy(x => x.Key.ExamDate).Take(60).ToListAsync(ct);
        return rows.Select(x => new ComparePoint(x.Key.ExaminationId, x.Key.Code, x.Key.Name, x.Key.ExamDate, R(x.Avg), R(x.Max), x.N)).ToList();
    }

    public async Task<List<ProgressPoint>> ProgressAsync(Guid studentId, bool publishedOnly, CancellationToken ct)
    {
        if (!me.Has(Perms.ResultsView)) { if (studentId != me.StudentId) throw new ForbiddenException(); publishedOnly = true; }
        var mine = db.Set<StudentResult>().AsNoTracking().Where(r => r.StudentId == studentId && (publishedOnly ? r.EvaluationRun.Status == RunStatus.Published : r.IsActive));
        if (me.Has(Perms.ResultsView)) { var ids = exams.Scope().Select(e => e.Id); mine = mine.Where(r => ids.Contains(r.ExaminationId)); }
        var rows = await mine.OrderBy(r => r.Examination.ExamDate).Select(r => new { r.Examination.Code, r.Examination.Name, r.Examination.ExamDate, r.Percentage, r.Rank, Avg = db.Set<StudentResult>().Where(x => x.EvaluationRunId == r.EvaluationRunId).Average(x => x.Percentage) }).ToListAsync(ct);
        return rows.Select(r => new ProgressPoint(r.Code, r.Name, r.ExamDate, r.Percentage, R(r.Avg), r.Rank)).ToList();
    }
}
