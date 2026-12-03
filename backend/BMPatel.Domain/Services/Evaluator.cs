using BMPatel.Domain.Entities;

namespace BMPatel.Domain.Services;

public record SectionRule(Guid SubjectId, decimal Positive, decimal Negative, decimal Unanswered);
public record KeyLine(int Position, Guid QuestionId, Guid SubjectId, string CorrectOptions, KeyDisposition Disposition);
public record ScoredAnswer(int Position, Guid QuestionId, Guid SubjectId, string Marked, string CorrectOptions, AnswerOutcome Outcome, decimal Marks);
public record SubjectScore(Guid SubjectId, int Correct, int Incorrect, int Unanswered, int Multiple, decimal Marks, decimal MaxMarks);
public record PaperScore(List<ScoredAnswer> Answers, List<SubjectScore> Subjects, int Correct, int Incorrect, int Unanswered, int Multiple, int Bonus, decimal Total, decimal Max, decimal Percentage);

/// <summary>Marks one answer sheet. All arithmetic uses decimal, so -0.25 stays exact.</summary>
public static class Evaluator
{
    public static PaperScore Score(IReadOnlyCollection<KeyLine> key, IReadOnlyDictionary<int, (ResponseClass Class, string Options)> responses,
        IReadOnlyDictionary<Guid, SectionRule> rules, MultipleMarkPolicy multiplePolicy)
    {
        var answers = new List<ScoredAnswer>(key.Count);
        foreach (var k in key.OrderBy(k => k.Position))
        {
            var rule = rules[k.SubjectId];
            var (cls, marked) = responses.TryGetValue(k.Position, out var r) ? r
                : throw new InvalidOperationException($"No reading is stored for question {k.Position}.");
            if (cls == ResponseClass.Ambiguous)
                throw new InvalidOperationException($"Question {k.Position} is still ambiguous and cannot be marked.");
            var (outcome, marks) = k.Disposition switch
            {
                KeyDisposition.Bonus => (AnswerOutcome.Bonus, rule.Positive),
                KeyDisposition.Cancelled => (AnswerOutcome.Cancelled, 0m),
                _ => cls switch
                {
                    ResponseClass.Blank => (AnswerOutcome.Unanswered, rule.Unanswered),
                    ResponseClass.Multiple => (AnswerOutcome.Multiple, multiplePolicy == MultipleMarkPolicy.Negative ? -Math.Abs(rule.Negative) : 0m),
                    _ when marked.Length == 1 && k.CorrectOptions.Contains(marked[0]) => (AnswerOutcome.Correct, rule.Positive),
                    _ => (AnswerOutcome.Incorrect, -Math.Abs(rule.Negative)),
                },
            };
            answers.Add(new(k.Position, k.QuestionId, k.SubjectId, marked, k.CorrectOptions, outcome, marks));
        }
        var subjects = answers.GroupBy(a => a.SubjectId).Select(g => new SubjectScore(g.Key,
            g.Count(a => a.Outcome == AnswerOutcome.Correct), g.Count(a => a.Outcome == AnswerOutcome.Incorrect),
            g.Count(a => a.Outcome == AnswerOutcome.Unanswered), g.Count(a => a.Outcome == AnswerOutcome.Multiple),
            g.Sum(a => a.Marks), rules[g.Key].Positive * g.Count(a => a.Outcome != AnswerOutcome.Cancelled))).ToList();
        var total = answers.Sum(a => a.Marks);
        var max = subjects.Sum(s => s.MaxMarks);
        return new(answers, subjects, subjects.Sum(s => s.Correct), subjects.Sum(s => s.Incorrect), subjects.Sum(s => s.Unanswered),
            subjects.Sum(s => s.Multiple), answers.Count(a => a.Outcome == AnswerOutcome.Bonus), total, max,
            max == 0 ? 0 : Math.Round(total * 100 / max, 2, MidpointRounding.AwayFromZero));
    }

    /// <summary>Standard competition ranking: equal marks share a rank (1, 1, 3).</summary>
    public static Dictionary<TKey, int> Rank<TKey>(IEnumerable<(TKey Key, decimal Marks)> rows) where TKey : notnull
    {
        var list = rows.OrderByDescending(r => r.Marks).ToList();
        var map = new Dictionary<TKey, int>(list.Count);
        for (int i = 0, rank = 1; i < list.Count; i++)
        {
            if (i > 0 && list[i].Marks < list[i - 1].Marks) rank = i + 1;
            map[list[i].Key] = rank;
        }
        return map;
    }
}
