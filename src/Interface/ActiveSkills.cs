using static Resanagia.Ink;

namespace Resanagia;

internal sealed partial class Adventure
{
    // List skills that the player can invoke directly. The N screen also
    // includes skills that work automatically during movement and combat.
    IEnumerable<Row> ActiveSkills(int first)
    {
        Row Skill(SkillDefinition skill, string text, Action use) =>
            new($"{Column(Loc.Label(skill.Name), 14)}Lv {skill.Level(P),2}    {skill.Progress(P)}",
                text, use, Moss, Section: Loc.T("Skills.Actions"));
        Row ActionRow(Talent talent, Action use) => Skill(SkillDefinitions.Action(talent), TalentRow(talent).Text, use);

        yield return ActionRow(Talent.窃盗, () => TheftMenu(() => Spells(first)));
        yield return ActionRow(Talent.探知, () => Act(() => Traps.Search(g)));
        yield return Skill(Fishing.Skill, Loc.T("Fishing.Guide", Fishing.MinTiles), FishingMenu);
        yield return ActionRow(Talent.農業, FarmingMenu);
        yield return ActionRow(Talent.料理, CookingMenu);
        yield return ActionRow(Talent.武器鍛冶, () => Patterns(Kind.Weapon));
        yield return ActionRow(Talent.防具鍛冶, () => Patterns(Kind.Armor));
        yield return ActionRow(Talent.製薬, () => Plans(Kind.Potion));
        yield return ActionRow(Talent.道具製作, () => Plans(Kind.Tool));
        yield return ActionRow(Talent.製本, () => Plans(Kind.Book));
    }

    void TheftMenu(Action back, int selected = 0)
    {
        string limit = Loc.T("Theft.Limit", Inventory.Kg(Society.TheftLimit(P)));
        string help = limit + "\n\n" + Loc.T("Theft.Help");
        var sources = new List<Row>();
        void Add(string name, Actor? carrier, IEnumerable<Item> items)
        {
            var offers = Inventory.Stacks(items).ToArray();
            if (offers.Length == 0) return;
            int index = sources.Count;
            void Show(int position)
            {
                var choices = offers.Select((offer, i) =>
                {
                    var (item, count) = offer;
                    string problem = Society.TheftProblem(g, carrier, item);
                    string place = carrier == null ? Loc.T("Theft.Ground") :
                        Gear.Equipped(carrier).Contains(item) ? Gear.SlotLabel(carrier, item) : Loc.T("Theft.Bag");
                    var mirage = Illusion(item);
                    string label = mirage?.Name ?? item.Label;
                    string title = $"{place}  {label}" + (count > 1 ? $" ×{count}" : "");
                    string weight = Inventory.Kg(Inventory.Mass(item));
                    string detail = $"{name}   {place}   {weight}\n{limit}";
                    void Ask() => Confirm(Loc.T("Theft.Confirm"),
                        $"{name}\n{place}  {label}   {weight}\n{Loc.T("Theft.Warning")}",
                        () => Act(() => Society.Steal(g, carrier, item)), () => Show(i));
                    return new Row(title, (problem.Length == 0 ? "" : problem + "\n") + detail +
                        "\n\n" + (mirage?.Hint ?? ItemText(item)), problem.Length == 0 ? Ask : null,
                        problem.Length == 0 ? Hue(item) : Dim, ItemOnly: true);
                });
                Open(Loc.T("Theft.Items", name), choices, () => TheftMenu(back, index), position);
            }
            sources.Add(new(name, help, () => Show(0), carrier == null ? Paper : Aqua));
        }

        foreach (var npc in Visible(1))
            Add(TargetName(npc) + "   " + Bearing(npc.X, npc.Y), npc, Society.TheftItems(npc));
        foreach (var group in g.Ground.Where(i => P.Distance(i.X, i.Y, i.Z) <= 1 && Sim.CanSee(g, i.X, i.Y, i.Z))
                     .GroupBy(i => (i.X, i.Y)).OrderBy(group => P.Distance(group.Key.X, group.Key.Y)))
        {
            var (x, y) = group.Key;
            string where = P.Distance(x, y) == 0 ? Loc.T("UI.Actions.Add.01") : Bearing(x, y);
            Add(Loc.T(g.At(x, y, P.Z).ShelfId != 0 ? "Theft.Shelf" : "Theft.Ground") + "   " + where, null, group);
        }
        if (sources.Count == 0) sources.Add(new(Loc.T("Theft.Empty"), help, null, Dim));
        Open(Loc.T("Theft.Title", Talents.Level(P, Talent.窃盗)), sources, back, selected);
    }
}
