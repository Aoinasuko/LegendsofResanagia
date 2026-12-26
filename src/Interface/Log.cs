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
            string relative = P.Distance(x, y) == 0 ? Loc.T("UI.Log.RecordText.01") : Loc.T("UI.Log.RecordText.02") + Bearing(x, y);
            string level = match.Groups[3].Success ? "  " + Game.LevelName(int.Parse(match.Groups[3].Value)) : "";
            return $"（{relative}{level}）";
        });
    }

    IEnumerable<(string Text, int Color)> LogLines(int limit = int.MaxValue)
    {
        // Scan from the end so repetitions don't crowd out older messages in the HUD.
        int end = g.Messages.Count;
        var rows = new Stack<(string Text, int Color)>();
        while (end > 0 && rows.Count < limit)
        {
            int start = end - 1;
            string s = g.Messages[start];
            while (start > 0 && g.Messages[start - 1] == s) start--;
            LogTone tone = g.MessageTones.Count == g.Messages.Count ? g.MessageTones[end - 1] : LogTone.Normal;
            int color = tone switch
            {
                LogTone.Danger => Coral, LogTone.Notice => Gold, LogTone.Recovery => Moss,
                _ when s.Contains("証言") || s.Contains("手に入れた") => Gold,
                _ when s.Contains("回復") => Moss,
                _ => end == g.Messages.Count ? White : Paper
            };
            string text = RecordText(s);
            if (end - start > 1) text = Loc.T("Battle.Repeat", text, end - start);
            foreach (var line in Grid.Lines(text, 128).Reverse())
            {
                rows.Push((line, color));
                if (rows.Count >= limit) break;
            }
            end = start;
        }
        return rows;
    }

    void OpenLog()
    {
        logRows = LogLines().ToArray();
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
        c.Print(3, 0, Loc.T("UI.Log.DrawLog.01"), Gold);
        c.Print(25, 0, Date, Aqua);
        int count = Math.Min(LogHeight, logRows.Length);
        c.Print(100, 0, Loc.T("UI.Log.DrawLog.02", (count == 0 ? 0 : logTop + 1), logTop + count, logRows.Length), Dim);
        for (int i = 0; i < count; i++)
        {
            var (line, color) = logRows[logTop + i];
            c.Print(3, i + 2, line, color);
        }
        if (count == 0) c.Print(3, 3, Loc.T("UI.Log.DrawLog.03"), Dim);
        c.Print(3, 43, Loc.T("UI.Log.DrawLog.04"), Aqua);
    }
}
