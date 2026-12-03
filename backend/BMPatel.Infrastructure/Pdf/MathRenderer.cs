using System.Collections.Concurrent;
using System.Text;
using System.Text.RegularExpressions;
using CSharpMath.SkiaSharp;
using SkiaSharp;

namespace BMPatel.Infrastructure.Pdf;

public record MathImage(byte[] Png, float Width, float Height, float Descent);
public record TextRun(string Value, bool IsMath);

/// <summary>Turns LaTeX into sharp images for PDF. Text outside $...$ is left for the PDF library, which shapes Gujarati and Hindi correctly.</summary>
public static partial class MathRenderer
{
    private const float Scale = 4;
    private static readonly ConcurrentDictionary<(string, float), MathImage?> Cache = new();

    public static List<TextRun> Split(string text)
    {
        var list = new List<TextRun>();
        var parts = text.Split('$');
        for (var i = 0; i < parts.Length; i++) if (parts[i].Length > 0) list.Add(new(parts[i], i % 2 == 1));
        return list;
    }

    /// <summary>Null when the formula cannot be drawn; the caller then prints the source text so nothing is lost.</summary>
    public static MathImage? Render(string latex, float fontSize) => Cache.GetOrAdd((latex, fontSize), k => Draw(Normalise(k.Item1), k.Item2));

    private static MathImage? Draw(string latex, float size)
    {
        try
        {
            var p = new MathPainter { LaTeX = latex, FontSize = size * Scale, AntiAlias = true, TextColor = SKColors.Black, DisplayErrorInline = false };
            if (p.ErrorMessage is not null) return null;
            var m = p.Measure();
            const int pad = 2 * (int)Scale;
            int w = (int)Math.Ceiling(m.Width) + pad, h = (int)Math.Ceiling(m.Height) + pad;
            if (w < 2 || h < 2 || w > 20000 || h > 8000) return null;
            using var bmp = new SKBitmap(w, h);
            using var c = new SKCanvas(bmp);
            c.Clear(SKColors.Transparent);
            // Measure() has y pointing up, with the baseline at zero: Y is the top edge, Y + Height the bottom.
            p.Draw(c, new SKPoint(pad / 2f - m.Left, pad / 2f - m.Top));
            c.Flush();
            using var img = SKImage.FromBitmap(bmp);
            using var data = img.Encode(SKEncodedImageFormat.Png, 100);
            return new(data.ToArray(), w / Scale, h / Scale, Math.Max(0, m.Bottom + pad / 2f) / Scale);
        }
        catch (Exception) { return null; }
    }

    private static string Normalise(string s) => Ce().Replace(s, m => Chem(m.Groups[1].Value)).Replace("\\text{", "\\mathrm{").Replace("\\dfrac", "\\frac").Replace("\\tfrac", "\\frac").Trim();

    [GeneratedRegex(@"\\ce\{((?:[^{}]|\{[^{}]*\})*)\}")] private static partial Regex Ce();

    /// <summary>Converts the common part of mhchem: subscripts, charges, coefficients, arrows and states.</summary>
    public static string Chem(string s)
    {
        s = s.Replace("<=>", " \\rightleftharpoons ").Replace("->", " \\rightarrow ");
        var sb = new StringBuilder();
        for (var i = 0; i < s.Length; i++)
        {
            var c = s[i];
            if (c == '\\') { var j = i + 1; while (j < s.Length && char.IsLetter(s[j])) j++; sb.Append(s, i, j - i).Append(' '); i = j - 1; }
            else if (char.IsLetter(c)) { var j = i; while (j < s.Length && char.IsLetter(s[j])) j++; sb.Append("\\mathrm{").Append(s, i, j - i).Append('}'); i = j - 1; }
            else if (char.IsDigit(c))
            {
                var j = i; while (j < s.Length && char.IsDigit(s[j])) j++;
                var afterAtom = i > 0 && (char.IsLetter(s[i - 1]) || s[i - 1] is ')' or ']');
                sb.Append(afterAtom ? "_{" : "").Append(s, i, j - i).Append(afterAtom ? "}" : "\\,"); i = j - 1;
            }
            else if (c == '^')
            {
                string sup;
                if (i + 1 < s.Length && s[i + 1] == '{') { var e = s.IndexOf('}', i); if (e < 0) e = s.Length - 1; sup = s[(i + 2)..e]; i = e; }
                else { var j = i + 1; while (j < s.Length && (char.IsDigit(s[j]) || s[j] is '+' or '-')) j++; sup = s[(i + 1)..j]; i = j - 1; }
                sb.Append("^{").Append(sup).Append('}');
            }
            else if (c is '+' or '-' && i > 0 && s[i - 1] != ' ' && (i + 1 == s.Length || s[i + 1] == ' ')) sb.Append("^{").Append(c).Append('}');
            else sb.Append(c);
        }
        return sb.ToString();
    }
}
