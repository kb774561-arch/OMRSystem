namespace BMPatel.Domain.Services;

// All positions are millimetres from the top-left corner of an A4 page.
public record OmrBubble(string Value, double X, double Y, double R);
public record OmrMarker(int Id, double X, double Y, double Size);
public record OmrBox(string Name, double X, double Y, double W, double H);
public record OmrDigit(int Index, double LabelX, OmrBubble[] Bubbles);
public record OmrQuestion(int No, double LabelX, double Y, OmrBubble[] Options);
public record OmrPage(int PageNo, OmrMarker[] Markers, OmrBox Qr, OmrDigit[] Roll, OmrBubble[] Sets, OmrQuestion[] Questions, OmrBox[] Boxes);
public record OmrLayout(double Width, double Height, int QuestionCount, int OptionCount, int RollDigits, int SetCount, OmrPage[] Pages);

public record OmrLayoutSpec(int QuestionCount, int OptionCount = 4, int RollDigits = 6, int SetCount = 26, int Columns = 4, int QuestionsPerPage = 120);

/// <summary>Computes the coordinate map once. The PDF printer and the scanner worker both read this same map.</summary>
public static class OmrLayoutBuilder
{
    public const double PageW = 210, PageH = 297, MarkerSize = 10, MarkerInset = 8;
    public const int MaxPages = 4;

    public static OmrLayout Build(OmrLayoutSpec s)
    {
        if (s.QuestionCount is < 1 or > 400) throw new ArgumentException("Question count must be between 1 and 400.");
        if (s.OptionCount is < 2 or > 5) throw new ArgumentException("Option count must be between 2 and 5.");
        if (s.RollDigits is < 1 or > 10) throw new ArgumentException("Roll number must have 1 to 10 digits.");
        if (s.SetCount is < 1 or > 26) throw new ArgumentException("Paper sets must be between 1 and 26.");
        if (s.Columns is < 1 or > 5) throw new ArgumentException("Columns must be between 1 and 5.");
        var perPage = Math.Min(s.QuestionsPerPage < 1 ? 120 : s.QuestionsPerPage, s.Columns * 45);
        var pageCount = (int)Math.Ceiling(s.QuestionCount / (double)perPage);
        if (pageCount > MaxPages) throw new ArgumentException($"This layout needs {pageCount} pages; the limit is {MaxPages}.");
        var pages = new OmrPage[pageCount];
        for (var p = 0; p < pageCount; p++)
            pages[p] = BuildPage(s, p, p * perPage + 1, Math.Min((p + 1) * perPage, s.QuestionCount));
        return new(PageW, PageH, s.QuestionCount, s.OptionCount, s.RollDigits, s.SetCount, pages);
    }

    private static OmrPage BuildPage(OmrLayoutSpec s, int pageIndex, int from, int to)
    {
        double m = MarkerInset, sz = MarkerSize;
        // Each page uses its own four marker numbers, so the scanner knows the page and its rotation.
        OmrMarker[] markers =
        [
            new(pageIndex * 4, m, m, sz), new(pageIndex * 4 + 1, PageW - m - sz, m, sz),
            new(pageIndex * 4 + 2, PageW - m - sz, PageH - m - sz, sz), new(pageIndex * 4 + 3, m, PageH - m - sz, sz),
        ];
        const double gridTop = 54, rowPitch = 4.7, r = 1.75;
        double rollPitch = s.RollDigits <= 7 ? 6 : 5.2, rollX = 15;
        var roll = Enumerable.Range(0, s.RollDigits).Select(d =>
        {
            var x = rollX + d * rollPitch + rollPitch / 2;
            return new OmrDigit(d, x, Enumerable.Range(0, 10).Select(v => new OmrBubble(v.ToString(), Round(x), Round(gridTop + 3 + v * rowPitch), r)).ToArray());
        }).ToArray();
        double rollW = s.RollDigits * rollPitch, rightX = rollX + rollW + 8;
        // Paper set bubbles: up to 13 per row.
        var setPitch = Math.Min(8.5, (PageW - 15 - rightX - 4) / 13);
        var sets = Enumerable.Range(0, s.SetCount).Select(i =>
            new OmrBubble(((char)('A' + i)).ToString(), Round(rightX + 4 + i % 13 * setPitch), Round(gridTop + 4 + i / 13 * 7.5), r)).ToArray();

        const double qTop = 108, qBottom = 274;
        var count = to - from + 1;
        var rows = (int)Math.Ceiling(count / (double)s.Columns);
        var pitch = Math.Min(7.0, (qBottom - qTop) / rows);
        var qr2 = Math.Min(2.0, pitch * 0.40);
        double colW = (PageW - 30) / s.Columns, optPitch = Math.Min(7.2, (colW - 14) / s.OptionCount);
        var questions = Enumerable.Range(0, count).Select(i =>
        {
            int col = i / rows, row = i % rows;
            double x0 = 15 + col * colW, y = Round(qTop + pitch / 2 + row * pitch);
            return new OmrQuestion(from + i, Round(x0 + 8), y, Enumerable.Range(0, s.OptionCount)
                .Select(o => new OmrBubble(((char)('A' + o)).ToString(), Round(x0 + 12.5 + o * optPitch), y, Round(qr2))).ToArray());
        }).ToArray();
        var boxH = 10 * rowPitch + 1.2;
        var setBoxH = s.SetCount > 13 ? 15.5 : 8;
        return new(pageIndex + 1, markers, new OmrBox("qr", PageW - 15 - 24, 22, 24, 24), roll, sets, questions,
        [
            new("header", 22, 8, PageW - 44, 12), new("details", 15, 22, PageW - 30 - 28, 24),
            new("roll", rollX, gridTop, rollW, boxH), new("sets", rightX, gridTop, PageW - 15 - rightX, setBoxH),
            new("notes", rightX, gridTop + setBoxH + 4, PageW - 15 - rightX, boxH - setBoxH - 4),
            new("questions", 15, qTop - 2, PageW - 30, Round(pitch * rows + 4)), new("footer", 22, 278, PageW - 44, 10),
        ]);
    }

    private static double Round(double v) => Math.Round(v, 3);
}
