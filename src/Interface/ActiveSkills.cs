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
                text, use, Moss, Section: Loc.T("Skills.Actions"), DetailName: Loc.Label(skill.Name));
        Row ActionRow(Talent talent, Action use) => Skill(SkillDefinitions.Action(talent), TalentRow(talent).Text, use);

        yield return Skill(SkillDefinitions.Action(Talent.窃盗),
            ArcLines(ArcText("SkillConditions"), Loc.T("Theft.Help"), Loc.T("Theft.Limit", Inventory.Kg(Society.TheftLimit(P))),
                ArcText("TheftOutcome")), () => TheftMenu(() => Spells(first)));
        yield return ActionRow(Talent.探知, () => Act(() => Traps.Search(g)));
        yield return Skill(Fishing.Skill, ArcLines(ArcText("SkillConditions"), Loc.T("Fishing.Guide", Fishing.MinTiles)), FishingMenu);
        yield return ActionRow(Talent.農業, FarmingMenu);
        yield return ActionRow(Talent.料理, CookingMenu);
        yield return ActionRow(Talent.武器鍛冶, () => Patterns(Kind.Weapon));
        yield return ActionRow(Talent.防具鍛冶, () => Patterns(Kind.Armor));
        yield return ActionRow(Talent.製薬, () => Plans(Kind.Potion));
        yield return ActionRow(Talent.道具製作, () => Plans(Kind.Tool));
        yield return ActionRow(Talent.製本, () => Plans(Kind.Book));
    }

    void TheftMenu(Action back, Furnishing? focus = null)
    {
        if (focus != null)
        {
            // The workstation menu already selected the exact furnishing.
            TheftAt(focus.X, focus.Y, back, focus);
            return;
        }
        ChooseSquare(Loc.T("Theft.Name"), (x, y) => TheftAt(x, y, () => TheftMenu(back)), back);
    }

    void TheftAt(int x, int y, Action back, Furnishing? focus = null)
    {
        string title = Loc.T("Theft.Title", Talents.Level(P, Talent.窃盗));
        string limit = Loc.T("Theft.Limit", Inventory.Kg(Society.TheftLimit(P)));
        var sources = new List<Row>();
        void Add(string name, Actor? carrier, IEnumerable<Item> items, int color, string? origin = null)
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
                    bool worn = carrier != null && Gear.Equipped(carrier).Contains(item);
                    string place = carrier == null
                        ? origin ?? Loc.T("Theft.Ground")
                        : worn ? Gear.SlotLabel(carrier, item) : Loc.T("Theft.Bag");
                    var mirage = Illusion(item);
                    string label = mirage?.Name ?? item.Label;
                    string title = $"{place}  {mirage?.Glyph ?? Symbol(item)} {label}" + (count > 1 ? $" ×{count}" : "");
                    string weight = Inventory.Kg(Inventory.Mass(item));
                    string detail = $"{name}   {place}   {weight}\n{limit}";
                    void Ask() => Confirm(Loc.T("Theft.Confirm"),
                        $"{name}\n{place}  {label}   {weight}\n{Loc.T("Theft.Warning")}",
                        () => Act(() => Society.Steal(g, carrier, item)), () => Show(i));
                    string note = ArcLines(problem, detail);
                    return new Row(title, mirage == null ? ItemText(item, extra: note) : ArcLines(note, mirage.Value.Hint),
                        problem.Length == 0 ? Ask : null, problem.Length == 0 ? mirage?.Color ?? Hue(item) : Dim,
                        ItemOnly: mirage == null, Marker: worn ? "E" : "",
                        SortItem: mirage == null ? item : null, SortCount: count, CompareGear: mirage == null);
                });
                void Return()
                {
                    if (sources.Count == 1) back();
                    else Open(title, sources, back, index);
                }
                Open(Loc.T("Theft.Items", name), choices, Return, position);
            }
            sources.Add(new(name, limit, () => Show(0), color));
        }

        string place = P.Distance(x, y) == 0 ? Loc.T("UI.Actions.Add.01") : Bearing(x, y);
        if (focus == null)
            foreach (var npc in Visible(1).Where(a => a.X == x && a.Y == y))
                Add(TargetName(npc) + "   " + place, npc, Society.TheftItems(npc), Aqua);
        if (P.Distance(x, y) <= 1 && Sim.CanSee(g, x, y, P.Z))
        {
            if (Construction.At(g, x, y, P.Z) is { ShopOwnerId: > 0, StationItem: { } item } f &&
                (focus == null || focus == f))
            {
                var mirage = Illusion(item);
                string name = Loc.T("Theft.ShopStation", mirage?.Name ?? f.Name);
                Add($"{mirage?.Glyph ?? f.Glyph}   {name}   {place}", null, [item], mirage?.Color ?? f.Color,
                    Loc.T("Theft.Installed"));
            }
            if (focus == null)
                Add(Loc.T(g.At(x, y, P.Z).ShelfId != 0 ? "Theft.Shelf" : "Theft.Ground") + "   " + place,
                    null, g.Ground.Where(i => i.X == x && i.Y == y && i.Z == P.Z), Paper);
        }
        ResolveSquare(title, sources, back);
    }
}
