using static Resanagia.Ink;

namespace Resanagia;

internal sealed partial class Adventure
{
    const int ComparisonLine = 26, LocalTint = 0xffeb68;
    sealed record GearOption(Item Item, Actor Wearer, WearSlot Slot);
    sealed record CompareLine(string Text, int Color = Paper, GearChange? Values = null);
    sealed record Comparison(string Title, string Slot, GearPreview Preview, CompareLine[][] Pages);

    bool comparisonOpen;
    int comparisonPage;
    Row? comparisonRow;
    Comparison? comparisonCache;

    static bool Comparable(Row row) => row.Option != null ||
        row.CompareGear && row.SortItem?.Kind is Kind.Weapon or Kind.Armor;

    GearOption DefaultOption(Item item)
    {
        var wearer = Gear.Slot(item) == WearSlot.Pet ? NearbyPets().FirstOrDefault() ?? P : P;
        var slot = Gear.Equipped(wearer).Contains(item) ? Gear.WornAt(wearer, item) : Gear.PreferredSlot(wearer, item);
        return new(item, wearer, slot);
    }

    Comparison ComparisonFor(Row row)
    {
        if (ReferenceEquals(comparisonRow, row)) return comparisonCache!;
        var (item, wearer, slot) = row.Option ?? DefaultOption(row.SortItem!);
        Item? old = Gear.At(wearer, slot);
        bool remove = old == item;
        var preview = GearComparison.Evaluate(g, wearer, item, slot, remove);
        string target = (wearer == P ? "" : wearer.Name + "  ") +
            (Gear.TwoHands(item) ? Gear.SlotLabel(wearer, item) : Gear.Label(slot));
        var lines = new List<CompareLine>();
        void Text(string text, int color = Paper)
        {
            foreach (var line in Grid.Lines(text, DetailWidth))
                if (!string.IsNullOrWhiteSpace(line)) lines.Add(new(line, color));
        }
        Text(Loc.T("ListUI.EquippedNow", old?.Label ?? Ui("Vacant")), Dim);
        Text(Loc.T("ListUI.EquippedNext", remove ? Ui("Vacant") : item.Label), White);
        if (preview.Problem is { } why)
            Text(why, Gold);
        else
        {
            void Section(string heading, IEnumerable<GearChange> changes)
            {
                var list = changes.ToArray();
                if (list.Length == 0) return;
                lines.Add(new(Ui(heading), Gold));
                foreach (var change in list)
                {
                    string label = change.Label + (change.Part == null ? "" : "  " + change.Part);
                    var wrapped = Grid.Lines(label, 31).ToArray();
                    for (int j = 0; j < wrapped.Length; j++)
                        lines.Add(new(wrapped[j], change.Part == null ? Paper : LocalTint,
                            j == 0 ? change : null));
                }
            }
            Section("Combat", [new(Ui("Power"), preview.AttackBefore, preview.AttackAfter),
                new(Ui("Guard"), preview.DefenseBefore, preview.DefenseAfter)]);
            Section("Stats", preview.Modifiers);
            Section("Global", preview.Resistances.Where(r => r.Part == null));
            Section("Local", preview.Resistances.Where(r => r.Part != null));
            if (preview.Resistances.Length == 0) Text(Ui("SameResist"), Dim);
            Text(Ui("Powers"), Gold);
            if (preview.Abilities.Length == 0) Text(Ui("None"), Dim);
            foreach (var ability in preview.Abilities)
                Text(Ui(ability.Change switch { > 0 => "Added", < 0 => "Removed", _ => "Kept" }) +
                    "  " + ability.Detail, DeltaInk(ability.Change));
        }
        const int perPage = DetailHeight - 1;
        var pages = new List<CompareLine[]>();
        for (int at = 0; at < lines.Count;)
        {
            int count = Math.Min(perPage, lines.Count - at);
            if (at + count < lines.Count && lines[at + count - 1].Color == Gold) count--;
            pages.Add(lines.GetRange(at, count).ToArray());
            at += count;
        }
        comparisonRow = row;
        return comparisonCache = new(Ui(remove ? "AfterRemove" : "AfterEquip"), target, preview, pages.ToArray());
    }

    static int DeltaInk(int value) => value > 0 ? Moss : value < 0 ? Coral : Paper;
    static string Delta(int value) => value.ToString("+0;-0;0");
    static void DrawSummary(Grid c, Comparison comparison)
    {
        var data = comparison.Preview;
        c.Print(69, ComparisonLine, new string('─', DetailWidth), Line);
        c.Center(69, 27, DetailWidth, comparison.Title, Aqua);
        c.Print(117, 27, Grid.Cut(comparison.Slot, 17), Dim);
        if (data.Problem is { } message)
        {
            c.Paragraph(69, 29, DetailWidth, message, Gold, 14);
            return;
        }

        c.Print(69, 29, Ui("Combat"), Dim);
        c.Print(90, 29, Ui("Resist"), Dim);
        c.Print(100, 29, Ui("Full"), Dim);
        c.Print(106, 29, Ui("Part"), LocalTint);
        c.Print(114, 29, Ui("Powers"), Dim);
        void Rating(int y, string label, int before, int after)
        {
            int change = after - before;
            string value = after + (change == 0 ? "" : " " + Delta(change));
            int space = Math.Max(0, 19 - value.Length);
            c.Print(69, y, Grid.Cut(label, space), Paper);
            c.Print(69 + Math.Min(space + 1, 9), y, value, DeltaInk(change), width: 20);
        }
        Rating(30, Ui("Power"), data.AttackBefore, data.AttackAfter);
        Rating(31, Ui("Guard"), data.DefenseBefore, data.DefenseAfter);
        const int rowsPerColumn = 12;
        static int Show(int count, int limit) => count > limit ? limit - 1 : count;
        void Tail(int x, int y, int n) => c.Print(x, y, Loc.T("ListUI.MoreCount", n), Dim, width: 19);
        if (data.Modifiers.Length > 0)
        {
            c.Print(69, 33, Ui("Stats"), Dim, width: 20);
            int n = Show(data.Modifiers.Length, 9);
            for (int j = 0; j < n; j++)
            {
                var mod = data.Modifiers[j];
                string value = Delta(mod.Delta) + mod.Unit;
                c.Print(69, 34 + j, Grid.Cut(mod.Label, 18 - value.Length), Paper);
                c.Print(88 - value.Length, 34 + j, value, DeltaInk(mod.Delta));
            }
            if (n < data.Modifiers.Length) Tail(69, 34 + n, data.Modifiers.Length - n);
        }
        var elements = data.Resistances.GroupBy(r => r.Label).ToArray();
        if (elements.Length == 0) c.Print(90, 30, Ui("Unchanged"), Dim);
        int shown = Show(elements.Length, rowsPerColumn);
        for (int j = 0; j < shown; j++)
        {
            var group = elements[j];
            c.Print(90, 30 + j, Grid.Cut(group.Key, 9), Paper);
            if (group.FirstOrDefault(r => r.Part == null) is { } global)
                c.Print(100, 30 + j, Delta(global.Delta), DeltaInk(global.Delta), width: 5);
            var local = group.Where(r => r.Part != null).Select(r => r.Delta).Distinct().ToArray();
            if (local.Length > 0)
                c.Print(106, 30 + j, Grid.Cut(string.Join("/", local.Select(Delta)), 7), LocalTint);
        }
        if (shown < elements.Length) Tail(90, 30 + shown, elements.Length - shown);
        if (data.Abilities.Length == 0) c.Print(114, 30, Ui("None"), Dim);
        int abilities = Show(data.Abilities.Length, rowsPerColumn);
        for (int j = 0; j < abilities; j++)
        {
            var entry = data.Abilities[j];
            string sign = entry.Change switch { > 0 => "+ ", < 0 => "- ", _ => "  " };
            c.Print(114, 30 + j, sign + Grid.Cut(entry.Label, 18), DeltaInk(entry.Change));
        }
        if (abilities < data.Abilities.Length) Tail(114, 30 + abilities, data.Abilities.Length - abilities);
    }

    void DrawComparison(Grid c, Comparison comparison)
    {
        comparisonPage = Math.Min(comparisonPage, comparison.Pages.Length - 1);
        c.Print(69, 0, Grid.Cut(Ui("Comparison") + "  /  " + comparison.Slot, DetailWidth), Aqua);
        c.Print(69, 1, Loc.T("ListUI.Details", comparisonPage + 1, comparison.Pages.Length), Dim);
        if (comparison.Preview.Problem == null)
        {
            c.Print(101, 1, Ui("Before"), Dim);
            c.Print(113, 1, Ui("After"), Dim);
            c.Print(125, 1, Ui("Diff"), Dim);
        }
        int y = 2;
        foreach (var line in comparison.Pages[comparisonPage])
        {
            c.Print(69, y, line.Text, line.Color, width: DetailWidth);
            if (line.Values is { } v)
            {
                c.Print(101, y, v.Before + v.Unit, Dim, width: 11);
                c.Print(113, y, v.After + v.Unit, White, width: 11);
                c.Print(125, y, Delta(v.Delta) + v.Unit, v.Part != null ? LocalTint : DeltaInk(v.Delta), width: 9);
            }
            y++;
        }
    }
}
