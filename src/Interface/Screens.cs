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
            c.Print(2, 43, Loc.T("UI.Screens.DrawCreate.10"), Dim);
        }
        else if (signEditor != null)
        {
            c.Print(26, 18, Loc.T("UI.Screens.Draw.13"), Gold);
            c.Print(26, 20, Loc.T("UI.Screens.Draw.14"), Dim);
            c.Print(2, 43, Loc.T("UI.Screens.Draw.15"), Aqua);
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
        if (PendingInput) DrawPrompt(c);
    }

    void DrawTitle(Grid c)
    {
        c.Center(0, 7, Grid.W, "LEGENDS OF RESANAGIA", Gold);
        c.Center(0, 9, Grid.W, Loc.T("UI.Title.Subtitle", Program.Release), Dim);
        for (int i = 0; i < TitleItems.Length; i++)
        {
            int y = 14 + i;
            MenuLetters.Mark(c, 51, y, i, cursor == i);
            c.Print(57, y, TitleItems[i], i == 0 && !store.Exists ? Faint : i == cursor ? Aqua : Paper);
        }
        c.Center(0, 43, Grid.W, Loc.T("Mods.TitleKeys"), Dim);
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

    sealed record Row(string Name, string Text, Action? Choose = null, int Color = Paper,
        bool ItemOnly = false, string Section = "", string? Marker = null, string[]? PageNames = null, string? DetailName = null, bool Placeholder = false,
        Item? SortItem = null, int SortCount = 1, int? SortPrice = null, bool CompareGear = false, GearOption? Option = null);
    List<Row> rows = [];
    List<ListSlice> slices = [];
    string title = "", returnLabel = "";
    Action? back, toggle;
    int detailPage;
    int TabStep { get; set; } = 1;
    bool emptyList => rows[cursor].Placeholder;
    Dictionary<(string, int), int> listVisits = [];
    int SliceIndex => slices.FindIndex(s => cursor >= s.First && cursor < s.First + s.Count);
    void CloseMenu() { recallRequest = null; inspectingDetails = false; page = Page.Play; }

    void Open(string name, IEnumerable<Row> items, Action? cancel = null, int selected = 0, string footer = "", Action? tab = null)
    {
        var entries = items.ToList();
        if (entries.Count == 0) entries.Add(new(Loc.T("UI.Screens.Open.01"), "", null, Dim, Placeholder: true));
        originalRows = entries;
        canSort = entries.Any(r => r.SortItem != null);
        listReserved = entries.Any(Comparable) ? "X" : "";
        sorting = comparisonOpen = false;
        comparisonPage = 0;
        rows = OrderedRows();
        slices = Slices(rows, ListRows - listReserved.Length);
        listVisits = [];
        title = name;
        cursor = 0;
        if (selected != 0) FocusOriginal(selected);
        detailPage = 0;
        page = Page.List;
        back = cancel ?? CloseMenu;
        toggle = tab;
        returnLabel = back == ToTitle ? footer : "";
    }

    Row? preparedRow;
    string[][] detailPages = [];
    string detailTitle = "";
    string[][] DetailPages(Row row)
    {
        if (ReferenceEquals(row, preparedRow)) return detailPages;
        preparedRow = row;
        string text = row.Text;
        detailTitle = row.DetailName ?? row.Name;
        int split = text.IndexOf('\n');
        if (row.ItemOnly && split > 0)
        {
            detailTitle = text[..split].Trim();
            text = text[(split + 1)..];
        }
        if (Grid.Width(detailTitle) > DetailWidth) text = detailTitle + "\n" + text;
        detailPages = SplitText(text, Comparable(row) ? ComparisonLine - 2 : DetailHeight);
        return detailPages;
    }

    int LetterRow(Keys k)
    {
        if (emptyList) return -1;
        var slice = slices[SliceIndex];
        int index = MenuLetters.Index(k, slice.Count, listReserved);
        return index < 0 ? -1 : slice.First + index;
    }

    void TurnList(Keys k, bool shift)
    {
        if (toggle == null && slices.Count == 1) return;
        int current = SliceIndex;
        TabStep = Step(k, shift);
        int next = current + TabStep;
        bool groupJump = k != Keys.Tab && (toggle != null || slices[0].GroupSize != rows.Count);
        listVisits[(title, current)] = cursor;
        if (toggle != null && (groupJump || next < 0 || next >= slices.Count))
        {
            // History and several indexes are built lazily, one category at a time.
            var visits = listVisits;
            toggle();
            if (page != Page.List) return;
            listVisits = visits;
            next = !groupJump && TabStep < 0 ? slices.Count - 1 : 0;
        }
        else if (groupJump)
        {
            int group = slices[current].GroupFirst;
            while (slices[Cycle(next, slices.Count)].GroupFirst == group) next += TabStep;
            next = Cycle(next, slices.Count);
            int first = slices[next].GroupFirst;
            next = slices.FindIndex(s => s.First == first);
        }
        else next = Cycle(next, slices.Count);
        var target = slices[next];
        cursor = Math.Clamp(listVisits.GetValueOrDefault((title, next), target.First), target.First, target.First + target.Count - 1);
        detailPage = 0;
    }

    void MenuKey(Keys k, bool shift)
    {
        if (k == Keys.Escape && comparisonOpen) { comparisonOpen = false; return; }
        if (k == Keys.X && listReserved.Length > 0)
        {
            comparisonOpen = Comparable(rows[cursor]) && !comparisonOpen;
            comparisonPage = 0;
            return;
        }
        if (k == Keys.Escape) { back?.Invoke(); return; }
        if (IsTurn(k)) { TurnList(k, shift); comparisonOpen = false; return; }
        if (emptyList) return;
        var slice = slices[SliceIndex];
        int before = cursor;
        if (k is >= Keys.A and <= Keys.Z)
        {
            int row = LetterRow(k);
            if (row < 0) return;
            cursor = row;
            k = Keys.Enter;
        }
        else if (Direction(k).X != 0 && Direction(k).Y == 0)
        {
            if (comparisonOpen) comparisonPage = Cycle(comparisonPage + Direction(k).X, ComparisonFor(rows[cursor]).Pages.Length);
            else detailPage = Cycle(detailPage + Direction(k).X, DetailPages(rows[cursor]).Length);
            return;
        }
        else cursor = MoveRow(k, cursor, slice.First, slice.Count);
        if (cursor != before)
        {
            detailPage = comparisonPage = 0;
            if (!Comparable(rows[cursor])) comparisonOpen = false;
        }
        if (k is not (Keys.Enter or Keys.Space) || rows[cursor].Choose is not { } select) return;
        MenuSignal();
        var previous = (title, cursor, detailPage, listVisits, comparisonOpen, comparisonPage);
        var parent = rows;
        select();
        if (page != Page.List || ReferenceEquals(parent, rows) || back == null || back == CloseMenu) return;
        var cancel = back;
        back = () =>
        {
            cancel();
            if (page != Page.List || title != previous.title) return;
            listVisits = previous.listVisits;
            var old = parent[previous.cursor];
            if (old.SortItem != null)
            {
                int kept = rows.FindIndex(r => r.SortItem == old.SortItem && r.Name == old.Name);
                if (kept >= 0) cursor = kept;
            }
            if (rows[cursor].Name == old.Name)
            {
                detailPage = Math.Min(previous.detailPage, DetailPages(rows[cursor]).Length - 1);
                comparisonOpen = previous.comparisonOpen && Comparable(rows[cursor]);
                comparisonPage = previous.comparisonPage;
            }
        };
    }

    void DrawList(Grid c)
    {
        int index = SliceIndex;
        var slice = slices[index];
        var current = rows[cursor];
        int count = emptyList ? 0 : slice.Count;
        string group = slice.Name.Length > 0 ? slice.Name : Ui("Entries");
        if (canSort && sortBy != ItemOrder.Original) group = SortName(sortBy, descending) + "  " + group;
        ListHead(c, title, group, index + 1, slices.Count, emptyList ? 0 : cursor + 1 - slice.GroupFirst,
            emptyList ? 0 : slice.GroupSize);
        for (int j = 0; j < count; j++)
        {
            int i = slice.First + j;
            var row = rows[i];
            ListLine(c, j, row.Name, i == cursor, row.Color, listReserved, row.Marker);
        }
        if (emptyList) c.Print(2, 2, current.Name, Dim);
        if (sorting) { DrawSort(c); return; }
        var pages = DetailPages(current);
        detailPage = Math.Clamp(detailPage, 0, pages.Length - 1);
        string? section = current.PageNames?.ElementAtOrDefault(detailPage);
        if (section == null && current.ItemOnly && detailPage > 0)
            section = Ui(pages[detailPage].Contains(Loc.T("ItemPage.History")) ? "Origin" : "Effects");
        var comparison = Comparable(current) ? ComparisonFor(current) : null;
        bool expanded = comparisonOpen && comparison != null;
        if (expanded) DrawComparison(c, comparison!);
        else
        {
            ReadPane(c, emptyList ? Ui("Empty") : detailTitle, pages, detailPage, current.Color, section);
            if (comparison != null) DrawSummary(c, comparison);
        }
        bool groups = toggle != null || slice.GroupSize != rows.Count;
        string extra = comparison == null ? "" : Ui(expanded ? "Collapse" : "Compare");
        if (canSort) extra = (extra + "  " + Ui("Sort")).Trim();
        Guide(c, count, (expanded ? comparison!.Pages.Length : pages.Length) > 1,
            slices.Count > 1 || groups, current.Choose != null, listReserved, extra,
            groups: groups, backLabel: expanded ? Ui("Fold") : returnLabel);
    }
}
