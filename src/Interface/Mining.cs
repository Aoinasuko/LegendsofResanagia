using static Resanagia.Ink;

namespace Resanagia;

internal sealed partial class Adventure
{
    void MiningMenu()
    {
        var choices = new List<Row>();
        choices.Add(new(Loc.T("UI.Mining.MiningMenu.01"), Loc.T("UI.Mining.MiningMenu.02"), StartDig, Moss));
        var anvil = Workshop.Benches["anvil"];
        bool near = Smithing.Available(g, anvil);
        foreach (var (ore, count) in Inventory.Stacks(P.Bag.Where(i => i.Identified && !Markets.Unpaid(i) && Mining.IsOre(i))))
        {
            string text = Loc.T("UI.Mining.MiningMenu.03", ore.Name, Workshop.Parts[ore.MaterialId].Name) +
                (near ? Loc.T("UI.Mining.MiningMenu.04") : Loc.T("UI.Mining.MiningMenu.05"));
            choices.Add(new(Loc.T("UI.Mining.MiningMenu.06", Markets.Tag(ore), ore.Name, count), text,
                near ? () => Act(() => Mining.Refine(g, ore)) : null, near ? Sky : Dim, SortItem: ore, SortCount: count));
        }
        string tools = string.Join("\n", new[] { Mining.Axe, Mining.Shovel, Mining.Pick }
            .Select(id => Column(ItemDefinitions.All[id].Name, 16) + (Mining.AvailableTool(P, id) == null ? Loc.T("UI.Mining.MiningMenu.07") : Loc.T("UI.Mining.MiningMenu.08"))));
        choices.Add(new(Loc.T("UI.Mining.MiningMenu.09"), tools +
            Loc.T("UI.Mining.MiningMenu.10") +
            Loc.T("UI.Mining.MiningMenu.11") +
            Loc.T("UI.Mining.MiningMenu.12"), null, Paper));
        choices.Add(new(Loc.T("UI.Mining.MiningMenu.13"), Loc.T("UI.Mining.MiningMenu.14"), MiningAtlas, Aqua));
        Open(Loc.T("UI.Mining.MiningMenu.15", Game.LevelName(P.Z), Talents.Level(P, Talent.伐採), Talents.Level(P, Talent.採掘)),
            choices, null, 0, Loc.T("UI.Mining.MiningMenu.16"), MiningAtlas);
    }

    void MiningAtlas()
    {
        var top = g.At(P.X, P.Y);
        string Where(Deposit d) => d.Biomes.Length == 0 ? Loc.T("UI.Mining.Where.01") : string.Join(Loc.T("UI.Mining.Where.02"), d.Biomes.Select(b => BiomeData.Of(b).Name));
        string Height(Deposit d) => (d.Low, d.High) switch
        {
            (-100, 100) => Loc.T("UI.Mining.Height.01"),
            (-100, _) => d.High + Loc.T("UI.Mining.Height.02"),
            (_, 100) => d.Low + Loc.T("UI.Mining.Height.03"),
            _ => d.Low + " ～ " + d.High
        };
        Open(Loc.T("UI.Mining.MiningAtlas.01", BiomeData.Of(top.Biome).Name, top.Height, Game.LevelName(P.Z)),
            Mining.Minerals.OrderByDescending(d => d.Fits(top, P.Z)).Select(d =>
            {
                bool fits = d.Fits(top, P.Z);
                string range = $"{Game.LevelName(d.MaxZ)} ～ {Game.LevelName(d.MinZ)}";
                string label = $"{d.Glyph}  {Column(d.Name, 16)}  {(fits ? Loc.T("UI.Mining.MiningAtlas.02") : "    ")}  {range}";
                string text = Loc.T("UI.Mining.MiningAtlas.03", range, Height(d), Where(d)) +
                    (fits ? Loc.T("UI.Mining.MiningAtlas.04") : Loc.T("UI.Mining.MiningAtlas.05")) +
                    "\n\n" + (d.Ore ? Loc.T("UI.Mining.MiningAtlas.06", d.Part.Name) : Loc.T("UI.Mining.MiningAtlas.07", d.Part.Name)) +
                    Loc.T("UI.Mining.MiningAtlas.08");
                return new Row(label, text, null, fits ? d.Color : Dim);
            }), MiningMenu, 0, Loc.T("UI.Mining.MiningAtlas.09"), MiningMenu);
    }
}
