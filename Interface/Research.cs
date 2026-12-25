using static Resanagia.Ink;

namespace Resanagia;

internal sealed partial class Adventure
{
    string SupplyPlace(WorkshopPart part)
    {
        if (part.Id.StartsWith("plant-")) return "採取・栽培";
        if (g.Liquids.Find(l => l.Id == part.Id && l.Id != "water") is { } liquid)
            return $"{liquid.Source}・市場";
        return Workshops(Workshop.Suppliers(part));
    }

    static string SourceName(Liquid sample) => sample.Source == "草地" ? "草地（4～10時）" : sample.Source;

    void GatherLiquids()
    {
        var near = Discipline.Nearby(g).ToArray();
        Open("調薬の原料    /    液体の採取", g.Liquids.OrderByDescending(l => near.Any(s => s.Liquid == l)).Select(l =>
        {
            var spot = near.FirstOrDefault(s => s.Liquid == l);
            int count = P.Bag.Count(i => !Markets.Unpaid(i) && Discipline.Contents(g, i) == l);
            string label = Column(l.Name, 22) + (spot == null ? SourceName(l) : "採取可");
            string details = $"飲用時    {Flora.Amount(l.Effect, l.Power)}\n手持ち    {count} 本\n" +
                $"この液体から生まれた薬    {Discipline.Potions(g).Count(f => f.LiquidId == l.Id)} 種\n\n" +
                (l.Id == "water" ? "蒸留水は市場や魔法店で購入できる。" :
                $"同じ階の足元か隣の{SourceName(l)}で採れる。市場・魔法店でも買える。\n\n同じ場所では採食と再生待ちを共有する。再びくめるのは 288 ターン後。") +
                (spot == null ? "" : $"\n\n[Enter] ここで 1 本くむ  {Bearing(spot.X, spot.Y)}");
            return new Row(label, details, spot == null ? null : () => Act(() => Discipline.Collect(g, spot)), spot == null ? Paper : Aqua);
        }), CraftMenu);
    }

    void Herbarium(int tab = 0, int selected = 0)
    {
        string[] names = ["すべて", "作物", "薬草", "キノコ", "手持ち", "この土地", "固定種"];
        var held = P.Bag.Where(i => !Markets.Unpaid(i) && i.PlantId != "").ToLookup(i => i.PlantId);
        var research = g.Formulas.ToLookup(f => f.PlantId);
        var plants = g.Plants.Where(p => tab switch
        {
            0 => true,
            4 => held.Contains(p.Id),
            5 => p.Biomes.Contains(Here.Biome),
            6 => p.Fixed,
            _ => p.Type == names[tab]
        }).OrderByDescending(p => held.Contains(p.Id)).ThenByDescending(p => research.Contains(p.Id));
        Open($"植物図鑑    /    {names[tab]}    /    {g.Name}", plants.Select((p, n) =>
        {
            var inventory = held[p.Id];
            int count = inventory.Count(i => i.Kind == Kind.Seed);
            string label = Column(p.Name, 26) + Column(p.Type, 10) + (p.Fixed ? "固定種" : "固有種");
            string detail = Flora.Describe(p) + $"\n\n手持ち    種・種菌 {count}    収穫物 {inventory.Count(i => i.Kind == Kind.Food)}" +
                $"\n研究    薬 {research[p.Id].Count(f => !f.Spell)}    呪文 {research[p.Id].Count(f => f.Spell)}" +
                (research.Contains(p.Id) ? "\n[Enter] この種から生まれた研究へ" : "");
            return new Row(label, detail, !research.Contains(p.Id) ? null : () => PlantResearch(p, tab, n),
                p.Touch > 0 || p.Airborne ? Coral : p.Type == "キノコ" ? Sun : Moss);
        }), CraftMenu, selected, "[Tab] 作物 / 薬草 / キノコ / 手持ち / 土地 / 固定種", () => Herbarium(Cycle(tab + TabStep, names.Length)));
    }

    void PlantResearch(Plant plant, int tab, int n) =>
        Open(plant.Name + "    /    薬と呪文の発見", g.Formulas.Where(f => f.PlantId == plant.Id).Select(f =>
            ResearchRecord(f, () => PlantResearch(plant, tab, n))), () => Herbarium(tab, n));

    string ResearchNotes(Formula f)
    {
        var parent = g.Formulas.Find(r => r.Id == f.Parent);
        string town = g.Site(f.SiteId)?.Name ?? "失われた工房";
        string known = f.Spell ? KnowsSpell(f.Name) ? "習得済" :
            P.Blueprints.Contains("spell-" + f.Name) ? "製本可" : "未習得" :
            P.Blueprints.Contains(f.Id) || Discipline.Spells(g).Any(s => s.PlantId == f.PlantId &&
                s.LiquidId == f.LiquidId && KnowsSpell(s.Name)) ? "調薬可" : "製法未習得";
        string plant = g.Plants.Exists(p => p.Id == f.PlantId) ? Discipline.Materials(g, f) : "";
        return $"{f.Year}年    {town}    {known}\n{plant}\n\n" +
            (parent == null ? "" : $"先行研究   {parent.Year}年\n{parent.Name}\n\n") +
            Discipline.Describe(f) + "\n\n" + (f.Spell ? "魔法店・魔術師ギルドで本を探そう。" :
            "市場・魔法店で製法を学べる。飲むときは滞在効果が出ない。投げると周囲の味方にも作用する。");
    }

    Row ResearchRecord(Formula f, Action cancel) =>
        new($"{f.Year,4}年   {(f.Spell ? "術" : "薬")}   {f.Name}", ResearchNotes(f) + "\n\n[Enter] 研究の系譜を見る",
            () => ResearchLine(f, cancel), f.Spell ? Aqua : Moss);

    void ResearchLine(Formula selected, Action cancel)
    {
        List<Row> line = [];
        var seen = new HashSet<string>();
        for (Formula? f = selected; f != null && seen.Add(f.Id); f = g.Formulas.Find(x => x.Id == f.Parent))
        {
            line.Add(new($"{f.Year,4}年   {f.Name}", ResearchNotes(f), null, f.Spell ? Aqua : Moss));
        }
        if (g.Plants.Find(p => p.Id == selected.PlantId) is { } plant)
            line.Add(new("原料    " + plant.Name, Flora.Describe(plant), null, Gold));
        if (g.Liquids.Find(l => l.Id == selected.LiquidId) is { } liquid)
            line.Add(new("液体    " + liquid.Name, SourceName(liquid) + "\n" + Flora.Amount(liquid.Effect, liquid.Power), null, Sky));
        Open("薬と呪文の系譜    /    " + selected.Name, line, cancel);
    }
}
