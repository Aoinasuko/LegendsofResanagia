using static Resanagia.Ink;

namespace Resanagia;

internal sealed partial class Adventure
{
    void CreationRows(List<Row> entries, int x, int y, ref int previous)
    {
        foreach (var item in P.Bag.Where(i => Smithing.IsBench(i) && !Markets.Unpaid(i) && i.Durability > 0).DistinctBy(i => i.BaseId))
        {
            var plan = Construction.Plans[item.BaseId];
            string reason = Construction.Obstruction(g, plan, x, y);
            entries.Add(new($"{plan.Glyph}   " + Loc.T("Station.Place", item.Label),
                reason == "" ? Loc.T("Station.Own") : reason,
                reason == "" ? () => Act(() => Workstations.Place(g, item, x, y)) : null, reason == "" ? plan.Color : Dim));
        }
        if (Construction.Styles.Count == 0 && !Workshop.Fixtures.Any(f => f.Learned(P))) return;
        // Every Design is free-standing floor furniture. A blocked tile stops
        // the whole group before the player is asked for a name.
        string blocked = Construction.Obstruction(g, Construction.Styles.Values.FirstOrDefault() ?? Workshop.Fixtures.First(), x, y);
        entries.Add(new(Loc.T("Creation.New"), blocked == "" ? Loc.T("Creation.Hint") : blocked,
            blocked == "" ? () => CreationBases(x, y) : null, blocked == "" ? Gold : Dim));
        foreach (var design in P.Designs)
        {
            if (P.LastDesign == design) previous = entries.Count;
            var def = ItemDefinitions.All[design.BaseId];
            string reason = blocked;
            if (reason == "" && !Creations.Stock(g, def).Any()) reason = Loc.T("Creation.Missing", def.Label);
            entries.Add(new($"{design.Style.Glyph}   {design.Name}", design.Description + "\n\n" +
                (reason == "" ? Loc.T("Creation.Repeat") : reason),
                reason == "" ? () => CreationMaterial(design, x, y, () => BuildAt(x, y)) : null,
                reason == "" ? design.Style.Color : Dim));
        }
    }

    void CreationBases(int x, int y)
    {
        var entries = new List<Row>();
        foreach (var def in P.KnownBases.Select(id => ItemDefinitions.All[id]).Where(Creations.Allowed).OrderBy(d => d.Label))
        {
            int count = Creations.Stock(g, def).Sum(i => i.Kind == Kind.Arrow ? i.ArrowCount : 1);
            entries.Add(new($"{def.Label}   ×{count}", count > 0 ? Loc.T("Creation.Hint") : Loc.T("Creation.Missing", def.Label),
                count > 0 ? () => CreationStyles(def, x, y) : null, count > 0 ? Paper : Dim));
        }
        StationCreationRows(entries, x, y);
        if (entries.Count == 0) entries.Add(new(Loc.T("Creation.Unknown"), Loc.T("Creation.Hint"), null, Dim));
        Open(Loc.T("Creation.Base"), entries.OrderBy(r => r.Choose == null), () => BuildAt(x, y));
    }

    void CreationStyles(ItemDef def, int x, int y)
    {
        var entries = new List<Row>();
        foreach (var style in Construction.Styles.Values)
        {
            string name = Creations.StyleName(style);
            string suggestion = Loc.T("Creation.Auto", def.Label, name);
            if (suggestion.Length > Creations.MaxName) suggestion = name;
            void Rename() => Prompt(Loc.T("Creation.Prompt", suggestion), "", Creations.MaxName, input =>
                CreationMaterial(new(def.Id, input.Length == 0 ? suggestion : input, style.Id), x, y, Rename),
                () => CreationStyles(def, x, y));
            entries.Add(new($"{style.Glyph}   {name}", style.Description, Rename, style.Color));
        }
        Open(Loc.T("Creation.Shape", def.Label), entries, () => CreationBases(x, y));
    }

    void CreationMaterial(FurnitureDesign design, int x, int y, Action cancel)
    {
        var stock = Inventory.Stacks(Creations.Stock(g, ItemDefinitions.All[design.BaseId])).ToArray();
        void Decide(Item item, Action back)
        {
            int minutes = Fieldwork.BuildTime(P, design.Style, MaterialDefinitions.Of(item)!) * Game.MinutesPerTurn;
            string cost = Loc.T(item.Kind == Kind.Arrow ? "Creation.Arrow" : "Creation.Consume", item.Label, minutes);
            string warning = cost + "\n\n" + design.Description + "\n\n" + ItemText(item, true);
            Confirm(Loc.T("Creation.Confirm", design.Name), warning, () => Act(() => Creations.Build(g, design, item, x, y), false), back);
        }
        if (stock.Length == 1) { Decide(stock[0].Item, cancel); return; }
        Open(Loc.T("Creation.Choose"), stock.Select(s => new Row(s.Item.Label, ItemText(s.Item, true),
            () => Decide(s.Item, () => CreationMaterial(design, x, y, cancel)), Hue(s.Item))), cancel);
    }
}
