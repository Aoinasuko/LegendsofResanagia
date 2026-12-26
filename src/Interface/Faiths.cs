using static Resanagia.Ink;

namespace Resanagia;

internal sealed partial class Adventure
{
    string DivineName(God god) => god.Title + " " + (succession ? g.GodNames[god.Id] : god.Name(int.Parse(Value(SeedField))));

    static string FaithDetails(God god, int points = 0)
    {
        var gifts = god.Likes.Select(ItemPrefixes.KindName).Concat(god.Items.Select(id => ItemDefinitions.All[id].Label));
        string Line(string label, int step) => Loc.T("Faith.Line", label, Faiths.Bonus(points, step), step);
        var stats = god.Stats.Select(kv => Line(Stats.Label(kv.Key), kv.Value));
        var skills = god.Skills.Select(kv => Line(Faiths.SkillLabel(kv.Key), kv.Value));
        return god.Description + "\n\n" + Loc.T("Faith.Wants", string.Join(" / ", gifts)) +
            "\n\n" + Loc.T("Faith.Header") + "\n" + string.Join("\n", stats) + "\n\n" + string.Join("\n", skills);
    }

    IEnumerable<Row> FaithInfo()
    {
        if (Faiths.Of(P) is not { } god) yield break;
        string label = Faiths.Name(g, god) + "   " + Loc.T("Faith.Level", P.Devotion);
        yield return new(label, Faiths.PrayerState(g) + "\n" + Loc.T("Faith.Help") + "\n\n" +
            FaithDetails(god, P.Devotion), null, Gold);
    }

    void Worship()
    {
        if (Here.FaithAltar is not { } id || !Faiths.ById.TryGetValue(id, out var god))
        {
            // A rebuffed prayer still advances the world by one tick, even at high speed.
            Act(() =>
            {
                if (!Faiths.Pray(g)) return false;
                Sim.Tick(g);
                return true;
            }, tick: false, prayer: true);
            return;
        }
        if (id == P.FaithId) { Offerings(CloseMenu); return; }
        string label = Loc.T("Faith.Convert", Faiths.Name(g, god));
        string warning = Loc.T("Faith.Warning", Faiths.WrathDuration);
        void Change() => Confirm(label, warning, () => Act(() => Faiths.ConvertAt(g, god)), CloseMenu);
        Open(Loc.T("Faith.Label"), [new Row(label, warning + "\n\n" + FaithDetails(god), Change, Coral)], CloseMenu);
    }

    void Offer(Item item, Action cancel)
    {
        int points = Faiths.Value(g, P, item);
        if (points == 0) { cancel(); return; }
        Confirm(Loc.T("Faith.Confirm", item.Label, points), Loc.T("Faith.Note"), () => Act(() => Faiths.Offer(g, P, item)), cancel);
    }

    void Offerings(Action cancel)
    {
        if (Faiths.Of(P) is not { } god) return;
        string name = Faiths.Name(g, god);
        string notes = FaithDetails(god, P.Devotion);
        var rows = new List<Row>();
        void Add(IEnumerable<Item> source, string location)
        {
            foreach (var (i, count) in Inventory.Stacks(source))
            {
                int points = Faiths.Value(g, P, i);
                if (points <= 0) continue;
                string stack = count > 1 ? $" ×{count}" : "";
                rows.Add(new($"{i.Label}{stack}   +{points}", notes, () => Offer(i, () => Offerings(cancel)), Gold,
                    Section: location, SortItem: i, SortCount: count));
            }
        }
        Add(P.Bag, Loc.T("Faith.Bag"));
        Add(g.Ground.Where(AtFeet), Loc.T("Faith.Ground"));
        if (rows.Count == 0) rows.Add(new(Loc.T("Faith.Empty"), notes, null, Dim));
        Open(name + "    " + Loc.T("Faith.Level", P.Devotion), rows, cancel);
    }
}
