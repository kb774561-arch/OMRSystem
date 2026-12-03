using BMPatel.Application.Common;
using BMPatel.Application.Documents;
using BMPatel.Application.Scanning;
using BMPatel.Domain.Entities;
using BMPatel.Domain.Security;
using BMPatel.Domain.Services;
using BMPatel.Infrastructure.Pdf;
using BMPatel.Infrastructure.Seed;
using BMPatel.Infrastructure.Services;

namespace BMPatel.Tests;

public class PaperSetTests
{
    private static readonly Guid S1 = Guid.NewGuid(), S2 = Guid.NewGuid();
    private static List<SourceQuestion> Source(int perSection = 40) => Enumerable.Range(1, perSection * 2).Select(i => new SourceQuestion(Guid.NewGuid(), Guid.NewGuid(), i <= perSection ? S1 : S2, i <= perSection ? 1 : 2, i <= perSection ? i : i - perSection, ["A", "B", "C", "D"])).ToList();

    [Fact]
    public void Every_question_appears_exactly_once_and_positions_run_from_one()
    {
        var src = Source();
        foreach (var seed in Enumerable.Range(0, 50))
        {
            var g = PaperSetGenerator.Generate(src, seed, true, true);
            Assert.Equal(Enumerable.Range(1, 80), g.Select(x => x.Position));
            Assert.Equal(src.Select(s => s.QuestionId).Order(), g.Select(x => x.Source.QuestionId).Order());
        }
    }
    [Fact]
    public void Questions_stay_inside_their_subject()
    {
        var g = PaperSetGenerator.Generate(Source(), 7, true, true);
        Assert.All(g.Take(40), x => Assert.Equal(S1, x.Source.SectionId));
        Assert.All(g.Skip(40), x => Assert.Equal(S2, x.Source.SectionId));
    }
    [Fact]
    public void Options_are_a_true_permutation()
    {
        foreach (var q in PaperSetGenerator.Generate(Source(), 3, true, true))
        {
            Assert.Equal(["A", "B", "C", "D"], q.Options.Select(o => o.DisplayLabel));
            Assert.Equal(["A", "B", "C", "D"], q.Options.Select(o => o.OriginalLabel).Order());
        }
    }
    [Fact]
    public void Correct_answer_follows_the_shuffle()
    {
        foreach (var seed in Enumerable.Range(0, 100))
            foreach (var q in PaperSetGenerator.Generate(Source(5), seed, true, true))
                foreach (var original in new[] { "A", "B", "C", "D" })
                {
                    var printed = q.ToDisplay(original);
                    Assert.Equal(original, q.ToOriginal(printed));
                    Assert.Equal(original, q.Options.Single(o => o.DisplayLabel == printed).OriginalLabel);
                }
    }
    [Fact]
    public void No_shuffle_keeps_the_approved_order()
    {
        var src = Source();
        var g = PaperSetGenerator.Generate(src, 99, false, false);
        Assert.Equal(src.Select(s => s.QuestionId), g.Select(x => x.Source.QuestionId));
        Assert.All(g, q => Assert.All(q.Options, o => Assert.Equal(o.DisplayLabel, o.OriginalLabel)));
    }
    [Fact]
    public void Same_seed_gives_the_same_paper_and_other_seeds_differ()
    {
        var src = Source();
        string Key(long seed) => string.Join(',', PaperSetGenerator.Generate(src, seed, true, true).Select(x => x.Source.QuestionId + string.Concat(x.Options.Select(o => o.OriginalLabel))));
        Assert.Equal(Key(5), Key(5));
        Assert.Equal(26, Enumerable.Range(0, 26).Select(i => Key(i)).Distinct().Count());
    }
    [Fact]
    public void The_random_sequence_is_fixed_forever()
    {
        // If this changes, old seeds would no longer give the papers that were printed.
        var r = new SeededRandom(42);
        // The expected values were worked out separately in Python.
        Assert.Equal([3, 1, 8, 4, 0, 2], Enumerable.Range(0, 6).Select(_ => r.Next(10)));
    }
    [Fact]
    public void Correct_option_is_spread_evenly()
    {
        var count = new int[4];
        for (var seed = 0; seed < 500; seed++) foreach (var q in PaperSetGenerator.Generate(Source(5), seed, true, true)) count[q.ToDisplay("A")[0] - 'A']++;
        Assert.All(count, c => Assert.InRange(c, 1100, 1400)); // 5000 in total, 1250 expected
    }
    [Theory, InlineData(0, "A"), InlineData(3, "D"), InlineData(25, "Z")]
    public void Set_letters(int i, string code) => Assert.Equal(code, PaperSetGenerator.SetCode(i));
    [Fact] public void More_than_26_sets_is_refused() => Assert.Throws<ArgumentOutOfRangeException>(() => PaperSetGenerator.SetCode(26));
    [Fact]
    public void Fingerprint_notices_any_change()
    {
        var q = Guid.NewGuid();
        string H(string a, string b, int pos = 1) => PaperSetGenerator.Hash([(pos, q, [("A", a), ("B", b)])]);
        Assert.Equal(H("A", "B"), H("A", "B"));
        Assert.NotEqual(H("A", "B"), H("B", "A"));
        Assert.NotEqual(H("A", "B"), H("A", "B", 2));
    }
}

public class EvaluatorTests
{
    private static readonly Guid Sub = Guid.NewGuid();
    private static PaperScore Score(decimal pos, decimal neg, (string Key, string Mark)[] rows, KeyDisposition d = KeyDisposition.Normal, MultipleMarkPolicy p = MultipleMarkPolicy.Negative, decimal blank = 0) => Evaluator.Score(
        rows.Select((r, i) => new KeyLine(i + 1, Guid.NewGuid(), Sub, r.Key, d)).ToList(),
        rows.Select((r, i) => (i, r)).ToDictionary(x => x.i + 1, x => (x.r.Mark.Length switch { 0 => ResponseClass.Blank, 1 => ResponseClass.Answered, _ => ResponseClass.Multiple }, x.r.Mark)),
        new Dictionary<Guid, SectionRule> { [Sub] = new(Sub, pos, neg, blank) }, p);

    [Fact]
    public void Gujcet_marking()
    {
        var s = Score(1, .25m, [("A", "A"), ("B", "B"), ("C", "D"), ("D", ""), ("A", "AB")]);
        Assert.Equal((2, 1, 1, 1), (s.Correct, s.Incorrect, s.Unanswered, s.Multiple));
        Assert.Equal(1.50m, s.Total); Assert.Equal(5m, s.Max); Assert.Equal(30m, s.Percentage);
    }
    [Fact]
    public void Neet_marking_full_paper()
    {
        var rows = Enumerable.Range(0, 180).Select(i => ("A", i < 100 ? "A" : i < 150 ? "B" : "")).ToArray();
        var s = Score(4, 1, rows);
        Assert.Equal(350m, s.Total); Assert.Equal(720m, s.Max); Assert.Equal(48.61m, s.Percentage);
    }
    [Fact]
    public void Quarter_marks_are_exact()
    {
        var s = Score(1, .25m, Enumerable.Range(0, 83).Select(i => ("A", "B")).ToArray());
        Assert.Equal(-20.75m, s.Total);
        // The same sum with a third, where binary numbers would drift.
        Assert.Equal(-3.3m, Score(1, .1m, Enumerable.Range(0, 33).Select(i => ("A", "B")).ToArray()).Total);
    }
    [Fact] public void Negative_marks_may_be_stored_with_either_sign() => Assert.Equal(-1m, Score(4, -1, [("A", "B")]).Total);
    [Fact] public void Multiple_marks_can_count_as_zero() => Assert.Equal(0m, Score(4, 1, [("A", "AB")], p: MultipleMarkPolicy.Zero).Total);
    [Fact] public void A_multiple_mark_that_includes_the_right_answer_is_still_not_correct() => Assert.Equal(-1m, Score(4, 1, [("A", "AB")]).Total);
    [Fact] public void Two_accepted_options() => Assert.Equal(8m, Score(4, 1, [("BD", "B"), ("BD", "D")]).Total);
    [Fact] public void Bonus_gives_everyone_full_marks() => Assert.Equal(12m, Score(4, 1, [("A", "B"), ("A", ""), ("A", "CD")], KeyDisposition.Bonus).Total);
    [Fact] public void Cancelled_questions_leave_the_maximum_too() { var s = Score(4, 1, [("A", "B")], KeyDisposition.Cancelled); Assert.Equal((0m, 0m), (s.Total, s.Max)); }
    [Fact] public void Blank_marks_rule() => Assert.Equal(1m, Score(4, 1, [("A", "")], blank: 1).Total);
    [Fact]
    public void An_ambiguous_mark_is_never_scored()
    {
        var key = new[] { new KeyLine(1, Guid.NewGuid(), Sub, "A", KeyDisposition.Normal) };
        var rules = new Dictionary<Guid, SectionRule> { [Sub] = new(Sub, 1, 0, 0) };
        Assert.Throws<InvalidOperationException>(() => Evaluator.Score(key, new Dictionary<int, (ResponseClass, string)> { [1] = (ResponseClass.Ambiguous, "A") }, rules, 0));
        Assert.Throws<InvalidOperationException>(() => Evaluator.Score(key, new Dictionary<int, (ResponseClass, string)>(), rules, 0));
    }
    [Fact]
    public void Ties_share_a_rank()
    {
        var r = Evaluator.Rank(new[] { ("a", 10m), ("b", 12.5m), ("c", 10m), ("d", -1m) });
        Assert.Equal((2, 1, 2, 4), (r["a"], r["b"], r["c"], r["d"]));
    }
}

public class OmrLayoutTests
{
    public static TheoryData<int, int, int> Sizes => new() { { 20, 2, 120 }, { 40, 4, 120 }, { 50, 5, 120 }, { 80, 4, 120 }, { 100, 4, 120 }, { 120, 4, 120 }, { 180, 5, 90 }, { 180, 5, 180 }, { 73, 3, 60 }, { 400, 5, 110 } };
    [Theory, MemberData(nameof(Sizes))]
    public void Nothing_overlaps_and_everything_is_on_the_page(int count, int cols, int per)
    {
        var l = OmrLayoutBuilder.Build(new(count, 4, 10, 26, cols, per));
        Assert.Equal(Enumerable.Range(1, count), l.Pages.SelectMany(p => p.Questions).Select(q => q.No));
        Assert.Equal(l.Pages.Length * 4, l.Pages.SelectMany(p => p.Markers).Select(m => m.Id).Distinct().Count());
        foreach (var p in l.Pages)
        {
            var b = p.Questions.SelectMany(q => q.Options).Concat(p.Sets).Concat(p.Roll.SelectMany(d => d.Bubbles)).ToList();
            Assert.All(b, x => { Assert.InRange(x.X - x.R, 8, 202); Assert.InRange(x.X + x.R, 8, 202); Assert.InRange(x.Y + x.R, 20, 277); });
            for (var i = 0; i < b.Count; i++)
                for (var j = i + 1; j < b.Count; j++)
                    Assert.True(Math.Sqrt(Math.Pow(b[i].X - b[j].X, 2) + Math.Pow(b[i].Y - b[j].Y, 2)) > b[i].R + b[j].R + 0.2, $"bubbles touch: {b[i]} {b[j]}");
        }
    }
    [Fact] public void Same_settings_always_give_the_same_map() => Assert.Equal(AppJson.To(OmrLayoutBuilder.Build(new(100))), AppJson.To(OmrLayoutBuilder.Build(new(100))));
    [Theory, InlineData(0, 4), InlineData(401, 4), InlineData(10, 6)] public void Bad_settings_are_refused(int count, int cols) => Assert.Throws<ArgumentException>(() => OmrLayoutBuilder.Build(new(count, Columns: cols)));
}

public class PdfTests
{
    private sealed class NoFiles : IFileStorage
    {
        public Task<string> SaveAsync(string a, string f, Stream c, CancellationToken ct = default) => throw new NotSupportedException();
        public Task<string> SaveAsync(string a, string f, byte[] c, CancellationToken ct = default) => throw new NotSupportedException();
        public Stream OpenRead(string p) => throw new NotSupportedException();
        public Task<byte[]> ReadAsync(string p, CancellationToken ct = default) => throw new NotSupportedException();
        public bool Exists(string? p) => false;
    }
    private static string Assets() { for (var d = new DirectoryInfo(AppContext.BaseDirectory); ; d = d.Parent!) if (Directory.Exists(Path.Combine(d.FullName, "assets", "fonts"))) return Path.Combine(d.FullName, "assets"); }
    private static readonly PdfService Pdf = new(new NoFiles(), Assets());
    private static readonly SchoolInfo School = new("Shree B.M. Patel School", "Science", "Vankiya", "Tagline");
    private static PaperDoc Doc(Language medium, string text) => new(School, "Test", "2026-27", "Class 12", "Physics", "B", 60, 40, 1, "01-01-2027", "T-B1", ["One"], medium, [new("Physics", "", [new(1, text, "\\frac{a}{b}", null, [new("A", "$x^2$", null), new("B", "$\\ce{H2SO4}$", null), new("C", "સાચું", null), new("D", "सही", null)], "B", "$\\sqrt{2}$", "Q1")])]);

    [Theory, InlineData(Language.English, "Find $\\int_0^1 x\\,dx$ and $\\lim_{x\\to 0}\\frac{\\sin x}{x}$"), InlineData(Language.Gujarati, "વેગ શોધો: $v=u+at$"), InlineData(Language.Hindi, "बल ज्ञात कीजिए")]
    public void Papers_render_in_every_language(Language l, string text)
    {
        foreach (var k in Enum.GetValues<PaperKind>()) { var b = Pdf.Paper(Doc(l, text), k); Assert.Equal("%PDF-", System.Text.Encoding.ASCII.GetString(b, 0, 5)); Assert.True(b.Length > 5000); }
    }
    [Theory, InlineData("\\frac{a}{b}"), InlineData("\\sqrt{x^2+1}"), InlineData("\\int_0^1 x\\,dx"), InlineData("6.02\\times10^{23}"), InlineData("\\ce{2H2 + O2 -> 2H2O}"), InlineData("\\ce{Fe^{3+}}"), InlineData("30\\,\\%"), InlineData("\\mu C"), InlineData("30^{\\circ}C")]
    public void Formulas_render(string f) { var m = MathRenderer.Render(f, 10); Assert.NotNull(m); Assert.True(m.Width > 2 && m.Height > 2); }
    [Fact] public void A_broken_formula_does_not_stop_the_paper() => Assert.True(Pdf.Paper(Doc(Language.English, "Broken $\\frac{a}{$ text"), PaperKind.Question).Length > 1000);
    [Theory, InlineData("H2SO4", "\\mathrm{H}_{2}\\mathrm{SO}_{4}"), InlineData("H+", "\\mathrm{H}^{+}"), InlineData("SO4^{2-}", "\\mathrm{SO}_{4}^{2-}")]
    public void Chemistry(string input, string expected) => Assert.Equal(expected, MathRenderer.Chem(input));
    [Fact] public void Omr_sheets_render() => Assert.Equal("%PDF-", System.Text.Encoding.ASCII.GetString(Pdf.OmrSheets(School, OmrLayoutBuilder.Build(new(180, Columns: 5, QuestionsPerPage: 90)), 1, [new("ABC2345678", "E1", "Exam", "Physics", "01-01-2027", "પરીક્ષાર્થી", "123", "12-A", "C")]), 0, 5));
    [Fact]
    public void Every_demo_formula_can_be_drawn()
    {
        var bad = DemoQuestions.Build().SelectMany(q => q.Options.Append(q.Text).Append(q.Explanation)).SelectMany(MathRenderer.Split).Where(r => r.IsMath && MathRenderer.Render(r.Value, 10) is null).Select(r => r.Value).Distinct().ToList();
        Assert.Empty(bad);
    }
}

public class MiscTests
{
    [Fact]
    public void Demo_questions_have_four_different_options_and_a_valid_answer()
    {
        var all = DemoQuestions.Build();
        Assert.All(all, q => { Assert.Equal(4, q.Options.Distinct().Count()); Assert.Contains(q.Correct, "ABCD"); Assert.Equal(0, q.Text.Count(c => c == '$') % 2); });
        Assert.Equal(all.Count, all.Select(q => q.Text).Distinct().Count());
    }
    [Fact]
    public void Helper_staff_cannot_see_answers_approve_or_publish()
    {
        var h = Perms.Defaults[RoleCodes.Helper];
        foreach (var p in new[] { Perms.KeysView, Perms.KeysApprove, Perms.KeysRevise, Perms.QuestionsAnswers, Perms.ScanApprove, Perms.ResultsEvaluate, Perms.ResultsVerify, Perms.ResultsPublish, Perms.ExamsApprove }) Assert.DoesNotContain(p, h);
        Assert.Equal([Perms.DashboardView, Perms.SelfResults], Perms.Defaults[RoleCodes.Student]);
    }
    [Theory, InlineData(".pdf", "%PDF-1.7 xxxxx", true), InlineData(".pdf", "MZ this is a program", false), InlineData(".png", "not a png really", false), InlineData(".exe", "%PDF-1.7 xxxxx", false), InlineData(".tiff", "II*\0xxxxxxxx", true)]
    public void Scan_files_are_checked_by_content(string ext, string text, bool ok) => Assert.Equal(ok, ScanService.LooksLike(ext, System.Text.Encoding.Latin1.GetBytes(text)));
    [Fact]
    public void Excel_round_trip_and_formula_safety()
    {
        var x = new ExcelService();
        var bytes = x.Export("T", "T", ["Full Name", "Marks"], [["=HYPERLINK(\"x\")", 1.25m], ["Normal", 2m]]);
        var rows = x.Read(new MemoryStream(bytes));
        Assert.Equal(2, rows.Count);
        using var wb = new ClosedXML.Excel.XLWorkbook(new MemoryStream(bytes));
        Assert.False(wb.Worksheet(1).Cell(2, 1).HasFormula); // it stays text and can never run
        Assert.Equal("1.25", rows[0].Cells["marks"]);
        Assert.Throws<FieldErrorException>(() => x.Read(new MemoryStream([1, 2, 3])));
    }
    [Fact]
    public async Task Storage_cannot_be_tricked_into_leaving_its_folder()
    {
        var s = new FileStorage(Path.Combine(Path.GetTempPath(), "bmp-" + Guid.NewGuid()));
        var p = await s.SaveAsync("scans", "..\\..\\evil.PDF", [1, 2]);
        Assert.Matches("^scans/[0-9]{6}/[0-9a-f]{32}\\.pdf$", p);
        Assert.Throws<InvalidOperationException>(() => s.OpenRead("../../secret.txt"));
    }
}
