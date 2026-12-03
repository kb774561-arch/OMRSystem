using System.Globalization;
using System.Text;
using BMPatel.Application.Common;
using BMPatel.Application.Documents;
using BMPatel.Domain.Entities;
using BMPatel.Domain.Services;
using QRCoder;
using QuestPDF.Drawing;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace BMPatel.Infrastructure.Pdf;

public class PdfService(IFileStorage files, string assetsRoot) : IPdfService
{
    private const string Blue = "#1769AA", Ink = "#334155", Line = "#CBD5E1", Red = "#C84646";
    private static readonly string[] Fonts = ["Noto Sans", "Noto Sans Gujarati", "Noto Sans Devanagari"];
    private static readonly object Gate = new();
    private static bool _ready;
    private static byte[]? _logo;

    private void Init()
    {
        lock (Gate)
        {
            if (_ready) return;
            QuestPDF.Settings.License = LicenseType.Community;
            QuestPDF.Settings.ThrowOnMissingTextGlyphs = false;
            foreach (var f in Directory.GetFiles(Path.Combine(assetsRoot, "fonts"), "*.ttf")) { using var s = File.OpenRead(f); FontManager.RegisterFontFromStream(s); }
            var logo = Path.Combine(assetsRoot, "branding", "logo.png");
            if (File.Exists(logo)) _logo = File.ReadAllBytes(logo);
            _ready = true;
        }
    }
    private static TextStyle Base(float size) => TextStyle.Default.FontFamily(Fonts).FontSize(size).FontColor(Colors.Black);

    private static byte[] Qr(string text)
    {
        using var g = new QRCodeGenerator(); using var d = g.CreateQrCode(text, QRCodeGenerator.ECCLevel.M);
        return new PngByteQRCode(d).GetGraphic(12, true);
    }

    // ---------- question paper ----------
    public byte[] Paper(PaperDoc d, PaperKind kind)
    {
        Init();
        var qr = Qr(d.PaperCode);
        return Document.Create(c => c.Page(p =>
        {
            p.Size(PageSizes.A4); p.MarginHorizontal(14, Unit.Millimetre); p.MarginVertical(11, Unit.Millimetre); p.DefaultTextStyle(Base(10));
            p.Header().ShowOnce().Element(h => PaperHeader(h, d, kind, qr));
            p.Content().PaddingTop(6).Element(x =>
            {
                if (kind == PaperKind.AnswerKey) KeyTable(x, d); else Questions(x, d, kind == PaperKind.Solution);
            });
            p.Footer().BorderTop(0.5f).BorderColor(Line).PaddingTop(3).Row(r =>
            {
                r.RelativeItem().Text($"{d.PaperCode}").FontSize(8);
                r.RelativeItem().AlignCenter().Text($"Set {d.SetCode}").FontSize(9).Bold();
                r.RelativeItem().AlignRight().Text(t => { t.DefaultTextStyle(s => s.FontSize(8)); t.Span("Page "); t.CurrentPageNumber(); t.Span(" of "); t.TotalPages(); });
            });
        })).GeneratePdf();
    }

    private static void PaperHeader(IContainer h, PaperDoc d, PaperKind kind, byte[] qr) => h.Column(col =>
    {
        col.Item().Row(r =>
        {
            r.ConstantItem(52).Height(52).Element(e => { if (_logo is not null) e.Image(_logo).FitArea(); });
            r.RelativeItem().AlignMiddle().Column(x =>
            {
                x.Item().AlignCenter().Text(d.School.Name).FontSize(17).Bold().FontColor(Blue);
                x.Item().AlignCenter().Text($"{d.School.SubName} · {d.School.Address}").FontSize(7.5f).FontColor(Ink);
                x.Item().PaddingTop(2).AlignCenter().Text(d.ExamName).FontSize(13).Bold();
                if (kind != PaperKind.Question) x.Item().AlignCenter().Text(kind == PaperKind.AnswerKey ? "ANSWER KEY – CONFIDENTIAL" : "TEACHER SOLUTIONS – CONFIDENTIAL").FontSize(10).Bold().FontColor(Red);
            });
            r.ConstantItem(52).Column(x => { x.Item().Height(44).Image(qr).FitArea(); x.Item().AlignCenter().Text(d.PaperCode).FontSize(5); });
        });
        col.Item().PaddingTop(5).Border(0.8f).BorderColor(Colors.Black).Table(t =>
        {
            t.ColumnsDefinition(c => { c.RelativeColumn(3); c.RelativeColumn(3); c.RelativeColumn(2); c.ConstantColumn(62); });
            void Cell(string k, string v) => t.Cell().Padding(4).Text(x => { x.Span(k + ": ").FontSize(8.5f); x.Span(v).FontSize(8.5f).Bold(); });
            Cell("Subject", d.Subjects); Cell("Class", $"{d.ClassName} ({d.AcademicYear})"); Cell("Date", d.ExamDate);
            t.Cell().RowSpan(2).BorderLeft(0.8f).AlignCenter().AlignMiddle().Column(x => { x.Item().AlignCenter().Text("PAPER SET").FontSize(7); x.Item().AlignCenter().Text(d.SetCode).FontSize(26).Bold(); });
            Cell("Time", $"{d.DurationMinutes} minutes"); Cell("Total marks", $"{d.TotalMarks:0.##}"); Cell("Questions", d.TotalQuestions.ToString());
        });
        if (kind == PaperKind.Question)
        {
            col.Item().PaddingTop(5).Row(r => { r.RelativeItem().Text(x => { x.Span("Name: ").FontSize(9); x.Span("_______________________________________").FontSize(9); }); r.ConstantItem(180).Text("Roll No.: ____________________").FontSize(9); });
            col.Item().PaddingTop(5).Background("#F1F5F9").Padding(6).Column(x =>
            {
                x.Item().Text("Instructions").Bold().FontSize(9);
                for (var i = 0; i < d.Instructions.Length; i++) x.Item().Text($"{i + 1}. {d.Instructions[i]}").FontSize(8.5f);
            });
        }
    });

    private static void KeyTable(IContainer x, PaperDoc d) => x.Column(col =>
    {
        foreach (var s in d.Sections)
        {
            col.Item().PaddingTop(6).Text(s.Title).Bold().FontSize(11).FontColor(Blue);
            col.Item().PaddingTop(3).Table(t =>
            {
                t.ColumnsDefinition(c => { for (var i = 0; i < 8; i++) c.RelativeColumn(); });
                foreach (var q in s.Questions) t.Cell().Border(0.5f).BorderColor(Line).Padding(4).Text(z => { z.Span($"{q.No}. ").FontSize(9); z.Span(q.Correct).Bold().FontSize(10); });
            });
        }
    });

    private void Questions(IContainer x, PaperDoc d, bool solutions) => x.Column(col =>
    {
        foreach (var s in d.Sections)
        {
            col.Item().PaddingTop(6).Background(Blue).PaddingHorizontal(8).PaddingVertical(3).Row(r => { r.RelativeItem().Text(s.Title).Bold().FontSize(11).FontColor(Colors.White); r.AutoItem().AlignMiddle().Text(s.MarksNote).FontSize(8).FontColor(Colors.White); });
            foreach (var q in s.Questions)
                col.Item().PaddingTop(7).ShowEntire().Row(r =>
                {
                    r.ConstantItem(26).Text($"{q.No}.").Bold();
                    r.RelativeItem().Column(b =>
                    {
                        b.Item().Element(e => Rich(e, q.Text, 10));
                        if (q.Formula is not null) b.Item().PaddingVertical(3).AlignCenter().Element(e => Rich(e, q.Formula.Contains('$') ? q.Formula : $"${q.Formula}$", 11));
                        Picture(b, q.ImagePath, 130);
                        Options(b, q, solutions);
                        if (solutions)
                        {
                            b.Item().PaddingTop(3).Text(t => { t.Span("Answer: ").FontSize(9); t.Span(q.Correct).Bold().FontSize(9).FontColor("#15803D"); t.Span($"   [{q.QuestionNo}]").FontSize(7).FontColor(Ink); });
                            if (!string.IsNullOrWhiteSpace(q.Explanation)) b.Item().PaddingTop(1).Background("#F8FAFC").Padding(4).Element(e => Rich(e, q.Explanation, 9));
                        }
                    });
                });
        }
    });

    private void Options(ColumnDescriptor b, PaperQuestion q, bool mark)
    {
        var longest = q.Options.Max(o => o.Text.Length);
        var perRow = q.Options.Any(o => o.ImagePath is not null) ? 2 : longest <= 22 ? 4 : longest <= 60 ? 2 : 1;
        b.Item().PaddingTop(3).Table(t =>
        {
            t.ColumnsDefinition(c => { for (var i = 0; i < perRow; i++) c.RelativeColumn(); });
            foreach (var o in q.Options)
                t.Cell().PaddingVertical(1.5f).PaddingRight(6).Column(c =>
                {
                    // The letter is in the same line as the option, so both share one baseline.
                    c.Item().Element(e => Rich(e, o.Text, 10, $"({o.Label})  ", mark && q.Correct.Split(" or ").Contains(o.Label)));
                    Picture(c, o.ImagePath, 70);
                });
        });
    }

    private void Picture(ColumnDescriptor c, string? path, float maxHeight)
    {
        if (path is null || !files.Exists(path)) return;
        using var ms = new MemoryStream(); using (var f = files.OpenRead(path)) f.CopyTo(ms);
        c.Item().PaddingVertical(3).MaxHeight(maxHeight).Image(ms.ToArray()).FitArea();
    }

    /// <summary>Text with formulas placed in the line. The image is lowered so its baseline meets the text baseline.</summary>
    private static void Rich(IContainer e, string text, float size, string? lead = null, bool strongLead = false)
    {
        var runs = MathRenderer.Split(text).Select(r => (Run: r, Math: r.IsMath ? MathRenderer.Render(r.Value, size) : null)).ToList();
        // Deep formulas (fractions) hang below the line, so room is kept for them.
        var deep = runs.Max(r => r.Math?.Descent ?? 0) - 0.3f * size;
        (deep > 0 ? e.PaddingBottom(deep) : e).Text(t =>
        {
        t.DefaultTextStyle(Base(size));
        if (lead is not null) { var l = t.Span(lead); if (strongLead) l.Bold().FontColor("#15803D"); }
        foreach (var (run, m) in runs)
        {
            if (!run.IsMath) { t.Span(run.Value); continue; }
            if (m is null) { t.Span(run.Value); continue; }
            t.Element(TextInjectedElementAlignment.AboveBaseline).Width(m.Width).Height(m.Height).OffsetY(m.Descent).Image(m.Png).FitUnproportionally();
        }
        });
    }

    // ---------- OMR ----------
    // DICT_4X4_50 patterns 0–15 (1 = black). The scanner worker looks for exactly these.
    private static readonly string[] Aruco =
    [
        "0100101011001101", "1111000001100101", "1100110011010010", "0110011010111001", "1010101101100001", "1000011000110010", "0110000111010001", "0011101100001101",
        "0000000100100101", "0011000010101001", "0000011001101110", "1110111001011000", "1111000101001000", "1101010111110000", "1101101101001110", "1101100111000001",
    ];
    private static string N(double v) => v.ToString("0.###", CultureInfo.InvariantCulture);

    /// <summary>Draws every machine-read shape straight from the coordinate map, in millimetres.</summary>
    private static string OmrSvg(OmrLayout l, OmrPage pg, OmrSheetDoc s)
    {
        var sb = new StringBuilder($"<svg xmlns=\"http://www.w3.org/2000/svg\" viewBox=\"0 0 {N(l.Width)} {N(l.Height)}\" width=\"{N(l.Width)}mm\" height=\"{N(l.Height)}mm\">");
        foreach (var m in pg.Markers)
        {
            var u = m.Size / 6;
            sb.Append($"<rect x=\"{N(m.X)}\" y=\"{N(m.Y)}\" width=\"{N(m.Size)}\" height=\"{N(m.Size)}\" fill=\"#000\"/>");
            for (var i = 0; i < 16; i++) if (Aruco[m.Id][i] == '0') sb.Append($"<rect x=\"{N(m.X + u * (1 + i % 4))}\" y=\"{N(m.Y + u * (1 + i / 4))}\" width=\"{N(u)}\" height=\"{N(u)}\" fill=\"#fff\" stroke=\"#fff\" stroke-width=\"0.02\"/>");
        }
        void Frame(string name)
        {
            var b = pg.Boxes.First(x => x.Name == name);
            sb.Append($"<rect x=\"{N(b.X)}\" y=\"{N(b.Y)}\" width=\"{N(b.W)}\" height=\"{N(b.H)}\" fill=\"none\" stroke=\"#94A3B8\" stroke-width=\"0.2\"/>");
        }
        foreach (var f in new[] { "details", "roll", "sets", "notes", "questions" }) Frame(f);
        // Letters are pale so that an empty bubble stays clearly lighter than a filled one.
        void Bubble(OmrBubble b, bool filled)
        {
            sb.Append($"<circle cx=\"{N(b.X)}\" cy=\"{N(b.Y)}\" r=\"{N(b.R)}\" fill=\"{(filled ? "#000" : "none")}\" stroke=\"#475569\" stroke-width=\"0.22\"/>");
            if (!filled) sb.Append($"<text x=\"{N(b.X)}\" y=\"{N(b.Y + b.R * 0.42)}\" font-size=\"{N(b.R * 1.15)}\" font-family=\"Noto Sans\" text-anchor=\"middle\" fill=\"#A8B3C2\">{b.Value}</text>");
        }
        var roll = s.RollNumber is null ? null : s.RollNumber.PadLeft(l.RollDigits, '0');
        foreach (var d in pg.Roll) foreach (var b in d.Bubbles) Bubble(b, roll is not null && roll[d.Index].ToString() == b.Value);
        foreach (var b in pg.Sets) Bubble(b, s.SetCode == b.Value);
        for (var i = 0; i < pg.Questions.Length; i++)
        {
            var q = pg.Questions[i];
            sb.Append($"<text x=\"{N(q.LabelX)}\" y=\"{N(q.Y + 0.95)}\" font-size=\"2.7\" font-family=\"Noto Sans\" text-anchor=\"end\" fill=\"#0F172A\">{q.No}</text>");
            foreach (var b in q.Options) Bubble(b, false);
            if (q.No % 5 == 0 && i + 1 < pg.Questions.Length && pg.Questions[i + 1].Y > q.Y)
            {
                var y = (q.Y + pg.Questions[i + 1].Y) / 2; var last = q.Options[^1];
                sb.Append($"<line x1=\"{N(q.LabelX - 5)}\" y1=\"{N(y)}\" x2=\"{N(last.X + last.R + 1)}\" y2=\"{N(y)}\" stroke=\"#CBD5E1\" stroke-width=\"0.15\"/>");
            }
        }
        return sb.Append("</svg>").ToString();
    }

    public byte[] OmrSheets(SchoolInfo school, OmrLayout l, int templateVersion, IReadOnlyList<OmrSheetDoc> sheets)
    {
        Init();
        return Document.Create(doc =>
        {
            foreach (var s in sheets)
                foreach (var pg in l.Pages)
                    doc.Page(p =>
                    {
                        p.Size((float)l.Width, (float)l.Height, Unit.Millimetre); p.Margin(0); p.DefaultTextStyle(Base(8));
                        p.Content().Layers(ls =>
                        {
                            ls.PrimaryLayer().Width((float)l.Width, Unit.Millimetre).Height((float)l.Height, Unit.Millimetre).Svg(OmrSvg(l, pg, s)).FitArea();
                            IContainer At(double x, double y, double w, double h) => ls.Layer().OffsetX((float)x, Unit.Millimetre).OffsetY((float)y, Unit.Millimetre).Width((float)w, Unit.Millimetre).Height((float)h, Unit.Millimetre);
                            IContainer In(string name, double pad = 1) { var b = pg.Boxes.First(x => x.Name == name); return At(b.X + pad, b.Y + pad, b.W - 2 * pad, b.H - 2 * pad); }
                            At(pg.Qr.X, pg.Qr.Y, pg.Qr.W, pg.Qr.H).Image(Qr($"BMP1|{s.SheetNo}|{pg.PageNo}")).FitArea();
                            In("header", 0).AlignCenter().Column(c =>
                            {
                                c.Item().AlignCenter().Text(school.Name).FontSize(13).Bold().FontColor(Blue);
                                c.Item().AlignCenter().Text($"{s.ExamName}  –  OMR Answer Sheet{(l.Pages.Length > 1 ? $" (page {pg.PageNo} of {l.Pages.Length})" : "")}").FontSize(8.5f).Bold().ClampLines(1);
                            });
                            In("details", 1.2).Column(c =>
                            {
                                void Line2(string k, string? v, string k2, string? v2) => c.Item().PaddingBottom(2.2f).Row(r => { Field(r.RelativeItem(3), k, v); Field(r.RelativeItem(2), k2, v2); });
                                static void Field(IContainer e, string k, string? v) => e.Text(t => { t.Span(k + ": ").FontSize(8); if (string.IsNullOrEmpty(v)) t.Span("______________________").FontColor("#94A3B8"); else t.Span(v).Bold().FontSize(8.5f); });
                                Line2("Student", s.StudentName, "Class / Div", s.ClassDivision);
                                Line2("Exam ID", s.ExamCode, "Date", s.ExamDate);
                                Line2("Subject", s.Subjects, "Roll No.", s.RollNumber);
                                c.Item().PaddingTop(4).Row(r => { r.RelativeItem().Text("Student signature: ______________________").FontSize(8); r.RelativeItem().Text("Supervisor: ______________________").FontSize(8); });
                            });
                            var rb = pg.Boxes.First(x => x.Name == "roll"); At(rb.X, rb.Y - 5, Math.Max(rb.W, 40), 5).AlignBottom().Text("ROLL NUMBER").FontSize(7.5f).Bold();
                            var sb = pg.Boxes.First(x => x.Name == "sets"); At(sb.X, sb.Y - 5, sb.W, 5).AlignBottom().Text("PAPER SET (as printed on your question paper)").FontSize(7.5f).Bold();
                            In("notes", 1.5).Column(c =>
                            {
                                c.Item().Text("How to fill this sheet").Bold().FontSize(8);
                                foreach (var x in new[] { "Use a blue or black ball pen. Fill the whole bubble. Do not tick, cross or half-fill it.", s.RollNumber is null ? "Write nothing in the corner squares. Fill one bubble in every roll number column." : "Your roll number is already filled. Do not change it.", s.SetCode is null ? "Fill the bubble of your paper set." : $"Your paper set is {s.SetCode}. Take question paper set {s.SetCode} only.", "Fill only one bubble for each question. Do not fold, staple or wet this sheet." })
                                    c.Item().PaddingTop(1).Text("• " + x).FontSize(7.2f);
                            });
                            In("footer", 0).AlignCenter().Column(c =>
                            {
                                c.Item().AlignCenter().Text($"Sheet ID: {s.SheetNo}    Page {pg.PageNo}/{l.Pages.Length}    Template v{templateVersion}").FontSize(8.5f).Bold();
                                c.Item().AlignCenter().Text("School practice sheet. Not an official GUJCET or NEET answer sheet. Print at 100% (actual size).").FontSize(6.5f).FontColor(Ink);
                            });
                        });
                    });
        }).GeneratePdf();
    }

    // ---------- scorecards and tables ----------
    public byte[] Scorecard(ScoreDoc d) => Scorecards([d]);
    public byte[] Scorecards(IReadOnlyList<ScoreDoc> docs)
    {
        Init();
        return Document.Create(doc =>
        {
            foreach (var d in docs)
                doc.Page(p =>
                {
                    p.Size(PageSizes.A4); p.Margin(16, Unit.Millimetre); p.DefaultTextStyle(Base(10).FontColor(Ink));
                    p.Header().Element(h => SchoolHeader(h, d.School, "STUDENT SCORECARD"));
                    p.Content().PaddingTop(10).Column(c =>
                    {
                        c.Spacing(10);
                        c.Item().Table(t =>
                        {
                            t.ColumnsDefinition(x => { x.RelativeColumn(); x.RelativeColumn(); });
                            void F(string k, string? v) => t.Cell().PaddingVertical(2).Text(x => { x.Span(k + ": "); x.Span(v ?? "–").Bold(); });
                            F("Student", d.StudentName); F("Roll number", d.RollNumber); F("Class / Division", d.ClassDivision); F("Batch", d.Batch); F("Examination", d.ExamName); F("Date", d.ExamDate); F("Paper set", d.SetCode); F("Published on", d.PublishedOn);
                        });
                        c.Item().Row(r =>
                        {
                            void Box(string k, string v) => r.RelativeItem().Padding(3).Background("#EFF6FF").Padding(8).Column(x => { x.Item().AlignCenter().Text(v).FontSize(15).Bold().FontColor(Blue); x.Item().AlignCenter().Text(k).FontSize(8); });
                            Box("Marks", $"{d.Total:0.##} / {d.Max:0.##}"); Box("Percentage", $"{d.Percentage:0.00}%"); Box($"Rank of {d.OutOf}", d.Rank.ToString()); Box("Batch rank", d.BatchRank?.ToString() ?? "–"); Box("Division rank", d.ClassRank.ToString());
                        });
                        c.Item().Element(e => Grid(e, ["Subject", "Correct", "Incorrect", "Blank", "Multiple", "Marks", "Out of"], [.. d.Subjects.Select(s => (IReadOnlyList<string>)[s.Name, s.Correct.ToString(), s.Incorrect.ToString(), s.Unanswered.ToString(), s.Multiple.ToString(), s.Marks.ToString("0.##"), s.MaxMarks.ToString("0.##")]), ["Total", d.Correct.ToString(), d.Incorrect.ToString(), d.Unanswered.ToString(), d.Multiple.ToString(), d.Total.ToString("0.##"), d.Max.ToString("0.##")]], 3));
                        c.Item().Text("Chapter-wise performance").Bold();
                        c.Item().Element(e => Grid(e, ["Subject", "Chapter", "Questions", "Correct", "Wrong", "Blank"], d.Chapters.Select(x => (IReadOnlyList<string>)[x.Subject, x.Chapter, x.Total.ToString(), x.Correct.ToString(), x.Incorrect.ToString(), x.Unanswered.ToString()]).ToList(), 2, 2));
                    });
                    p.Footer().Text($"Computer-generated scorecard · evaluation run {d.RunNo}. School practice examination; not an official GUJCET or NEET result.").FontSize(7);
                });
        }).GeneratePdf();
    }
    public byte[] Table(SchoolInfo school, string title, string subtitle, IReadOnlyList<string> headers, IReadOnlyList<IReadOnlyList<string>> rows)
    {
        Init();
        return Document.Create(doc => doc.Page(p =>
        {
            p.Size(PageSizes.A4.Landscape()); p.Margin(12, Unit.Millimetre); p.DefaultTextStyle(Base(9).FontColor(Ink));
            p.Header().Element(h => SchoolHeader(h, school, title));
            p.Content().PaddingTop(8).Column(c => { c.Item().PaddingBottom(4).Text(subtitle).FontSize(9); c.Item().Element(e => Grid(e, headers, rows, 1)); });
            p.Footer().AlignRight().Text(t => { t.DefaultTextStyle(s => s.FontSize(8)); t.CurrentPageNumber(); t.Span(" / "); t.TotalPages(); });
        })).GeneratePdf();
    }
    private static void SchoolHeader(IContainer h, SchoolInfo s, string title) => h.BorderBottom(1.2f).BorderColor(Blue).PaddingBottom(6).Row(r =>
    {
        r.ConstantItem(50).Height(50).Element(e => { if (_logo is not null) e.Image(_logo).FitArea(); });
        r.RelativeItem().AlignMiddle().Column(c => { c.Item().AlignCenter().Text(s.Name).FontSize(16).Bold().FontColor(Blue); c.Item().AlignCenter().Text($"{s.SubName} · {s.Address}").FontSize(8); c.Item().AlignCenter().PaddingTop(2).Text(title).FontSize(12).Bold(); });
        r.ConstantItem(50);
    });
    private static void Grid(IContainer e, IReadOnlyList<string> headers, IReadOnlyList<IReadOnlyList<string>> rows, int wideFirst, int wideCount = 1) => e.Table(t =>
    {
        t.ColumnsDefinition(c => { for (var i = 0; i < headers.Count; i++) c.RelativeColumn(i < wideCount ? wideFirst : 1); });
        t.Header(h => { foreach (var x in headers) h.Cell().Background(Blue).Padding(4).Text(x).FontColor(Colors.White).Bold().FontSize(8.5f); });
        foreach (var row in rows) foreach (var v in row) t.Cell().BorderBottom(0.5f).BorderColor(Line).Padding(4).Text(v).FontSize(8.5f);
    });
}
