using BMPatel.Application.Common;
using BMPatel.Domain.Entities;
using BMPatel.Domain.Services;
using Microsoft.EntityFrameworkCore;

namespace BMPatel.Application.Documents;

// Frozen copy of a question, stored when a paper is locked.
public record OptionSnapshot(string Label, string Text, string? ImagePath);
public record QuestionSnapshot(Guid QuestionId, string QuestionNo, string Text, string? Formula, string? ImagePath, List<OptionSnapshot> Options, string CorrectOption, string? Explanation, Guid ChapterId, string ChapterName);

public record SchoolInfo(string Name, string SubName, string Address, string Tagline);
public record PaperQuestion(int No, string Text, string? Formula, string? ImagePath, List<OptionSnapshot> Options, string Correct, string? Explanation, string QuestionNo);
public record PaperSection(string Title, string MarksNote, List<PaperQuestion> Questions);
public record PaperDoc(SchoolInfo School, string ExamName, string AcademicYear, string ClassName, string Subjects, string SetCode, int DurationMinutes, decimal TotalMarks, int TotalQuestions, string ExamDate, string PaperCode, string[] Instructions, Language Medium, List<PaperSection> Sections);
public enum PaperKind { Question, AnswerKey, Solution }

public record OmrSheetDoc(string SheetNo, string ExamCode, string ExamName, string Subjects, string ExamDate, string? StudentName, string? RollNumber, string? ClassDivision, string? SetCode);

public record ScoreSubject(string Name, int Correct, int Incorrect, int Unanswered, int Multiple, decimal Marks, decimal MaxMarks);
public record ScoreChapter(string Subject, string Chapter, int Total, int Correct, int Incorrect, int Unanswered);
public record ScoreDoc(SchoolInfo School, string ExamName, string ExamDate, string StudentName, string RollNumber, string ClassDivision, string? Batch, string SetCode, decimal Total, decimal Max, decimal Percentage, int Rank, int OutOf, int? BatchRank, int ClassRank, int Correct, int Incorrect, int Unanswered, int Multiple, List<ScoreSubject> Subjects, List<ScoreChapter> Chapters, int RunNo, string PublishedOn);

public interface IPdfService
{
    byte[] Paper(PaperDoc doc, PaperKind kind);
    byte[] OmrSheets(SchoolInfo school, OmrLayout layout, int templateVersion, IReadOnlyList<OmrSheetDoc> sheets);
    byte[] Scorecard(ScoreDoc doc);
    byte[] Scorecards(IReadOnlyList<ScoreDoc> docs);
    byte[] Table(SchoolInfo school, string title, string subtitle, IReadOnlyList<string> headers, IReadOnlyList<IReadOnlyList<string>> rows);
}

public interface ISettings
{
    Task<string> GetAsync(string key, CancellationToken ct = default);
    Task<SchoolInfo> SchoolAsync(CancellationToken ct = default);
}

public class SettingsService(IAppDbContext db) : ISettings
{
    /// <summary>Key, default value, group, label, data type.</summary>
    public static readonly (string Key, string Value, string Group, string Label, string Type)[] Defaults =
    [
        ("school.name", "Shree B.M. Patel School", "School", "School name", "string"),
        ("school.subname", "Science Department", "School", "Line below the school name", "string"),
        ("school.address", "Rajkot-Jamnagar State Highway, Vankiya, Ta. Dhrol, Dist. Jamnagar", "School", "Address", "string"),
        ("school.tagline", "Smart Examination. Accurate Evaluation. Better Results.", "School", "Tagline", "string"),
        ("paper.instructions", "Each question has four options. Only one is correct.\nDarken one bubble fully with a blue or black ball pen.\nCheck that the paper set on this booklet matches the set on your OMR sheet.\nDo not fold or make stray marks on the OMR sheet.", "Papers", "Default paper instructions (one per line)", "text"),
        ("paper.instructions.gu", "દરેક પ્રશ્નના ચાર વિકલ્પો છે. તેમાંથી માત્ર એક જ સાચો છે.\nવાદળી અથવા કાળી બોલપેનથી એક જ વર્તુળ પૂરેપૂરું ભરો.\nપ્રશ્નપત્રનો સેટ અને OMR શીટનો સેટ સરખો છે કે નહીં તે તપાસો.\nOMR શીટને વાળશો નહીં કે તેના પર અન્ય નિશાની કરશો નહીં.", "Papers", "Instructions on Gujarati papers", "text"),
        ("paper.instructions.hi", "प्रत्येक प्रश्न के चार विकल्प हैं। केवल एक सही है।\nनीले या काले बॉल पेन से एक ही गोला पूरा भरें।\nजाँच लें कि प्रश्नपत्र का सेट और OMR शीट का सेट एक ही है।\nOMR शीट को मोड़ें नहीं और उस पर कोई अन्य निशान न बनाएँ।", "Papers", "Instructions on Hindi papers", "text"),
        ("review.requireApproval", "true", "Scanning", "Manual corrections need a second person to approve them", "bool"),
        ("review.sendMultipleMarks", "false", "Scanning", "Send sheets with double-marked questions to manual review", "bool"),
        ("scan.maxFileMb", "100", "Scanning", "Largest scan file, in MB", "int"),
        ("results.showAnswers", "true", "Results", "Students can see right and wrong answers after publishing", "bool"),
    ];
    private Dictionary<string, string>? _cache;
    public async Task<string> GetAsync(string key, CancellationToken ct = default)
    {
        _cache ??= await db.Set<ApplicationSetting>().AsNoTracking().ToDictionaryAsync(s => s.Key, s => s.Value, ct);
        return _cache.TryGetValue(key, out var v) ? v : Defaults.FirstOrDefault(d => d.Key == key).Value ?? "";
    }
    public async Task<SchoolInfo> SchoolAsync(CancellationToken ct = default) =>
        new(await GetAsync("school.name", ct), await GetAsync("school.subname", ct), await GetAsync("school.address", ct), await GetAsync("school.tagline", ct));
}
