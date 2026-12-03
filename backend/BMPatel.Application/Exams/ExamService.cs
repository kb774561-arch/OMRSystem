using System.Security.Cryptography;
using BMPatel.Application.Common;
using BMPatel.Application.Documents;
using BMPatel.Domain.Entities;
using BMPatel.Domain.Security;
using BMPatel.Domain.Services;
using Microsoft.EntityFrameworkCore;

namespace BMPatel.Application.Exams;

public class ExamService(IAppDbContext db, ICurrentUser me, IExcelService excel, IAuditService audit, INotifier notifier)
{
    private static readonly string[] Search = ["Code", "Name", "SeriesName", "ClassName"];

    /// <summary>Teachers see only examinations that include one of their subjects.</summary>
    public IQueryable<Examination> Scope()
    {
        var q = db.Set<Examination>().AsNoTracking();
        if (me.Has(Perms.ExamsAll)) return q;
        var tid = me.TeacherId ?? Guid.Empty;
        return q.Where(e => e.Subjects.Any(s => db.Set<TeacherSubject>().Any(t => t.TeacherId == tid && t.SubjectId == s.SubjectId)));
    }
    public async Task RequireAccessAsync(Guid examId, CancellationToken ct)
    {
        if (!await Scope().AnyAsync(e => e.Id == examId, ct)) throw new NotFoundException("Examination");
    }
    private static IQueryable<ExamRow> Rows(IQueryable<Examination> q) => q.Select(e => new ExamRow
    {
        Id = e.Id, Version = e.RowVersion, Code = e.Code, Name = e.Name, SeriesName = e.SeriesName, ExamTypeId = e.ExamTypeId, ExamTypeName = e.ExamType.Name, ExamTypeCode = e.ExamType.Code, ClassId = e.ClassId, ClassName = e.Class.Name,
        AcademicYearId = e.AcademicYearId, AcademicYearName = e.AcademicYear.Name, StudentGroups = e.StudentGroups, ExamDate = e.ExamDate, StartTime = e.StartTime, DurationMinutes = e.DurationMinutes, TotalQuestions = e.TotalQuestions,
        TotalMarks = e.TotalMarks, NumberOfSets = e.NumberOfSets, Medium = e.Medium, Status = e.Status, SelectedQuestions = e.Questions.Count, IsPrinted = e.PrintedAt != null,
    });
    public Task<PagedResult<ExamRow>> ListAsync(PageRequest r, CancellationToken ct) => Rows(Scope()).PageAsync(r, Search, "-examDate,code", ct);
    public async Task<byte[]> ExportAsync(PageRequest r, CancellationToken ct) => ExcelRows.Export(excel, "Examinations", await Rows(Scope()).AllAsync(r, Search, "-examDate", ct));

    public IQueryable<Student> Eligible(Examination e)
    {
        var groups = e.StudentGroups.Csv().Select(Enum.Parse<StudentGroup>).ToList();
        var q = db.Set<Student>().Where(s => s.IsActive && s.ClassId == e.ClassId && s.AcademicYearId == e.AcademicYearId && groups.Contains(s.Group));
        return db.Set<ExaminationBatch>().Any(b => b.ExaminationId == e.Id) ? q.Where(s => db.Set<ExaminationBatch>().Any(b => b.ExaminationId == e.Id && b.BatchId == s.BatchId)) : q;
    }

    public async Task<ExamDetail> GetAsync(Guid id, CancellationToken ct)
    {
        var row = await Rows(Scope().Where(e => e.Id == id)).FirstOrDefaultAsync(ct) ?? throw new NotFoundException("Examination");
        var e = await db.Set<Examination>().AsNoTracking().AsSplitQuery().Include(x => x.Batches).ThenInclude(b => b.Batch).Include(x => x.Subjects).ThenInclude(s => s.Subject)
            .Include(x => x.PatternVersion).Include(x => x.PaperSets).Include(x => x.OmrTemplateVersion!).ThenInclude(v => v.OmrTemplate).FirstAsync(x => x.Id == id, ct);
        var counts = await db.Set<ExaminationQuestion>().Where(q => q.ExaminationId == id).GroupBy(q => q.ExaminationSubjectId).Select(g => new { g.Key, N = g.Count() }).ToDictionaryAsync(g => g.Key, g => g.N, ct);
        var keys = await db.Set<AnswerKey>().AsNoTracking().Where(k => k.ExaminationId == id && k.PaperSet.IsActive).ToListAsync(ct);
        var names = await db.Set<User>().Where(u => keys.Select(k => k.ApprovedBy).Contains(u.Id) || u.Id == e.ApprovedBy).ToDictionaryAsync(u => u.Id, u => u.FullName, ct);
        return new()
        {
            Exam = row, PatternVersionId = e.PatternVersionId, PatternName = e.PatternVersion?.Name, PaperCode = e.PaperCode, ShuffleQuestions = e.ShuffleQuestions, ShuffleOptions = e.ShuffleOptions, EasyPercent = e.EasyPercent, MediumPercent = e.MediumPercent, HardPercent = e.HardPercent,
            MultipleMarkPolicy = e.MultipleMarkPolicy, Instructions = e.Instructions, OmrTemplateVersionId = e.OmrTemplateVersionId, OmrTemplateName = e.OmrTemplateVersion is { } v ? $"{v.OmrTemplate.Name} (version {v.Version})" : null,
            BatchIds = e.Batches.Select(b => b.BatchId).ToList(), BatchNames = e.Batches.Select(b => b.Batch.Name).ToList(), Subjects = e.Subjects.OrderBy(s => s.SortOrder).Select(s => ToDto(s, counts.GetValueOrDefault(s.Id))).ToList(),
            Sets = e.PaperSets.OrderByDescending(s => s.IsActive).ThenByDescending(s => s.Version).ThenBy(s => s.SetCode).Select(s => new SetDto(s.Id, s.SetCode, s.Version, s.PaperCode, s.Seed, s.IsActive, s.ContentHash, s.CreatedAt, s.PrintedAt)).ToList(),
            Keys = keys.GroupBy(k => k.Version).OrderByDescending(g => g.Key).Select(g => g.First()).Select(k => new KeySummary(k.Version, k.Status, k.Reason, k.CreatedAt, k.ApprovedAt, k.ApprovedBy is { } a ? names.GetValueOrDefault(a) : null, keys.Count(x => x.Version == k.Version))).ToList(),
            ApprovedAt = e.ApprovedAt, ApprovedByName = e.ApprovedBy is { } ab ? names.GetValueOrDefault(ab) : null, LockedAt = e.LockedAt, PrintedAt = e.PrintedAt, EligibleStudents = await Eligible(e).CountAsync(ct),
            SheetsGenerated = await db.Set<OmrSheet>().CountAsync(s => s.ExaminationId == id && s.Status != SheetStatus.Void, ct), CanEdit = e.Status == ExamStatus.Draft && me.Has(Perms.ExamsCreate),
        };
    }
    private static ExamSubjectDto ToDto(ExaminationSubject s, int selected) => new() { Id = s.Id, SubjectId = s.SubjectId, SubjectName = s.Subject.Name, Color = s.Subject.Color, QuestionCount = s.QuestionCount, PositiveMarks = s.PositiveMarks, NegativeMarks = s.NegativeMarks, UnansweredMarks = s.UnansweredMarks, ChapterIds = s.ChapterIds, Selected = selected };

    public async Task<ExamDetail> CreateAsync(ExamInput i, CancellationToken ct)
    {
        var e = new Examination { Status = ExamStatus.Draft };
        await FillAsync(e, i, true, ct);
        var type = await db.Set<ExamType>().GetAsync(e.ExamTypeId, ct);
        var prefix = $"{type.Code}-{e.ExamDate:yyyyMMdd}-";
        e.Code = prefix + (await db.Set<Examination>().IgnoreQueryFilters().CountAsync(x => x.Code.StartsWith(prefix), ct) + 1).ToString("D2");
        db.Set<Examination>().Add(e);
        await db.SaveChangesAsync(ct);
        return await GetAsync(e.Id, ct);
    }
    public async Task<ExamDetail> UpdateAsync(Guid id, ExamInput i, CancellationToken ct)
    {
        await RequireAccessAsync(id, ct);
        var e = await db.Set<Examination>().Include(x => x.Subjects).Include(x => x.Batches).GetAsync(id, ct);
        RequireStatus(e, "edited", ExamStatus.Draft);
        db.CheckVersion(e, i.Version);
        await FillAsync(e, i, false, ct);
        await db.SaveChangesAsync(ct);
        return await GetAsync(id, ct);
    }
    private async Task FillAsync(Examination e, ExamInput i, bool isNew, CancellationToken ct)
    {
        if (!await db.Set<ExamType>().AnyAsync(x => x.Id == i.ExamTypeId, ct)) throw new FieldErrorException("examTypeId", "Select a valid exam type.");
        if (!await db.Set<SchoolClass>().AnyAsync(x => x.Id == i.ClassId, ct)) throw new FieldErrorException("classId", "Select a valid class.");
        var batchIds = i.BatchIds.Distinct().ToList();
        if (batchIds.Count > 0 && await db.Set<Batch>().CountAsync(b => batchIds.Contains(b.Id) && b.ClassId == i.ClassId, ct) != batchIds.Count) throw new FieldErrorException("batchIds", "Select batches of the chosen class.");
        List<ExaminationSubject> wanted;
        if (i.PatternVersionId is { } pid)
        {
            var p = await db.Set<ExamPatternVersion>().AsNoTracking().Include(x => x.Sections).FirstOrDefaultAsync(x => x.Id == pid && x.ExamTypeId == i.ExamTypeId, ct) ?? throw new FieldErrorException("patternVersionId", "Select a pattern of the chosen exam type.");
            var secs = p.Sections.Where(s => s.PaperCode == i.PaperCode).OrderBy(s => s.SortOrder).ToList();
            if (secs.Count == 0) throw new FieldErrorException("paperCode", "This pattern has no such paper.");
            i.DurationMinutes = secs[0].PaperDurationMinutes;
            wanted = secs.Select((s, n) => new ExaminationSubject { ExaminationId = e.Id, SubjectId = s.SubjectId, SortOrder = n + 1, QuestionCount = s.QuestionCount, PositiveMarks = s.PositiveMarks, NegativeMarks = s.NegativeMarks, UnansweredMarks = s.UnansweredMarks, ChapterIds = i.Subjects.FirstOrDefault(x => x.SubjectId == s.SubjectId)?.ChapterIds ?? [] }).ToList();
        }
        else wanted = i.Subjects.Select((s, n) => new ExaminationSubject { ExaminationId = e.Id, SubjectId = s.SubjectId, SortOrder = n + 1, QuestionCount = s.QuestionCount, PositiveMarks = s.PositiveMarks, NegativeMarks = Math.Abs(s.NegativeMarks), UnansweredMarks = s.UnansweredMarks, ChapterIds = s.ChapterIds }).ToList();

        var subjectIds = wanted.Select(w => w.SubjectId).ToList();
        if (await db.Set<Subject>().CountAsync(s => subjectIds.Contains(s.Id), ct) != subjectIds.Distinct().Count()) throw new FieldErrorException("subjects", "Select valid subjects.");
        if (!me.Has(Perms.ExamsAll) && await db.Set<TeacherSubject>().CountAsync(t => t.TeacherId == me.TeacherId && subjectIds.Contains(t.SubjectId), ct) != subjectIds.Count) throw new ForbiddenException("You can only create examinations for your own subjects.");
        var total = wanted.Sum(s => s.QuestionCount);
        if (i.OmrTemplateVersionId is { } tv) await CheckTemplateAsync(tv, total, i.NumberOfSets, ct);
        e.Name = i.Name.Trim(); e.SeriesName = string.IsNullOrWhiteSpace(i.SeriesName) ? null : i.SeriesName.Trim(); e.ExamTypeId = i.ExamTypeId; e.PatternVersionId = i.PatternVersionId; e.PaperCode = i.PatternVersionId is null ? null : i.PaperCode; e.AcademicYearId = i.AcademicYearId; e.ClassId = i.ClassId;
        e.StudentGroups = string.Join(',', i.StudentGroups.Csv()); e.ExamDate = i.ExamDate; e.StartTime = i.StartTime; e.DurationMinutes = i.DurationMinutes; e.Medium = i.Medium; e.NumberOfSets = i.NumberOfSets; e.ShuffleQuestions = i.ShuffleQuestions; e.ShuffleOptions = i.ShuffleOptions;
        e.EasyPercent = i.EasyPercent; e.MediumPercent = i.MediumPercent; e.HardPercent = i.HardPercent; e.MultipleMarkPolicy = i.MultipleMarkPolicy; e.Instructions = i.Instructions; e.OmrTemplateVersionId = i.OmrTemplateVersionId;
        e.TotalQuestions = total; e.TotalMarks = wanted.Sum(s => s.QuestionCount * s.PositiveMarks);

        // Keep existing subject rows where possible so that questions already chosen stay in place.
        foreach (var gone in e.Subjects.Where(s => wanted.All(w => w.SubjectId != s.SubjectId)).ToList())
        {
            db.Set<ExaminationQuestion>().RemoveRange(await db.Set<ExaminationQuestion>().Where(q => q.ExaminationSubjectId == gone.Id).ToListAsync(ct));
            e.Subjects.Remove(gone); db.Set<ExaminationSubject>().Remove(gone);
        }
        foreach (var w in wanted)
        {
            var s = e.Subjects.FirstOrDefault(x => x.SubjectId == w.SubjectId);
            if (s is null) { e.Subjects.Add(w); if (!isNew) db.Set<ExaminationSubject>().Add(w); continue; }
            s.SortOrder = w.SortOrder; s.QuestionCount = w.QuestionCount; s.PositiveMarks = w.PositiveMarks; s.NegativeMarks = w.NegativeMarks; s.UnansweredMarks = w.UnansweredMarks; s.ChapterIds = w.ChapterIds;
        }
        foreach (var gone in e.Batches.Where(b => !batchIds.Contains(b.BatchId)).ToList()) e.Batches.Remove(gone);
        foreach (var b in batchIds.Where(b => e.Batches.All(x => x.BatchId != b))) e.Batches.Add(new() { ExaminationId = e.Id, BatchId = b });
    }
    private async Task CheckTemplateAsync(Guid versionId, int questions, int sets, CancellationToken ct)
    {
        var t = await db.Set<OmrTemplateVersion>().FirstOrDefaultAsync(v => v.Id == versionId, ct) ?? throw new FieldErrorException("omrTemplateVersionId", "Select a valid OMR template.");
        if (t.QuestionCount < questions) throw new FieldErrorException("omrTemplateVersionId", $"This template has {t.QuestionCount} questions, but the exam has {questions}.");
        if (t.SetCount < sets) throw new FieldErrorException("omrTemplateVersionId", $"This template supports {t.SetCount} paper sets, but the exam has {sets}.");
    }

    public async Task SetTemplateAsync(Guid id, Guid versionId, CancellationToken ct)
    {
        await RequireAccessAsync(id, ct);
        var e = await db.Set<Examination>().GetAsync(id, ct);
        await CheckTemplateAsync(versionId, e.TotalQuestions, e.NumberOfSets, ct);
        if (await db.Set<OmrSheet>().AnyAsync(s => s.ExaminationId == id && s.Status != SheetStatus.Void, ct)) throw new BusinessException("OMR sheets already exist for this exam, so the template cannot change.");
        e.OmrTemplateVersionId = versionId;
        await db.SaveChangesAsync(ct);
    }

    public async Task DeleteAsync(Guid id, CancellationToken ct)
    {
        await RequireAccessAsync(id, ct);
        var e = await db.Set<Examination>().GetAsync(id, ct);
        RequireStatus(e, "deleted", ExamStatus.Draft);
        if (!me.Has(Perms.ExamsAll) && e.CreatedBy != me.UserId) throw new ForbiddenException();
        e.IsDeleted = true;
        await db.SaveChangesAsync(ct);
    }
    private static void RequireStatus(Examination e, string action, params ExamStatus[] allowed)
    {
        if (!allowed.Contains(e.Status)) throw new BusinessException($"This examination is {e.Status}, so it cannot be {action}.");
    }

    // ---------- paper designer ----------
    public async Task<List<DesignerSection>> DesignerAsync(Guid id, CancellationToken ct)
    {
        await RequireAccessAsync(id, ct);
        var subjects = await db.Set<ExaminationSubject>().AsNoTracking().Include(s => s.Subject).Where(s => s.ExaminationId == id).OrderBy(s => s.SortOrder).ToListAsync(ct);
        var qs = await db.Set<ExaminationQuestion>().AsNoTracking().Include(q => q.Question).ThenInclude(q => q.Chapter).Where(q => q.ExaminationId == id).OrderBy(q => q.OrderNo).ToListAsync(ct);
        return subjects.Select(s =>
        {
            var mine = qs.Where(q => q.ExaminationSubjectId == s.Id).ToList();
            return new DesignerSection(ToDto(s, mine.Count), mine.Select(q =>
            {
                var snap = q.SnapshotJson is { } j ? AppJson.From<QuestionSnapshot>(j) : null;
                return new DesignerQuestion(q.QuestionId, q.Question.QuestionNo, snap?.Text ?? q.Question.Text, snap?.Formula ?? q.Question.Formula, q.Question.Chapter.Name, q.Question.Difficulty, q.Question.Status, q.OrderNo, q.Question.ImagePath != null);
            }).ToList());
        }).ToList();
    }

    private IQueryable<Question> Candidates(Examination e, ExaminationSubject s) => Usable(s).Where(x => x.Language == e.Medium);
    private IQueryable<Question> Usable(ExaminationSubject s)
    {
        var q = db.Set<Question>().Where(x => x.SubjectId == s.SubjectId && x.Status == QuestionStatus.Available);
        return s.ChapterIds.Count > 0 ? q.Where(x => s.ChapterIds.Contains(x.ChapterId)) : q;
    }
    private async Task<(Examination, ExaminationSubject)> SectionAsync(Guid id, Guid sectionId, CancellationToken ct)
    {
        await RequireAccessAsync(id, ct);
        var e = await db.Set<Examination>().GetAsync(id, ct);
        var s = await db.Set<ExaminationSubject>().FirstOrDefaultAsync(x => x.Id == sectionId && x.ExaminationId == id, ct) ?? throw new NotFoundException("Section");
        return (e, s);
    }
    public async Task<PagedResult<DesignerQuestion>> CandidatesAsync(Guid id, Guid sectionId, PageRequest r, CancellationToken ct)
    {
        var (e, s) = await SectionAsync(id, sectionId, ct);
        var rows = Candidates(e, s).AsNoTracking().Where(q => !db.Set<ExaminationQuestion>().Any(x => x.ExaminationId == id && x.QuestionId == q.Id));
        if (r.Filters.Remove("chapterId", out var ch) && Guid.TryParse(ch, out var chId)) rows = rows.Where(q => q.ChapterId == chId);
        if (r.Filters.Remove("difficulty", out var d) && Enum.TryParse<Difficulty>(d, true, out var dv)) rows = rows.Where(q => q.Difficulty == dv);
        if (!string.IsNullOrWhiteSpace(r.Search)) { var t = r.Search.Trim().ToLower(); rows = rows.Where(q => q.Text.ToLower().Contains(t) || q.QuestionNo.ToLower().Contains(t)); }
        var total = await rows.CountAsync(ct);
        int size = Math.Clamp(r.PageSize, 1, 100), page = Math.Max(1, r.Page);
        var items = await rows.OrderBy(q => q.QuestionNo).Skip((page - 1) * size).Take(size).Select(q => new DesignerQuestion(q.Id, q.QuestionNo, q.Text, q.Formula, q.Chapter.Name, q.Difficulty, q.Status, 0, q.ImagePath != null)).ToListAsync(ct);
        return new(items, total, page, size);
    }

    /// <summary>Saves the chosen questions of one section in the given order.</summary>
    public async Task SaveSectionAsync(Guid id, SectionQuestionsInput i, CancellationToken ct)
    {
        var (e, s) = await SectionAsync(id, i.ExaminationSubjectId, ct);
        RequireStatus(e, "changed", ExamStatus.Draft);
        var ids = i.QuestionIds;
        if (ids.Distinct().Count() != ids.Count) throw new BusinessException("A question is listed twice.");
        if (ids.Count > s.QuestionCount) throw new BusinessException($"This section takes {s.QuestionCount} questions; {ids.Count} were chosen.");
        var existing = await db.Set<ExaminationQuestion>().Where(q => q.ExaminationSubjectId == s.Id).ToListAsync(ct);
        var fresh = ids.Except(existing.Select(x => x.QuestionId)).ToList();
        if (await Candidates(e, s).CountAsync(q => fresh.Contains(q.Id), ct) != fresh.Count) throw new BusinessException("Choose only available questions of this subject, medium and chapters.");
        db.Set<ExaminationQuestion>().RemoveRange(existing.Where(x => !ids.Contains(x.QuestionId)));
        for (var n = 0; n < ids.Count; n++)
        {
            var row = existing.FirstOrDefault(x => x.QuestionId == ids[n]);
            if (row is null) db.Set<ExaminationQuestion>().Add(new() { ExaminationId = id, ExaminationSubjectId = s.Id, QuestionId = ids[n], OrderNo = n + 1 });
            else row.OrderNo = n + 1;
        }
        await db.SaveChangesAsync(ct);
    }

    /// <summary>Fills empty places from the question bank, following the difficulty percentages.</summary>
    public Task<List<string>> AutoFillAsync(Guid id, bool replace, CancellationToken ct) => RandomFillAsync(id, new() { Replace = replace }, ct);

    public async Task<List<FillStock>> FillStockAsync(Guid id, CancellationToken ct)
    {
        await RequireAccessAsync(id, ct);
        var secs = await db.Set<ExaminationSubject>().AsNoTracking().Include(s => s.Subject).Where(s => s.ExaminationId == id).OrderBy(s => s.SortOrder).ToListAsync(ct);
        var list = new List<FillStock>();
        foreach (var s in secs)
        {
            var n = await Usable(s).GroupBy(q => new { q.Language, q.Difficulty }).Select(g => new { g.Key.Language, g.Key.Difficulty, N = g.Count() }).ToListAsync(ct);
            int Of(Language l, Difficulty d) => n.FirstOrDefault(x => x.Language == l && x.Difficulty == d)?.N ?? 0;
            list.Add(new(s.Id, s.Subject.Name, s.QuestionCount, await db.Set<ExaminationQuestion>().CountAsync(q => q.ExaminationSubjectId == s.Id, ct), Enum.GetValues<Language>().Select(l => new FillCount(l, Of(l, Difficulty.Easy), Of(l, Difficulty.Medium), Of(l, Difficulty.Hard), n.Where(x => x.Language == l).Sum(x => x.N))).ToList()));
        }
        return list;
    }

    /// <summary>Picks random approved questions. Unapproved questions are never used.</summary>
    public async Task<List<string>> RandomFillAsync(Guid id, RandomFillInput i, CancellationToken ct)
    {
        await RequireAccessAsync(id, ct);
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        var e = await db.Set<Examination>().Include(x => x.Subjects).ThenInclude(s => s.Subject).GetAsync(id, ct);
        RequireStatus(e, "changed", ExamStatus.Draft);
        var replace = i.Replace;
        if (i.SectionId is { } sec && e.Subjects.All(s => s.Id != sec)) throw new NotFoundException("Section");
        if (i.Medium is { } lang && lang != e.Medium)
        {
            if (i.SectionId is not null) throw new BusinessException("The language belongs to the whole paper. Fill all subjects to change it.");
            if (!replace && await db.Set<ExaminationQuestion>().AnyAsync(q => q.ExaminationId == id, ct)) throw new BusinessException($"The paper already holds {e.Medium} questions. Choose to replace all questions to change the language.");
            e.Medium = lang;
        }
        if (i.EasyPercent is { } ep) { e.EasyPercent = ep; e.MediumPercent = i.MediumPercent!.Value; e.HardPercent = i.HardPercent!.Value; }
        if (replace)
        {
            db.Set<ExaminationQuestion>().RemoveRange(await db.Set<ExaminationQuestion>().Where(q => q.ExaminationId == id && (i.SectionId == null || q.ExaminationSubjectId == i.SectionId)).ToListAsync(ct));
            await db.SaveChangesAsync(ct);
        }
        var warnings = new List<string>();
        var rng = new SeededRandom(BitConverter.ToInt64(RandomNumberGenerator.GetBytes(8)));
        foreach (var s in e.Subjects.Where(s => i.SectionId == null || s.Id == i.SectionId).OrderBy(s => s.SortOrder))
        {
            var current = await db.Set<ExaminationQuestion>().Include(q => q.Question).Where(q => q.ExaminationSubjectId == s.Id).OrderBy(q => q.OrderNo).ToListAsync(ct);
            var taken = current.Select(c => c.QuestionId).ToHashSet();
            var pool = (await Candidates(e, s).Select(q => new { q.Id, q.Difficulty }).ToListAsync(ct)).Where(q => !taken.Contains(q.Id)).OrderBy(q => q.Id).ToArray();
            rng.Shuffle(pool);
            var need = s.QuestionCount - current.Count;
            int easy = (int)Math.Round(s.QuestionCount * e.EasyPercent / 100m), hard = (int)Math.Round(s.QuestionCount * e.HardPercent / 100m), medium = s.QuestionCount - easy - hard;
            var chosen = new List<Guid>();
            foreach (var (d, target) in new[] { (Difficulty.Easy, easy), (Difficulty.Medium, medium), (Difficulty.Hard, hard) })
            {
                var want = Math.Max(0, target - current.Count(c => c.Question.Difficulty == d));
                var got = pool.Where(p => p.Difficulty == d).Take(Math.Min(want, need - chosen.Count)).Select(p => p.Id).ToList();
                if (got.Count < want && need > chosen.Count + got.Count) warnings.Add($"{s.Subject.Name}: only {got.Count} of {want} {d} questions were found; other difficulties filled the gap.");
                chosen.AddRange(got);
            }
            chosen.AddRange(pool.Select(p => p.Id).Except(chosen).Take(Math.Max(0, need - chosen.Count)).ToList());
            if (chosen.Count < need) warnings.Add($"{s.Subject.Name}: the question bank is short by {need - chosen.Count} question(s).");
            var order = current.Count;
            foreach (var qid in chosen) db.Set<ExaminationQuestion>().Add(new() { ExaminationId = id, ExaminationSubjectId = s.Id, QuestionId = qid, OrderNo = ++order });
        }
        audit.Log("RandomFill", "Examination", id, $"{e.Code}: random questions filled ({e.Medium}{(replace ? ", replaced" : "")})");
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return warnings;
    }

    // ---------- approval ----------
    public async Task SubmitAsync(Guid id, CancellationToken ct)
    {
        await RequireAccessAsync(id, ct);
        var e = await db.Set<Examination>().GetAsync(id, ct);
        RequireStatus(e, "submitted", ExamStatus.Draft);
        await RequireCompleteAsync(e, ct);
        e.Status = ExamStatus.Submitted;
        await notifier.NotifyPermissionAsync(Perms.ExamsApprove, "Paper waiting for approval", $"{e.Code} {e.Name}", $"/exams/{id}", ct);
        await db.SaveChangesAsync(ct);
    }
    private async Task RequireCompleteAsync(Examination e, CancellationToken ct)
    {
        var secs = await db.Set<ExaminationSubject>().Include(s => s.Subject).Where(s => s.ExaminationId == e.Id).ToListAsync(ct);
        foreach (var s in secs)
        {
            var n = await db.Set<ExaminationQuestion>().CountAsync(q => q.ExaminationSubjectId == s.Id, ct);
            if (n != s.QuestionCount) throw new BusinessException($"{s.Subject.Name} needs {s.QuestionCount} questions but has {n}.");
        }
        var bad = await db.Set<ExaminationQuestion>().Where(q => q.ExaminationId == e.Id && q.Question.Status != QuestionStatus.Available).Select(q => q.Question.QuestionNo).FirstOrDefaultAsync(ct);
        if (bad is not null) throw new BusinessException($"Question {bad} is no longer available. Replace it.");
    }
    public async Task ApproveAsync(Guid id, CancellationToken ct)
    {
        await RequireAccessAsync(id, ct);
        var e = await db.Set<Examination>().GetAsync(id, ct);
        RequireStatus(e, "approved", ExamStatus.Submitted);
        await RequireCompleteAsync(e, ct);
        e.Status = ExamStatus.Approved; e.ApprovedAt = DateTime.UtcNow; e.ApprovedBy = me.UserId;
        audit.Log("Approve", "Examination", id, $"Paper {e.Code} approved");
        await db.SaveChangesAsync(ct);
    }
    public async Task ReopenAsync(Guid id, string? reason, CancellationToken ct)
    {
        await RequireAccessAsync(id, ct);
        if (string.IsNullOrWhiteSpace(reason)) throw new FieldErrorException("reason", "Give a reason.");
        var e = await db.Set<Examination>().GetAsync(id, ct);
        RequireStatus(e, "sent back to draft", ExamStatus.Submitted, ExamStatus.Approved);
        e.Status = ExamStatus.Draft; e.ApprovedAt = null; e.ApprovedBy = null;
        audit.Log("Reopen", "Examination", id, $"{e.Code} sent back to draft: {reason}");
        if (e.CreatedBy is { } by) await notifier.NotifyUserAsync(by, "Paper sent back", $"{e.Code}: {reason}", $"/exams/{id}", ct);
        await db.SaveChangesAsync(ct);
    }
    public async Task CancelAsync(Guid id, string? reason, CancellationToken ct)
    {
        await RequireAccessAsync(id, ct);
        if (string.IsNullOrWhiteSpace(reason)) throw new FieldErrorException("reason", "Give a reason.");
        var e = await db.Set<Examination>().GetAsync(id, ct);
        if (e.Status is ExamStatus.Evaluated or ExamStatus.Verified or ExamStatus.Published or ExamStatus.Cancelled) throw new BusinessException($"This examination is {e.Status}, so it cannot be cancelled.");
        e.Status = ExamStatus.Cancelled;
        audit.Log("Cancel", "Examination", id, $"{e.Code} cancelled: {reason}");
        await db.SaveChangesAsync(ct);
    }

    /// <summary>Freezes the questions, then builds every paper set with its own answer key.</summary>
    public async Task GenerateSetsAsync(Guid id, string? reason, CancellationToken ct)
    {
        await RequireAccessAsync(id, ct);
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        var e = await db.Set<Examination>().GetAsync(id, ct);
        RequireStatus(e, "given paper sets", ExamStatus.Approved, ExamStatus.Locked);
        var regenerate = e.Status == ExamStatus.Locked;
        if (e.PrintedAt is not null) throw new BusinessException("The papers are already printed, so the sets can no longer change.");
        if (await db.Set<OmrSheet>().AnyAsync(s => s.ExaminationId == id && s.PaperSetId != null && s.Status != SheetStatus.Void, ct)) throw new BusinessException("OMR sheets are already assigned to these sets, so they can no longer change.");
        if (regenerate && string.IsNullOrWhiteSpace(reason)) throw new FieldErrorException("reason", "Give a reason for generating the sets again.");
        var qs = await db.Set<ExaminationQuestion>().Include(q => q.ExaminationSubject).Where(q => q.ExaminationId == id).ToListAsync(ct);
        if (!regenerate)
        {
            await RequireCompleteAsync(e, ct);
            var full = await db.Set<Question>().AsNoTracking().Include(q => q.Options).Include(q => q.Chapter).Where(q => qs.Select(x => x.QuestionId).Contains(q.Id)).ToDictionaryAsync(q => q.Id, ct);
            foreach (var q in qs)
            {
                var f = full[q.QuestionId];
                q.SnapshotJson = AppJson.To(new QuestionSnapshot(f.Id, f.QuestionNo, f.Text, f.Formula, f.ImagePath, f.Options.OrderBy(o => o.Label).Select(o => new OptionSnapshot(o.Label, o.Text, o.ImagePath)).ToList(), f.CorrectOption, f.Explanation, f.ChapterId, f.Chapter.Name));
            }
        }
        var snaps = qs.ToDictionary(q => q.Id, q => AppJson.From<QuestionSnapshot>(q.SnapshotJson!));
        var version = (await db.Set<PaperSet>().Where(p => p.ExaminationId == id).MaxAsync(p => (int?)p.Version, ct) ?? 0) + 1;
        foreach (var old in await db.Set<PaperSet>().Where(p => p.ExaminationId == id && p.IsActive).ToListAsync(ct))
        {
            old.IsActive = false;
            foreach (var k in await db.Set<AnswerKey>().Where(k => k.PaperSetId == old.Id && k.Status != AnswerKeyStatus.Superseded).ToListAsync(ct)) k.Status = AnswerKeyStatus.Superseded;
        }
        var source = qs.Select(q => new SourceQuestion(q.Id, q.QuestionId, q.ExaminationSubjectId, q.ExaminationSubject.SortOrder, q.OrderNo, snaps[q.Id].Options.Select(o => o.Label).ToArray())).ToList();
        for (var n = 0; n < e.NumberOfSets; n++)
        {
            var code = PaperSetGenerator.SetCode(n);
            var seed = BitConverter.ToInt64(RandomNumberGenerator.GetBytes(8));
            // Set A keeps the approved order. Later sets are shuffled.
            var gen = PaperSetGenerator.Generate(source, seed, e.ShuffleQuestions && n > 0, e.ShuffleOptions && n > 0);
            var set = new PaperSet { ExaminationId = id, SetCode = code, Version = version, Seed = seed, PaperCode = $"{e.Code}-{code}{version}" };
            set.Questions = gen.Select(g => new PaperSetQuestion { PaperSetId = set.Id, ExaminationQuestionId = g.Source.ExaminationQuestionId, OriginalQuestionId = g.Source.QuestionId, ExaminationSubjectId = g.Source.SectionId, Position = g.Position, Options = g.Options.Select(o => new PaperSetOptionMapping { DisplayLabel = o.DisplayLabel, OriginalLabel = o.OriginalLabel }).ToList() }).ToList();
            set.ContentHash = HashOf(set);
            var key = new AnswerKey { ExaminationId = id, PaperSetId = set.Id, Version = 1, Status = AnswerKeyStatus.PendingApproval, Reason = "First key, made with the paper set" };
            key.Entries = gen.Zip(set.Questions, (g, sq) => new AnswerKeyEntry { PaperSetQuestionId = sq.Id, OriginalQuestionId = g.Source.QuestionId, Position = g.Position, CorrectOptions = g.ToDisplay(snaps[g.Source.ExaminationQuestionId].CorrectOption) }).ToList();
            db.Set<PaperSet>().Add(set); db.Set<AnswerKey>().Add(key);
        }
        e.Status = ExamStatus.Locked; e.LockedAt ??= DateTime.UtcNow;
        audit.Log("GenerateSets", "Examination", id, $"{e.NumberOfSets} paper sets (version {version}) generated for {e.Code}{(regenerate ? ": " + reason : "")}");
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
    }
    private static string HashOf(PaperSet s) => PaperSetGenerator.Hash(s.Questions.Select(q => (q.Position, q.OriginalQuestionId, q.Options.Select(o => (o.DisplayLabel, o.OriginalLabel)))));

    /// <summary>Recomputes every stored fingerprint, to prove that no set changed after it was made.</summary>
    public async Task<Dictionary<string, bool>> VerifySetsAsync(Guid id, CancellationToken ct)
    {
        await RequireAccessAsync(id, ct);
        var sets = await db.Set<PaperSet>().AsNoTracking().AsSplitQuery().Include(s => s.Questions).ThenInclude(q => q.Options).Where(s => s.ExaminationId == id && s.IsActive).ToListAsync(ct);
        return sets.OrderBy(s => s.SetCode).ToDictionary(s => s.SetCode, s => HashOf(s) == s.ContentHash);
    }

    public async Task<List<SetQuestionDto>> SetQuestionsAsync(Guid id, Guid setId, CancellationToken ct)
    {
        await RequireAccessAsync(id, ct);
        var rows = await db.Set<PaperSetQuestion>().AsNoTracking().Include(q => q.Options).Include(q => q.ExaminationQuestion).ThenInclude(q => q.ExaminationSubject).ThenInclude(s => s.Subject)
            .Where(q => q.PaperSetId == setId && q.ExaminationQuestion.ExaminationId == id).OrderBy(q => q.Position).ToListAsync(ct);
        return rows.Select(q =>
        {
            var s = AppJson.From<QuestionSnapshot>(q.ExaminationQuestion.SnapshotJson!);
            return new SetQuestionDto(q.Position, q.OriginalQuestionId, s.QuestionNo, s.Text, q.ExaminationQuestion.ExaminationSubject.Subject.Name, q.Options.OrderBy(o => o.DisplayLabel).Select(o => $"{o.DisplayLabel}←{o.OriginalLabel}").ToList());
        }).ToList();
    }

    // ---------- answer keys ----------
    public async Task<List<KeySetDto>> KeysAsync(Guid id, int? version, CancellationToken ct)
    {
        await RequireAccessAsync(id, ct);
        var keys = await db.Set<AnswerKey>().AsNoTracking().AsSplitQuery().Include(k => k.PaperSet).Include(k => k.Entries).Where(k => k.ExaminationId == id && k.PaperSet.IsActive).ToListAsync(ct);
        if (keys.Count == 0) return [];
        var v = version ?? keys.Max(k => k.Version);
        var maps = await db.Set<PaperSetQuestion>().AsNoTracking().Include(q => q.Options).Include(q => q.ExaminationQuestion).ThenInclude(q => q.ExaminationSubject).ThenInclude(s => s.Subject).Where(q => q.ExaminationQuestion.ExaminationId == id).ToDictionaryAsync(q => q.Id, ct);
        return keys.Where(k => k.Version == v).OrderBy(k => k.PaperSet.SetCode).Select(k => new KeySetDto(k.PaperSetId, k.PaperSet.SetCode, k.Version, k.Status, k.Entries.OrderBy(x => x.Position).Select(x =>
        {
            var m = maps[x.PaperSetQuestionId];
            var orig = new string(x.CorrectOptions.Select(c => m.Options.First(o => o.DisplayLabel == c.ToString()).OriginalLabel[0]).Order().ToArray());
            return new KeyLineDto(x.Position, x.OriginalQuestionId, AppJson.From<QuestionSnapshot>(m.ExaminationQuestion.SnapshotJson!).QuestionNo, x.CorrectOptions, orig, x.Disposition, m.ExaminationQuestion.ExaminationSubject.Subject.Name);
        }).ToList())).ToList();
    }

    public async Task ApproveKeysAsync(Guid id, int version, CancellationToken ct)
    {
        await RequireAccessAsync(id, ct);
        var keys = await db.Set<AnswerKey>().Include(k => k.PaperSet).Where(k => k.ExaminationId == id && k.PaperSet.IsActive).ToListAsync(ct);
        var mine = keys.Where(k => k.Version == version && k.Status == AnswerKeyStatus.PendingApproval).ToList();
        if (mine.Count == 0) throw new BusinessException("There is no key of this version waiting for approval.");
        foreach (var k in keys.Where(k => k.Version < version && k.Status == AnswerKeyStatus.Approved)) k.Status = AnswerKeyStatus.Superseded;
        foreach (var k in mine) { k.Status = AnswerKeyStatus.Approved; k.ApprovedAt = DateTime.UtcNow; k.ApprovedBy = me.UserId; }
        audit.Log("ApproveKey", "AnswerKey", id, $"Answer key version {version} approved");
        if (version > 1) await notifier.NotifyPermissionAsync(Perms.ResultsEvaluate, "Re-evaluation needed", "An answer key was revised. Run the evaluation again.", $"/exams/{id}", ct);
        await db.SaveChangesAsync(ct);
    }
    public async Task RejectKeysAsync(Guid id, int version, string? reason, CancellationToken ct)
    {
        await RequireAccessAsync(id, ct);
        if (string.IsNullOrWhiteSpace(reason)) throw new FieldErrorException("reason", "Give a reason.");
        if (version == 1) throw new BusinessException("The first key comes from the questions. Correct it with a revision instead.");
        var mine = await db.Set<AnswerKey>().Where(k => k.ExaminationId == id && k.Version == version && k.Status == AnswerKeyStatus.PendingApproval).ToListAsync(ct);
        if (mine.Count == 0) throw new BusinessException("There is no key of this version waiting for approval.");
        foreach (var k in mine) { k.Status = AnswerKeyStatus.Rejected; k.Reason += $" — rejected: {reason}"; }
        audit.Log("RejectKey", "AnswerKey", id, $"Answer key version {version} rejected: {reason}");
        await db.SaveChangesAsync(ct);
    }

    /// <summary>Creates a new key version for every set. The change is given in original option letters and translated for each set.</summary>
    public async Task<int> ReviseKeysAsync(Guid id, KeyRevisionInput i, CancellationToken ct)
    {
        await RequireAccessAsync(id, ct);
        var e = await db.Set<Examination>().GetAsync(id, ct);
        if (e.LockedAt is null || e.Status == ExamStatus.Cancelled) throw new BusinessException("This examination has no paper sets to revise.");
        var keys = await db.Set<AnswerKey>().AsNoTracking().AsSplitQuery().Include(k => k.Entries).Where(k => k.ExaminationId == id && k.PaperSet.IsActive).ToListAsync(ct);
        if (keys.Any(k => k.Version > 1 && k.Status == AnswerKeyStatus.PendingApproval)) throw new BusinessException("Another revision is already waiting for approval.");
        var baseKeys = keys.Where(k => k.Status is AnswerKeyStatus.Approved or AnswerKeyStatus.PendingApproval).ToList();
        if (baseKeys.Count == 0) throw new BusinessException("There is no key to revise.");
        var maps = await db.Set<PaperSetOptionMapping>().AsNoTracking().Where(m => db.Set<PaperSetQuestion>().Any(q => q.Id == m.PaperSetQuestionId && q.ExaminationQuestion.ExaminationId == id)).ToListAsync(ct);
        var byQ = maps.ToLookup(m => m.PaperSetQuestionId);
        var changes = i.Changes.ToDictionary(c => c.QuestionId);
        if (changes.Keys.Except(baseKeys[0].Entries.Select(x => x.OriginalQuestionId)).Any()) throw new FieldErrorException("changes", "A question in the list is not part of this paper.");
        var version = keys.Max(k => k.Version) + 1;
        foreach (var b in baseKeys.Where(k => k.Status == AnswerKeyStatus.PendingApproval)) { var t = await db.Set<AnswerKey>().GetAsync(b.Id, ct); t.Status = AnswerKeyStatus.Superseded; }
        foreach (var b in baseKeys)
        {
            var key = new AnswerKey { ExaminationId = id, PaperSetId = b.PaperSetId, Version = version, Status = AnswerKeyStatus.PendingApproval, Reason = i.Reason };
            key.Entries = b.Entries.Select(x =>
            {
                var n = new AnswerKeyEntry { PaperSetQuestionId = x.PaperSetQuestionId, OriginalQuestionId = x.OriginalQuestionId, Position = x.Position, CorrectOptions = x.CorrectOptions, Disposition = x.Disposition };
                if (changes.TryGetValue(x.OriginalQuestionId, out var c))
                {
                    n.Disposition = c.Disposition;
                    if (c.Disposition == KeyDisposition.Normal) n.CorrectOptions = new string(c.CorrectOptions.Distinct().Select(o => byQ[x.PaperSetQuestionId].First(m => m.OriginalLabel == o.ToString()).DisplayLabel[0]).Order().ToArray());
                }
                return n;
            }).ToList();
            db.Set<AnswerKey>().Add(key);
        }
        audit.Log("ReviseKey", "AnswerKey", id, $"Answer key version {version} requested for {e.Code}: {i.Reason}", i.Changes);
        await notifier.NotifyPermissionAsync(Perms.KeysApprove, "Answer key revision", $"{e.Code}: {i.Reason}", $"/exams/{id}", ct);
        await db.SaveChangesAsync(ct);
        return version;
    }
}
