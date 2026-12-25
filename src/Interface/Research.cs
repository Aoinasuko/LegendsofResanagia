using static Resanagia.Ink;

namespace Resanagia;

internal sealed partial class Adventure
{
    string SupplyPlace(WorkshopPart part)
    {
        if (part.Id.StartsWith("plant-")) return Loc.T("UI.Research.SupplyPlace.01");
        if (g.Liquids.Find(l => l.Id == part.Id && l.Id != "water") is { } liquid)
            return Loc.T("UI.Research.SupplyPlace.02", liquid.Source);
        return Workshops(Workshop.Suppliers(part));
    }

    static string SourceName(Liquid sample) => sample.Source == "草地" ? Loc.T("UI.Research.SourceName.01") : sample.Source;

    void GatherLiquids()
    {
        var near = Discipline.Nearby(g).ToArray();
        Open(Loc.T("UI.Research.GatherLiquids.01"), g.Liquids.OrderByDescending(l => near.Any(s => s.Liquid == l)).Select(l =>
        {
            var spot = near.FirstOrDefault(s => s.Liquid == l);
            int count = P.Bag.Count(i => !Markets.Unpaid(i) && Discipline.Contents(g, i) == l);
            string label = Column(l.Name, 22) + (spot == null ? SourceName(l) : Loc.T("UI.Research.GatherLiquids.02"));
            string details = Loc.T("UI.Research.GatherLiquids.03", Flora.Amount(l.Effect, l.Power), count) +
                Loc.T("UI.Research.GatherLiquids.04", Discipline.Potions(g).Count(f => f.LiquidId == l.Id)) +
                (l.Id == "water" ? Loc.T("UI.Research.GatherLiquids.05") :
                Loc.T("UI.Research.GatherLiquids.06", SourceName(l))) +
                (spot == null ? "" : Loc.T("UI.Research.GatherLiquids.07", Bearing(spot.X, spot.Y)));
            return new Row(label, details, spot == null ? null : () => Act(() => Discipline.Collect(g, spot)), spot == null ? Paper : Aqua);
        }), CraftMenu);
    }

    void Herbarium(int tab = 0, int selected = 0)
    {
        string[] types = ["作物", "薬草", "キノコ"];
        string[] names = [Loc.T("UI.Research.Herbarium.01"), Loc.T("UI.Research.Herbarium.02"), Loc.T("UI.Plant.Herb"), Loc.T("UI.Plant.Mushroom"), Loc.T("UI.Research.Herbarium.03"), Loc.T("UI.Research.Herbarium.04"), Loc.T("UI.Research.Herbarium.05")];
        var held = P.Bag.Where(i => !Markets.Unpaid(i) && i.PlantId != "").ToLookup(i => i.PlantId);
        var research = g.Formulas.ToLookup(f => f.PlantId);
        var plants = g.Plants.Where(p => tab switch
        {
            0 => true,
            4 => held.Contains(p.Id),
            5 => p.Biomes.Contains(Here.Biome),
            6 => p.Fixed,
            _ => p.Type == types[tab - 1]
        }).OrderByDescending(p => held.Contains(p.Id)).ThenByDescending(p => research.Contains(p.Id));
        Open(Loc.T("UI.Research.Herbarium.06", names[tab], g.Name), plants.Select((p, n) =>
        {
            var inventory = held[p.Id];
            int count = inventory.Count(i => i.Kind == Kind.Seed);
            int type = Array.IndexOf(types, p.Type);
            string label = Column(Loc.Label(p.Name), 26) + Column(type < 0 ? Loc.Label(p.Type) : names[type + 1], 10) + (p.Fixed ? Loc.T("UI.Research.Herbarium.05") : Loc.T("UI.Research.Herbarium.07"));
            bool known = PlantKnowledge.KnowsEffect(P, p);
            string detail = Flora.Describe(p, P) + Loc.T("UI.Research.Herbarium.08", count, inventory.Count(i => i.Kind == Kind.Food)) +
                Loc.T("UI.Research.Herbarium.09", research[p.Id].Count(f => !f.Spell), research[p.Id].Count(f => f.Spell)) +
                (known && research.Contains(p.Id) ? Loc.T("UI.Research.Herbarium.10") : "");
            return new Row(label, detail, !known || !research.Contains(p.Id) ? null : () => PlantResearch(p, tab, n),
                known && (p.Touch > 0 || p.Airborne) ? Coral : p.Type == "キノコ" ? Sun : Moss);
        }), CraftMenu, selected, Loc.T("UI.Research.Herbarium.11"), () => Herbarium(Cycle(tab + TabStep, names.Length)));
    }

    void PlantResearch(Plant plant, int tab, int n) =>
        Open(plant.Name + Loc.T("UI.Research.PlantResearch.01"), g.Formulas.Where(f => f.PlantId == plant.Id).Select(f =>
            ResearchRecord(f, () => PlantResearch(plant, tab, n))), () => Herbarium(tab, n));

    string ResearchNotes(Formula f)
    {
        var parent = g.Formulas.Find(r => r.Id == f.Parent);
        string town = g.Site(f.SiteId)?.Name ?? Loc.T("UI.Research.ResearchNotes.01");
        string known = f.Spell ? KnowsSpell(f.Name) ? Loc.T("UI.Research.ResearchNotes.02") :
            P.Blueprints.Contains("spell-" + f.Name) ? Loc.T("UI.Research.ResearchNotes.03") : Loc.T("UI.Research.ResearchNotes.04") :
            P.Blueprints.Contains(f.Id) || Discipline.Spells(g).Any(s => s.PlantId == f.PlantId &&
                s.LiquidId == f.LiquidId && KnowsSpell(s.Name)) ? Loc.T("UI.Research.ResearchNotes.05") : Loc.T("UI.Research.ResearchNotes.06");
        string plant = g.Plants.Exists(p => p.Id == f.PlantId) ? Discipline.Materials(g, f) : "";
        return Loc.T("UI.Research.ResearchNotes.07", f.Year, town, known, plant) +
            (parent == null ? "" : Loc.T("UI.Research.ResearchNotes.08", parent.Year, parent.Name)) +
            Discipline.Describe(f) + "\n\n" + (f.Spell ? Loc.T("UI.Research.ResearchNotes.09") :
            Loc.T("UI.Research.ResearchNotes.10"));
    }

    Row ResearchRecord(Formula f, Action cancel) =>
        new(Loc.T("UI.Research.ResearchRecord.03", f.Year, (f.Spell ? Loc.T("UI.Research.ResearchRecord.01") : Loc.T("UI.Research.ResearchRecord.02")), f.Name), ResearchNotes(f) + Loc.T("UI.Research.ResearchRecord.04"),
            () => ResearchLine(f, cancel), f.Spell ? Aqua : Moss);

    void ResearchLine(Formula selected, Action cancel)
    {
        List<Row> line = [];
        var seen = new HashSet<string>();
        for (Formula? f = selected; f != null && seen.Add(f.Id); f = g.Formulas.Find(x => x.Id == f.Parent))
        {
            line.Add(new(Loc.T("UI.Research.ResearchLine.01", f.Year, f.Name), ResearchNotes(f), null, f.Spell ? Aqua : Moss));
        }
        if (g.Plants.Find(p => p.Id == selected.PlantId) is { } plant)
            line.Add(new(Loc.T("UI.Research.ResearchLine.02") + plant.Name, Flora.Describe(plant, P), null, Gold));
        if (g.Liquids.Find(l => l.Id == selected.LiquidId) is { } liquid)
            line.Add(new(Loc.T("UI.Research.ResearchLine.03") + liquid.Name, SourceName(liquid) + "\n" + Flora.Amount(liquid.Effect, liquid.Power), null, Sky));
        Open(Loc.T("UI.Research.ResearchLine.04") + selected.Name, line, cancel);
    }
}
