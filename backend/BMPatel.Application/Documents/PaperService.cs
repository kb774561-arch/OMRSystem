using System.IO.Compression;
using BMPatel.Application.Common;
using BMPatel.Application.Exams;
using BMPatel.Domain.Entities;
using BMPatel.Domain.Security;
using Microsoft.EntityFrameworkCore;

namespace BMPatel.Application.Documents;

public class PaperService(IAppDbContext db, ICurrentUser me, IPdfService pdf, ISettings settings, IAuditService audit, ExamService exams)
{
    private async Task<List<PaperDoc>> DocsAsync(Guid examId, Guid? setId, bool withAnswers, CancellationToken ct)
    {
        await exams.RequireAccessAsync(examId, ct);
        var e = await db.Set<Examination>().AsNoTracking().AsSplitQuery().Include(x => x.AcademicYear).Include(x => x.Class).Include(x => x.Subjects).ThenInclude(s => s.Subject).GetAsync(examId, ct);
        if (e.LockedAt is null) throw new BusinessException("Generate the paper sets first.");
        var sets = await db.Set<PaperSet>().AsNoTracking().AsSplitQuery().Include(p => p.Questions).ThenInclude(q => q.Options).Where(p => p.ExaminationId == examId && (setId == null ? p.IsActive : p.Id == setId)).OrderBy(p => p.SetCode).ToListAsync(ct);
        if (sets.Count == 0) throw new NotFoundException("Paper set");
        var snaps = (await db.Set<ExaminationQuestion>().AsNoTracking().Where(q => q.ExaminationId == examId).ToListAsync(ct)).ToDictionary(q => q.Id, q => AppJson.From<QuestionSnapshot>(q.SnapshotJson!));
        var school = await settings.SchoolAsync(ct);
        var ins = (string.IsNullOrWhiteSpace(e.Instructions) ? await settings.GetAsync(e.Medium switch { Language.Gujarati => "paper.instructions.gu", Language.Hindi => "paper.instructions.hi", _ => "paper.instructions" }, ct) : e.Instructions).Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var docs = new List<PaperDoc>();
        foreach (var s in sets)
        {
            var key = withAnswers ? await db.Set<AnswerKey>().AsNoTracking().Include(k => k.Entries).Where(k => k.PaperSetId == s.Id && k.Status != AnswerKeyStatus.Rejected).OrderByDescending(k => k.Status == AnswerKeyStatus.Approved).ThenByDescending(k => k.Version).FirstOrDefaultAsync(ct) : null;
            var answers = key?.Entries.ToDictionary(x => x.Position, x => x.Disposition switch { KeyDisposition.Bonus => "Bonus", KeyDisposition.Cancelled => "Cancelled", _ => string.Join(" or ", x.CorrectOptions.ToCharArray()) });
            var sections = e.Subjects.OrderBy(x => x.SortOrder).Select(sub => new PaperSection(NameIn(sub.Subject, e.Medium), $"{sub.QuestionCount} questions · +{sub.PositiveMarks:0.##} right · {(sub.NegativeMarks > 0 ? $"−{sub.NegativeMarks:0.##}" : "0")} wrong",
                s.Questions.Where(q => q.ExaminationSubjectId == sub.Id).OrderBy(q => q.Position).Select(q =>
                {
                    var n = snaps[q.ExaminationQuestionId];
                    var opts = q.Options.OrderBy(o => o.DisplayLabel).Select(o => { var src = n.Options.First(x => x.Label == o.OriginalLabel); return new OptionSnapshot(o.DisplayLabel, src.Text, src.ImagePath); }).ToList();
                    return new PaperQuestion(q.Position, n.Text, n.Formula, n.ImagePath, opts, answers?.GetValueOrDefault(q.Position) ?? "", withAnswers ? n.Explanation : null, n.QuestionNo);
                }).ToList())).ToList();
            docs.Add(new(school, e.Name, e.AcademicYear.Name, e.Class.Name, string.Join(", ", e.Subjects.OrderBy(x => x.SortOrder).Select(x => NameIn(x.Subject, e.Medium))), s.SetCode, e.DurationMinutes, e.TotalMarks, e.TotalQuestions, e.ExamDate.ToString("dd-MM-yyyy"), s.PaperCode, ins, e.Medium, sections));
        }
        return docs;
    }
    private static string NameIn(Subject s, Language l) => (l switch { Language.Gujarati => s.NameGu, Language.Hindi => s.NameHi, _ => null }) is { Length: > 0 } n ? n : s.Name;
    private void RequireFor(PaperKind kind)
    {
        // Helper staff can print question papers, but never answers.
        if (kind == PaperKind.Question ? !me.Has(Perms.PapersPrint) && !me.Has(Perms.ExamsCreate) && !me.Has(Perms.ExamsApprove) : !me.Has(Perms.KeysView)) throw new ForbiddenException();
    }
    public async Task<(byte[] Bytes, string Name)> PdfAsync(Guid examId, Guid setId, PaperKind kind, CancellationToken ct)
    {
        RequireFor(kind);
        var d = (await DocsAsync(examId, setId, kind != PaperKind.Question, ct))[0];
        return (pdf.Paper(d, kind), $"{d.PaperCode}-{kind}.pdf");
    }
    /// <summary>A zip with one PDF per set. With answers only for people who may see them.</summary>
    public async Task<byte[]> PackageAsync(Guid examId, bool includeAnswers, CancellationToken ct)
    {
        RequireFor(PaperKind.Question);
        if (includeAnswers) RequireFor(PaperKind.AnswerKey);
        var docs = await DocsAsync(examId, null, includeAnswers, ct);
        using var ms = new MemoryStream();
        using (var zip = new ZipArchive(ms, ZipArchiveMode.Create, true))
            foreach (var d in docs)
            {
                foreach (var k in includeAnswers ? new[] { PaperKind.Question, PaperKind.AnswerKey, PaperKind.Solution } : [PaperKind.Question])
                {
                    await using var s = zip.CreateEntry($"{k}/{d.PaperCode}-{k}.pdf").Open();
                    await s.WriteAsync(pdf.Paper(d, k), ct);
                }
            }
        return ms.ToArray();
    }
    /// <summary>After this, the sets can no longer be generated again.</summary>
    public async Task MarkPrintedAsync(Guid examId, CancellationToken ct)
    {
        await exams.RequireAccessAsync(examId, ct);
        var e = await db.Set<Examination>().Include(x => x.PaperSets).GetAsync(examId, ct);
        if (e.LockedAt is null) throw new BusinessException("Generate the paper sets first.");
        e.PrintedAt ??= DateTime.UtcNow;
        foreach (var s in e.PaperSets.Where(s => s.IsActive)) s.PrintedAt ??= DateTime.UtcNow;
        audit.Log("PrintPapers", "Examination", examId, $"Question papers of {e.Code} marked as printed");
        await db.SaveChangesAsync(ct);
    }
}
