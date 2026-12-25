using System.Text;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace Resanagia;

internal static class Ink
{
    public const int Void = 0x090f19, Base = 0x0d1824, Panel = 0x101e2c, Focus = 0x183845, Line = 0x305063,
        Faint = 0x507080, Dim = 0x85a0af, Paper = 0xd7e4df, White = 0xfff9df, Gold = 0xf1bf72,
        Sun = 0xffde91, Aqua = 0x6ce6d2, Sky = 0x75c5f4, Moss = 0x9ed280, Coral = 0xff816d, Lilac = 0xcda1fb;
    public static int Mix(int a, int b, double t)
    {
        t = Math.Clamp(t, 0, 1);
        int channel(int k) => (int)Math.Round((a >> k & 255) * (1 - t) + (b >> k & 255) * t) << k;
        return channel(16) | channel(8) | channel(0);
    }
}

// One logical text buffer. A wide character consumes two cells.
internal sealed class Grid
{
    public const int W = 136, H = 44;
    public bool HighContrast { get; set; }
    public readonly record struct Cell(char Glyph, int Fg, int Bg, byte Span);
    public readonly Cell[] Cells = new Cell[W * H];
    public static int Width(char c) => c < 0x100 || c is >= '\u2500' and <= '\u259f' ? 1 : 2;
    public static int Width(string s) => s.Sum(c => Width(c));
    public static string Cut(string s, int max)
    {
        if (Width(s) <= max) return s;
        int i = 0, n = 0;
        while (i < s.Length && n + Width(s[i]) <= max - 2) n += Width(s[i++]);
        return max < 2 ? "" : s[..i] + "…";
    }
    public static IEnumerable<string> Lines(string s, int width)
    {
        int n = 0;
        var line = new StringBuilder();
        for (int i = 0; i < s.Length; i++)
        {
            char c = s[i];
            // Keep words intact in space-separated translations. Long tokens and CJK
            // still use cell widths so a word can never push text past the panel.
            if (Loc.Language != "Japanese" && c == ' ' && n > 0)
            {
                int end = i + 1;
                while (end < s.Length && s[end] is > ' ' and <= '~') end++;
                if (end > i + 1 && end - i - 1 <= width && n + end - i > width)
                {
                    yield return line.ToString();
                    line.Clear();
                    n = 0;
                    continue;
                }
            }
            // Keep Japanese punctuation with its preceding glyph when a line wraps.
            bool beforePunctuation = Loc.Language == "Japanese" && n > 0 && i + 1 < s.Length &&
                s[i + 1] is '。' or '、' or '」' or '』' or '）' or '！' or '？' &&
                n + Width(c) + Width(s[i + 1]) > width;
            if (c == '\n' || n + Width(c) > width || beforePunctuation)
            {
                yield return line.ToString();
                line.Clear();
                n = 0;
            }
            if (c != '\n') { line.Append(c); n += Width(c); }
        }
        if (line.Length != 0) yield return line.ToString();
    }
    public void Clear(int bg = Ink.Void) => Array.Fill(Cells, new(' ', Ink.Paper, bg, 1));
    public void Put(int x, int y, char c, int fg, int bg = -1, int span = 1)
    {
        if (x < 0 || y < 0 || x + span > W || y >= H) return;
        int i = y * W + x;
        if (bg < 0) bg = Cells[i].Bg;
        if (Cells[i].Span == 0 && x > 0) Cells[i - 1] = new(' ', fg, Cells[i - 1].Bg, 1);
        if (Cells[i].Span == 2 && x + 1 < W) Cells[i + 1] = new(' ', fg, Cells[i + 1].Bg, 1);
        Cells[i] = new(c, fg, bg, (byte)span);
        if (span == 2) Cells[i + 1] = new('\0', fg, bg, 0);
    }
    public void Print(int x, int y, string s, int fg = Ink.Paper, int bg = -1, int width = W)
    {
        // Map objects and lighting use Put directly and keep their original colors.
        if (HighContrast) fg = fg switch { Ink.Dim => Ink.Paper, Ink.Faint => Ink.Sky, _ => fg };
        int end = Math.Min(W, x + width);
        foreach (var c in s)
        {
            int n = Width(c);
            if (x + n > end) break;
            Put(x, y, c, fg, bg, n); x += n;
        }
    }
    public void Center(int x, int y, int w, string s, int fg = Ink.Paper, int bg = -1)
    {
        s = Cut(s, w); Print(x + (w - Width(s)) / 2, y, s, fg, bg);
    }
    public int Paragraph(int x, int y, int w, string s, int fg = Ink.Paper, int rows = 20)
    {
        foreach (string line in Lines(s, w).Take(rows)) Print(x, y++, line, fg);
        return y;
    }
    public void Fill(int x, int y, int w, int h, int bg)
    {
        for (int j = y; j < y + h; j++) for (int i = x; i < x + w; i++) Put(i, j, ' ', Ink.Paper, bg);
    }

}

// Blit only changed cells. GDI gives us precise cell advances and system Japanese font support.
internal sealed class Display : IDisposable
{
    [DllImport("gdi32.dll")] static extern IntPtr SelectObject(IntPtr dc, IntPtr obj);
    [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr obj);
    [DllImport("gdi32.dll")] static extern uint SetTextColor(IntPtr dc, int c);
    [DllImport("gdi32.dll")] static extern uint SetBkColor(IntPtr dc, int c);
    [DllImport("gdi32.dll")] static extern uint SetTextAlign(IntPtr dc, uint a);
    [DllImport("gdi32.dll", CharSet = CharSet.Unicode)]
    static extern bool ExtTextOutW(IntPtr dc, int x, int y, uint options, ref Rect bounds, string str, uint count, IntPtr dx);
    [StructLayout(LayoutKind.Sequential)] struct Rect { public int L, T, R, B; }
    readonly Grid.Cell[] last = new Grid.Cell[Grid.W * Grid.H];
    readonly Dictionary<char, string> cache = [];
    readonly IntPtr latin, japan;
    public readonly Bitmap Image;
    public int Size { get; }
    static int Bgr(int rgb) => ((rgb & 255) << 16) | (rgb & 0xff00) | (rgb >> 16);
    public Display(int size)
    {
        Size = size;
        Image = new Bitmap(size * Grid.W, size * 2 * Grid.H, PixelFormat.Format32bppRgb);
        using var en = new Font("Consolas", size * 1.76f, FontStyle.Bold, GraphicsUnit.Pixel);
        using var jp = new Font("BIZ UDゴシック", size * 1.83f, GraphicsUnit.Pixel);
        latin = en.ToHfont(); japan = jp.ToHfont();
    }
    public void Render(Grid g)
    {
        using Graphics gr = Graphics.FromImage(Image);
        var dc = gr.GetHdc();
        var old = SelectObject(dc, latin);
        SetTextAlign(dc, 6); // top center
        bool usingJp = false;
        try
        {
            for (int i = 0; i < last.Length; i++)
            {
                var c = g.Cells[i];
                if (c == last[i]) continue;
                last[i] = c;
                if (c.Span == 0) continue;
                // BIZ UD Gothic substitutes a dot for the two-way stair glyph.
                bool jp = c.Glyph >= 0x100 && c.Glyph != '↕' && Grid.Width(c.Glyph) == 2;
                if (jp != usingJp) { SelectObject(dc, jp ? japan : latin); usingJp = jp; }
                int x = i % Grid.W * Size, y = i / Grid.W * Size * 2;
                Rect rect = new() { L = x, T = y, R = x + Size * c.Span, B = y + Size * 2 };
                SetBkColor(dc, Bgr(c.Bg)); SetTextColor(dc, Bgr(c.Fg));
                if (!cache.TryGetValue(c.Glyph, out var s)) cache[c.Glyph] = s = c.Glyph.ToString();
                ExtTextOutW(dc, (x + rect.R) / 2, y, 6, ref rect, s, 1, IntPtr.Zero);
            }
        }
        finally { SelectObject(dc, old); gr.ReleaseHdc(dc); }
    }
    public void Dispose() { Image.Dispose(); DeleteObject(latin); DeleteObject(japan); }
}
