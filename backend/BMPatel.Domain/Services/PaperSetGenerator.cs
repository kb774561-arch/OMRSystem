using System.Security.Cryptography;
using System.Text;

namespace BMPatel.Domain.Services;

public record SourceQuestion(Guid ExaminationQuestionId, Guid QuestionId, Guid SectionId, int SectionOrder, int OrderNo, string[] OptionLabels);
public record GeneratedOption(string DisplayLabel, string OriginalLabel);
public record GeneratedQuestion(int Position, SourceQuestion Source, GeneratedOption[] Options)
{
    public string ToDisplay(string original) => Options.Single(o => o.OriginalLabel == original).DisplayLabel;
    public string ToOriginal(string display) => Options.Single(o => o.DisplayLabel == display).OriginalLabel;
}

/// <summary>Builds one shuffled paper set. The same seed always gives the same paper, so a set can be re-checked later.</summary>
public static class PaperSetGenerator
{
    public static string SetCode(int index) => index is >= 0 and < 26
        ? ((char)('A' + index)).ToString()
        : throw new ArgumentOutOfRangeException(nameof(index), "Paper sets run from A to Z.");

    public static List<GeneratedQuestion> Generate(IReadOnlyCollection<SourceQuestion> source, long seed, bool shuffleQuestions, bool shuffleOptions)
    {
        var rng = new SeededRandom(seed);
        var result = new List<GeneratedQuestion>(source.Count);
        // Questions never leave their subject section, so subject blocks stay together on the paper.
        foreach (var section in source.GroupBy(q => (q.SectionOrder, q.SectionId)).OrderBy(g => g.Key.SectionOrder))
        {
            var items = section.OrderBy(q => q.OrderNo).ToArray();
            if (shuffleQuestions) rng.Shuffle(items);
            foreach (var q in items)
            {
                var originals = q.OptionLabels.ToArray();
                if (shuffleOptions) rng.Shuffle(originals);
                var options = originals.Select((o, i) => new GeneratedOption(q.OptionLabels[i], o)).ToArray();
                result.Add(new GeneratedQuestion(result.Count + 1, q, options));
            }
        }
        return result;
    }

    /// <summary>Fingerprint of the exact permutation. Detects any later change to a stored paper set.</summary>
    public static string Hash(IEnumerable<(int Position, Guid QuestionId, IEnumerable<(string Display, string Original)> Options)> rows)
    {
        var sb = new StringBuilder();
        foreach (var r in rows.OrderBy(r => r.Position))
            sb.Append(r.Position).Append('|').Append(r.QuestionId).Append('|')
              .AppendJoin(',', r.Options.OrderBy(o => o.Display, StringComparer.Ordinal).Select(o => o.Display + o.Original)).Append('\n');
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(sb.ToString())));
    }
}

/// <summary>SplitMix64. Used instead of System.Random so that the sequence can never change between .NET versions.</summary>
public sealed class SeededRandom(long seed)
{
    private ulong _state = unchecked((ulong)seed);
    private ulong NextU64()
    {
        unchecked
        {
            var z = _state += 0x9E3779B97F4A7C15UL;
            z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL;
            z = (z ^ (z >> 27)) * 0x94D049BB133111EBUL;
            return z ^ (z >> 31);
        }
    }
    public int Next(int maxExclusive)
    {
        var limit = ulong.MaxValue - ulong.MaxValue % (ulong)maxExclusive;
        ulong v;
        do v = NextU64(); while (v >= limit);
        return (int)(v % (ulong)maxExclusive);
    }
    public void Shuffle<T>(T[] a)
    {
        for (var i = a.Length - 1; i > 0; i--) { var j = Next(i + 1); (a[i], a[j]) = (a[j], a[i]); }
    }
}
