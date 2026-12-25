using static Resanagia.Ink;

namespace Resanagia;

internal sealed partial class Adventure
{
    static readonly string[] TitleItems = [Loc.T("UI.Title.Continue"), Loc.T("UI.Title.NewWorld"), Loc.T("UI.Title.Museum"),
        Loc.T("Mods.Title"), Loc.T("UI.Title.Options"), Loc.T("UI.Title.Help"), Loc.T("UI.Title.Exit")];

    public void Draw(Grid c)
    {
        c.HighContrast = Settings.HighContrast;
        c.Clear();
        if (prompt != null)
        {
            c.Print(12, 18, prompt.Title, Gold);
            c.Print(12, 24, Loc.T("UI.Screens.DrawCreate.10"), Dim);
        }
        else if (signEditor != null)
        {
            c.Print(26, 18, Loc.T("UI.Screens.Draw.13"), Gold);
            c.Print(26, 20, Loc.T("UI.Screens.Draw.14"), Dim);
            c.Print(26, 26, Loc.T("UI.Screens.Draw.15"), Aqua);
        }
        else switch (page)
        {
            case Page.Title: DrawTitle(c); break;
            case Page.Create: DrawCreate(c); break;
            case Page.Log: DrawLog(c); break;
            case Page.Mods: DrawMods(c); break;
            case Page.Museum: DrawMuseum(c); break;
            case Page.Atlas: DrawAtlas(c); break;
            case Page.Floors: DrawFloors(c); break;
            case Page.Actions: DrawActions(c); break;
            case Page.Pause: DrawPause(c); break;
            case Page.Options: DrawOptions(c); break;
            case Page.List: DrawList(c); break;
            case Page.Dead: DrawGrave(c); break;
            case Page.End: DrawEnding(c); break;
            default: Field(c); break;
        }
        if (notice.Length > 0)
        {
            c.Fill(0, 42, Grid.W, 1, Ink.Void);
            c.Center(0, 42, Grid.W, notice, Sun);
        }
    }

    void DrawTitle(Grid c)
    {
        c.Center(0, 7, Grid.W, "LEGENDS OF RESANAGIA", Gold);
        c.Center(0, 9, Grid.W, Loc.T("UI.Title.Subtitle", Program.Release), Dim);
        for (int i = 0; i < TitleItems.Length; i++)
        {
            int y = 14 + i * 2;
            MenuLetters.Mark(c, 51, y, i, cursor == i);
            c.Print(57, y, TitleItems[i], i == 0 && !store.Exists ? Faint : i == cursor ? Aqua : Paper);
        }
        c.Center(0, 33, Grid.W, Loc.T("Mods.TitleKeys"), Dim);
    }

    static readonly string[] Crown =
    [
        @"                    O",
        @"       +           / \           +",
        @"           o      /   \      o",
        @"          / \    / <*> \    / \",
        @"O        /   \  /       \  /   \        O",
        @"|\      /  .  \/    .    \/  .  \      /|",
        @" \`.__.'  / \      / \      / \  `.__.'/",
        @"  \      < o >    < O >    < o >      /",
        @"   \______\_/______\_/______\_/______/",
        @"   |  *    o    *   o   *    o    *  |",
        @"   |_________________________________|",
        @"    '==============================='",
    ];

    void DrawEnding(Grid c)
    {
        int left = (Grid.W - Crown.Max(s => s.Length)) / 2;
        for (int row = 0; row < Crown.Length; row++)
        {
            int x = left;
            foreach (char ch in Crown[row])
                c.Put(x++, 3 + row, ch, ch switch
                {
                    'O' => Coral, 'o' => Aqua, '*' or '+' => White,
                    '<' or '>' or '=' => Sun, _ => Gold
                });
        }
        c.Center(0, 17, Grid.W, Loc.T("UI.Victory"), Sun);
        var story = Scenarios.Current(g);
        c.Center(0, 20, Grid.W, $"{story.Glyph}  {Loc.T(story.Title)}", Gold);
        c.Center(0, 23, Grid.W, Loc.T(story.Speech), White);
        c.Center(0, 26, Grid.W, Loc.T(story.Ending), Aqua);
        c.Center(0, 29, Grid.W, Loc.T("UI.Screens.Draw.08", P.Name, g.Name), Paper);
        EndChoices(c, false);
    }

    void EndChoices(Grid c, bool died)
    {
        c.Print(47, 34, "A) " + Loc.T(died ? "UI.Screens.Draw.11" : "UI.Screens.Draw.10"), Aqua);
        c.Print(47, 36, "B) " + Loc.T("UI.Screens.Draw.12"), Dim);
    }

    const int ListRows = 26;
    bool confirming;
    sealed record Row(string Name, string Text, Action? Choose = null, int Color = Paper, bool ItemOnly = false);
    List<Row> rows = [];
    string title = "", hint = "";
    Action? back, toggle;
    void CloseMenu() { inspectingDetails = false; page = Page.Play; }
    void Open(string name, IEnumerable<Row> items, Action? cancel = null, int selected = 0, string footer = "", Action? tab = null)
    {
        var entries = items.ToList();
        if (entries.Count == 0) entries.Add(new(Loc.T("UI.Screens.Open.01"), Loc.T("UI.Screens.Open.02"), null, Dim));
        confirming = false;
        rows = entries; title = name; cursor = Math.Clamp(selected, 0, rows.Count - 1);
        detailOffset = detailPage = 0;
        page = Page.List; back = cancel ?? CloseMenu; toggle = tab; hint = footer;
    }
    void Confirm(string heading, string warning, Action yes, Action? no = null)
    {
        Action cancel = no ?? CloseMenu;
        Open(heading, [new(Loc.T("UI.Screens.Confirm.01"), warning, cancel), new(Loc.T("UI.Screens.Confirm.02"), warning, yes, Coral)], cancel);
        confirming = true;
    }
    int detailOffset, detailPage;
    const int DetailWidth = 59, DetailHeight = 26;
    static bool IsGearHeading(string line) =>
        line.StartsWith('＝') && line.EndsWith('＝') || line.StartsWith("= ") && line.EndsWith(" =");

    static IEnumerable<string[]> WrapDetails(string text)
    {
        var lines = Grid.Lines(text.TrimEnd(), DetailWidth).ToArray();
        int start = 0;
        while (lines.Length - start > DetailHeight)
        {
            // Keep a resistance list with its scope when a long item spills over.
            int end = start + DetailHeight;
            int heading = Array.FindLastIndex(lines, end, DetailHeight, IsGearHeading);
            if (heading > start) end = heading;
            yield return lines[start..end];
            start = end;
        }
        if (start < lines.Length) yield return start == 0 ? lines : lines[start..];
    }

    Row? preparedRow;
    string[][] detailPages = [];
    string[][] DetailPages(Row row)
    {
        if (ReferenceEquals(row, preparedRow)) return detailPages;
        preparedRow = row;
        // A translated paragraph, a MOD or a shop's extra notes can take more
        // space than the original page. Wrap by display cells before paging.
        detailPages = row.ItemOnly || row.Text.Contains('\f')
            ? row.Text.Split('\f').SelectMany(WrapDetails).ToArray()
            : [];
        return detailPages;
    }
    int TabStep { get; set; } = 1;
    int LetterRow(Keys k)
    {
        if (confirming && k is Keys.Y or Keys.N) return k == Keys.Y ? 1 : 0;
        int first = MenuLetters.Start(cursor, ListRows);
        int index = MenuLetters.Index(k, Math.Min(ListRows, rows.Count - first));
        return index < 0 ? -1 : first + index;
    }

    void MenuKey(Keys k, bool shift)
    {
        if (k is >= Keys.A and <= Keys.Z)
        {
            int row = LetterRow(k);
            if (row < 0) return;
            if (cursor != row) detailPage = 0;
            cursor = row;
            k = Keys.Enter;
        }
        var pages = DetailPages(rows[cursor]);
        if (pages.Length > 1 && k is Keys.Left or Keys.Right or Keys.NumPad4 or Keys.NumPad6)
        {
            detailPage = Cycle(detailPage + Direction(k).X, pages.Length);
            return;
        }
        if (pages.Length > 0 && shift && k is Keys.PageUp or Keys.PageDown)
        {
            detailPage = Math.Clamp(detailPage + (k == Keys.PageUp ? -1 : 1), 0, pages.Length - 1);
            return;
        }
        if (inspectingDetails && rows.Count == 1 && Direction(k).Y != 0)
        {
            detailOffset = Math.Max(0, detailOffset + Direction(k).Y);
            return;
        }
        if (shift && k is Keys.PageUp or Keys.PageDown)
        {
            detailOffset = Math.Max(0, detailOffset + (k == Keys.PageUp ? -12 : 12));
            return;
        }
        detailOffset = 0;
        int dy = Direction(k).Y;
        if (k == Keys.Escape) { back?.Invoke(); return; }
        if (k is Keys.Tab or Keys.Left or Keys.Right)
        {
            TabStep = k == Keys.Left || k == Keys.Tab && shift ? -1 : 1;
            toggle?.Invoke();
            return;
        }
        if (k is Keys.Enter or Keys.Space)
        {
            if (rows[cursor].Choose is { } select) { MenuSignal(); select(); }
            return;
        }
        int previous = cursor;
        if (k == Keys.Home) cursor = 0;
        if (k == Keys.End) cursor = rows.Count - 1;
        if (k is Keys.PageUp or Keys.PageDown) cursor = Math.Clamp(cursor + (k == Keys.PageDown ? ListRows : -ListRows), 0, rows.Count - 1);
        if (dy != 0) cursor = Cycle(cursor + dy, rows.Count);
        if (cursor != previous) detailPage = 0;
    }

    void DrawList(Grid c)
    {
        var current = rows[cursor];
        int first = MenuLetters.Start(cursor, ListRows);
        int count = Math.Min(ListRows, rows.Count - first);
        int gap = count > 13 ? 1 : 2;
        c.Print(6, 3, Grid.Cut(title, 100), Gold);
        c.Print(110, 3, $"{cursor + 1,6} / {rows.Count}", Dim);
        for (int j = 0; j < count; j++)
        {
            int i = first + j, y = 7 + j * gap;
            var row = rows[i];
            MenuLetters.Mark(c, 6, y, j, i == cursor);
            c.Print(11, y, Grid.Cut(row.Name, 53), i == cursor && row.Color == Paper ? Aqua : row.Color);
        }
        var pages = DetailPages(current);
        if (pages.Length > 0)
        {
            detailPage = Math.Clamp(detailPage, 0, pages.Length - 1);
            var lines = pages[detailPage];
            for (int j = 0; j < lines.Length; j++)
            {
                string line = lines[j];
                int color = confirming ? Sun : line.StartsWith('【') || line.StartsWith('[') ? Gold :
                    IsGearHeading(line) ? Aqua :
                    j == 0 && detailPage == 0 ? (current.Color == Paper ? Aqua : current.Color) : Paper;
                c.Print(70, 7 + j, line, color);
            }
            if (pages.Length > 1)
                c.Print(70, 35, Loc.T("UI.Details.Page", detailPage + 1, pages.Length), Aqua);
        }
        else
        {
            int next = confirming ? 7 : c.Paragraph(70, 7, DetailWidth, current.Name, current.Color == Paper ? Aqua : current.Color, 4) + 1;
            if (current.Text.Length != 0 && !current.Name.EndsWith(current.Text, StringComparison.Ordinal))
            {
                var lines = Grid.Lines(current.Text, DetailWidth).ToArray();
                int space = 34 - next;
                detailOffset = Math.Clamp(detailOffset, 0, Math.Max(0, lines.Length - space));
                for (int j = 0; j < space && j + detailOffset < lines.Length; j++)
                    c.Print(70, next + j, lines[j + detailOffset], confirming ? Sun : Paper);
                if (lines.Length > space)
                    c.Print(70, 35, Loc.T("UI.Screens.DrawList.01", detailOffset + 1, detailOffset + space, lines.Length), Dim);
            }
        }
        if (hint.Length > 0) c.Print(6, 37, Grid.Cut(hint, 124), Aqua);
        bool selectable = current.Choose != null;
        string help = Loc.T("UI.Menu.Letters", MenuLetters.Range(count));
        if (selectable) help += Loc.T("UI.Menu.Accept");
        if (rows.Count > ListRows) help += Loc.T("UI.Menu.Pages");
        if (confirming) help += Loc.T("UI.Menu.Confirm");
        c.Print(6, 39, help + Loc.T("UI.Screens.DrawList.03"), Dim);
    }
}

