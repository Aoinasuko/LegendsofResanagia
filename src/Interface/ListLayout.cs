using static Resanagia.Ink;

namespace Resanagia;

internal sealed partial class Adventure
{
    const int ListRows = 26, DetailWidth = 65, DetailHeight = 41;
    static string Ui(string name) => Loc.T("ListUI." + name);

    // A group can cross several pages. Numbers always refer to rows inside that group.
    readonly record struct ListSlice(int First, int Count, int GroupFirst, int GroupSize, string Name);
    static List<ListSlice> Slices(List<Row> entries, int capacity = ListRows)
    {
        var result = new List<ListSlice>();
        for (int at = 0, end; at < entries.Count; at = end)
        {
            string group = entries[at].Section;
            end = at + 1;
            while (end < entries.Count && entries[end].Section == group) end++;
            for (int i = at; i < end; i += capacity)
                result.Add(new(i, Math.Min(end - i, capacity), at, end - at, group));
        }
        return result;
    }

    static bool IsGearHeading(string line) =>
        line.StartsWith('＝') && line.EndsWith('＝') || line.StartsWith("= ") && line.EndsWith(" =");
    static bool Heading(string line) => IsGearHeading(line) || line.StartsWith('【') ||
        (line.StartsWith('[') && line.EndsWith(']'));

    static IEnumerable<string[]> WrapDetails(string text, int height = DetailHeight)
    {
        var lines = Grid.Lines(text.Replace("\r", ""), DetailWidth)
            .Where(line => !string.IsNullOrWhiteSpace(line)).ToArray();
        int start = 0;
        string[] prefix = [];
        while (start < lines.Length)
        {
            int end = Math.Min(start + height - prefix.Length, lines.Length);
            string[] repeat = [];
            if (end < lines.Length && !Heading(lines[end]))
            {
                // Move a whole effect to the next page, or repeat its label for an oversized effect.
                int label = Array.FindLastIndex(lines, end - 1, end - start, Heading);
                if (label > start) end = label;
                else if (label == start) repeat = [lines[start]];
                else repeat = prefix;
            }
            yield return [.. prefix, .. lines[start..end]];
            start = end;
            prefix = repeat;
        }
    }

    static string[][] SplitText(string text, int height = DetailHeight)
    {
        var pages = text.Split('\f').SelectMany(part => WrapDetails(part, height)).ToArray();
        return pages.Length == 0 ? [[]] : pages;
    }

    static void ListHead(Grid c, string name, string group, int number, int total, int position, int count)
    {
        for (int y = 0; y < 43; y++) c.Put(67, y, '│', Faint);
        c.Print(2, 0, Grid.Cut(name, 64), Gold);
        string start = Loc.T("ListUI.List", number, total) + "  ";
        string tail = "  " + Loc.T("ListUI.Count", position, count);
        c.Print(2, 1, start + Grid.Cut(group.Trim(), 64 - Grid.Width(start + tail)) + tail, Dim);
    }

    static void ListLine(Grid c, int row, string name, bool selected, int color = Paper,
        string reserved = "", string? marker = null, int? letterIndex = null)
    {
        int y = row + 2, x = marker == null ? 6 : 8;
        if (selected) c.Print(2, y, ">", Aqua);
        c.Print(3, y, MenuLetters.Label(letterIndex ?? row, reserved), selected ? Aqua : Dim);
        if (marker != null) c.Print(6, y, marker, marker == "E" ? Moss : Gold);
        c.Print(x, y, Grid.Cut(name, 66 - x), selected && color == Paper ? Aqua : color);
    }

    static void ReadPane(Grid c, string name, string[][] pages, int index = 0, int color = Paper, string? section = null)
    {
        index = Math.Clamp(index, 0, pages.Length - 1);
        c.Print(69, 0, Grid.Cut(name, DetailWidth), color == Paper ? White : color);
        c.Print(69, 1, Loc.T("ListUI.Details", index + 1, pages.Length) + "  " +
            (section ?? Ui(index == 0 ? "Overview" : "More")), Aqua);
        int y = 2;
        foreach (var line in pages[index])
        {
            int sign = line.LastIndexOf(' ') + 1;
            bool signed = sign + 1 < line.Length && line[sign] is '+' or '-' && int.TryParse(line[(sign + 1)..], out _);
            c.Print(69, y++, line, Heading(line) ? Gold : signed ? line[sign] == '+' ? Moss : Coral : Paper);
        }
    }

    static void Guide(Grid c, int count, bool more, bool next, bool accept, string reserved = "",
        string extra = "", string backKey = "Back", bool groups = false, string backLabel = "")
    {
        var keys = new List<string>();
        if (count > 1) keys.Add(Ui("Move"));
        if (more) keys.Add(Ui("Read"));
        if (next) keys.Add(Ui("Next"));
        if (count > 0) keys.Add(Loc.T("ListUI.Pick", MenuLetters.Range(count, reserved)));
        if (accept) keys.Add(Ui("Decide"));
        if (extra.Length > 0) keys.Add(extra);
        keys.Add(backLabel.Length > 0 ? backLabel : Ui(backKey));
        if (groups && Grid.Width(string.Join("  ", keys)) + Grid.Width(Ui("Quick")) + 2 <= 132)
            keys.Insert(keys.Count - 1, Ui("Quick"));
        if (Grid.Width(string.Join("  ", keys)) > 132) keys.Remove(Ui("Move"));
        // Prioritize the navigation and cancel controls over potentially long MOD shortcuts.
        int extraIndex = extra.Length == 0 ? -1 : keys.IndexOf(extra);
        if (extraIndex >= 0 && Grid.Width(string.Join("  ", keys)) > 132)
        {
            keys.RemoveAt(extraIndex);
            int budget = 130 - Grid.Width(string.Join("  ", keys));
            if (budget > 2) keys.Insert(extraIndex, Grid.Cut(extra, budget));
        }
        c.Print(2, 43, string.Join("  ", keys), Aqua, width: 132);
    }

    readonly Dictionary<int, int> pageVisits = [];
    int TurnSimple(int current, int size, int count, int step)
    {
        if (count <= size) return current;
        pageVisits[current / size] = current;
        int next = Cycle(current / size + step, (count + size - 1) / size);
        return Math.Min(count - 1, pageVisits.GetValueOrDefault(next, next * size));
    }
    static bool IsTurn(Keys k) => k is Keys.Tab or Keys.PageDown or Keys.PageUp;
    static int Step(Keys k, bool shift) => k == Keys.PageUp || k == Keys.Tab && shift ? -1 : 1;
    static int MoveRow(Keys k, int current, int first, int count) => count == 0 ? 0 :
        k == Keys.Home ? first : k == Keys.End ? first + count - 1 :
        Math.Clamp(current + Direction(k).Y, first, first + count - 1);
}
