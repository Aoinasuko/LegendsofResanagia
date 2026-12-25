using System.Text.RegularExpressions;
using static Resanagia.Ink;

namespace Resanagia;

internal sealed partial class Adventure
{
    const int LogHeight = Grid.H - 4;
    (string Text, int Color)[] logRows = [];
    int logTop;

    // Some stored reports embed a location in prose. Resolve it when reading
    // the report, without changing the journal or rewriting sign inscriptions.
    [GeneratedRegex(@"\(([0-9]{1,5}), *([0-9]{1,5})(?:, *Z *([+-]?[0-9]{1,3}))?\)")]
    private static partial Regex RecordedPosition();

    string RecordText(string text)
    {
        if (!text.Contains('(') || text.StartsWith('【') || text.StartsWith("看板に「")) return text;
        return RecordedPosition().Replace(text, match =>
        {
            int x = int.Parse(match.Groups[1].Value), y = int.Parse(match.Groups[2].Value);
            string relative = P.Distance(x, y) == 0 ? "現在地" : "現在地から" + Bearing(x, y);
            string level = match.Groups[3].Success ? "  " + Game.LevelName(int.Parse(match.Groups[3].Value)) : "";
            return $"（{relative}{level}）";
        });
    }

    IEnumerable<(string Text, int Color)> LogLines(IEnumerable<string> messages)
    {
        foreach (var s in messages)
        {
            int color = s.Contains("ブレス") || s.Contains("→ あなた") ? Coral :
                s.Contains("証言") || s.Contains("手に入れた") ? Gold :
                s.Contains("回復") ? Moss : s == g.Messages[^1] ? White : Paper;
            foreach (var line in Grid.Lines(RecordText(s), 128)) yield return (line, color);
        }
    }

    void OpenLog()
    {
        logRows = LogLines(g.Messages).ToArray();
        logTop = Math.Max(0, logRows.Length - LogHeight);
        page = Page.Log;
    }

    void ScrollLog(Keys k)
    {
        if (LogKey(k) || k == Keys.Escape) { CloseMenu(); return; }
        int end = Math.Max(0, logRows.Length - LogHeight);
        logTop = Math.Clamp(k switch
        {
            Keys.PageUp => logTop - LogHeight,
            Keys.PageDown => logTop + LogHeight,
            Keys.Home => 0,
            Keys.End => end,
            _ => logTop + Direction(k).Y
        }, 0, end);
    }

    void DrawLog(Grid c)
    {
        c.Clear();
        c.Fill(0, 0, Grid.W, 1, Ink.Panel);
        c.Print(3, 0, "+  旅の記録", Gold);
        c.Print(25, 0, Date, Aqua);
        int count = Math.Min(LogHeight, logRows.Length);
        c.Print(100, 0, $"{(count == 0 ? 0 : logTop + 1),5} ～ {logTop + count,5} / {logRows.Length} 行", Dim);
        c.Rule(1, 1, Grid.W - 2);
        for (int i = 0; i < count; i++)
        {
            var (line, color) = logRows[logTop + i];
            c.Print(3, i + 2, line, color);
        }
        if (count == 0) c.Print(3, 3, "記録はまだありません。", Dim);
        if (logRows.Length > LogHeight)
        {
            int size = Math.Max(1, LogHeight * LogHeight / logRows.Length);
            int start = logTop * (LogHeight - size) / (logRows.Length - LogHeight);
            for (int y = 0; y < LogHeight; y++)
                c.Put(133, y + 2, y >= start && y < start + size ? '█' : '│', y >= start && y < start + size ? Aqua : Line);
        }
        c.Rule(1, 42, Grid.W - 2);
        c.Center(0, 43, Grid.W, "[↑↓] １行    [PgUp/Dn] １頁    [Home] 最古    [End] 最新    [/] 閉じる", Aqua);
    }
}
