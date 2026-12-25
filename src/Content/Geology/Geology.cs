using System.Globalization;
using System.Xml.Linq;

namespace Resanagia;

internal sealed record Deposit(WorkshopPart Part, string Name, int MinZ, int MaxZ, int Low, int High,
    Biome[] Biomes, int Weight, int Color)
{
    public char? Mark { get; init; }
    public int Yield { get; init; } = 100;
    public char Glyph => Mark ?? (Part.Material.Group switch { "gem" => '◆', "metal" => 'R', "wood" => '♣', _ => '^' });
    public bool Ore => Part.Material.Group == "metal";
    public bool Fits(Tile top, int z) => z >= MinZ && z <= MaxZ && top.Height >= Low && top.Height <= High &&
        (Biomes.Length == 0 || Biomes.Contains(top.Biome));

    public Item Gather(Game g)
    {
        var item = Part.Create(g);
        if (Ore)
        {
            item.BaseId = "ore-" + Part.Id;
            item.Name = item.Appearance = Name;
            item.Effect = $"[1] 金床で精錬すると{Part.Name}になる。";
            item.Weight = item.Weight * 3 / 2;
            item.Price = Math.Max(1, item.Price - 1);
        }
        return item;
    }
}

internal static partial class Mining
{
    sealed record Layer(int Density, int Magma);
    static readonly Dictionary<int, Layer> strata = [];
    static readonly List<Deposit> trees = [], rocks = [], veins = [];
    static int span;

    public static IEnumerable<Deposit> Minerals => veins;
    public static int LavaChance(int z) => strata[z].Magma;

    public static void Load()
    {
        FlowRules.Read(XmlData.Root("Flow.xml", "Flow"));
        var root = XmlData.Root("Geology.xml", "Geology");
        foreach (string id in new[] { Axe, Shovel, Pick })
            if (ItemDefinitions.All.GetValueOrDefault(id)?.Kind != Kind.Tool)
                throw root.Error($"Items.xml に道具「{id}」が必要です。");
        Read(root);
    }

    internal static void Read(XElement root)
    {
        root.Only("span");
        span = root.Number("span", 1, 24);
        veins.Clear(); rocks.Clear(); trees.Clear(); strata.Clear();
        foreach (var e in root.Elements())
        {
            if (e.HasElements) throw e.Error("子要素は指定できません。");
            int min = e.Name == "Tree" ? 0 : e.Number("minZ", Game.MinZ, 0);
            int max = e.Name == "Tree" ? 0 : e.Number("maxZ", min, 0);
            if (e.Name == "Layer")
            {
                e.Only("minZ", "maxZ", "density", "magma");
                var layer = new Layer(e.Number("density", 0, 100), e.Number("magma", 0, max >= -1 ? 0 : 90));
                for (int z = min; z <= max; z++)
                    if (!strata.TryAdd(z, layer)) throw e.Error($"{Game.LevelName(z)}で地層が重なります。");
                continue;
            }
            string group = e.Name.LocalName switch
            {
                "Ore" => "metal",
                "Gem" => "gem",
                "Rock" => "stone",
                "Tree" => "wood",
                _ => throw e.Error("Layer、Ore、Gem、Rock、Tree を指定してください。")
            };
            if (group == "wood") e.Only("material", "weight", "biomes", "minHeight", "maxHeight", "yield", "glyph");
            else e.Only("material", "name", "weight", "minZ", "maxZ", "minHeight", "maxHeight", "biomes", "color", "yield", "glyph");
            var part = Workshop.Parts.GetValueOrDefault(e.Required("material"));
            if (part?.Material.Group != group || part.Bench == "")
                throw e.Error($"Workshop.xml にある {group} の材質を指定してください。");
            int low = e.Attribute("minHeight") == null ? -100 : e.Number("minHeight", -100, 100);
            int high = e.Attribute("maxHeight") == null ? 100 : e.Number("maxHeight", low, 100);
            var biomes = e.Attribute("biomes") == null ? [] : e.Required("biomes")
                .Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)
                .Select(name => BiomeData.TryParse(name, out var key) ? key :
                    throw e.Error($"未知のバイオーム「{name}」です。")).Distinct().ToArray();
            int color = group == "wood" ? Ink.Moss : 0xa7acbb;
            if (e.Attribute("color") != null || group is "metal" or "gem")
            {
                var hex = e.Required("color");
                if (hex.Length != 6 || !int.TryParse(hex, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out color))
                    throw e.Error("color に RGB 6 桁の 16 進数を指定してください。");
            }
            string name = e.Attribute("name") != null || group == "metal" ? e.Required("name") : part.Material.Name;
            var collection = group == "wood" ? trees : group == "stone" ? rocks : veins;
            collection.Add(new(part, name, min, max, low, high, biomes, e.Number("weight", 1, 10000), color)
            {
                Yield = e.IntOr("yield", 100, 1, 1000),
                Mark = e.Attribute("glyph") == null ? null : e.Glyph()
            });
        }
        static bool Universal(Deposit d) => d.Biomes.Length == 0 && d.Low == -100 && d.High == 100;
        if (!trees.Any(Universal) || !veins.Any(v => v.Ore) || !veins.Any(v => !v.Ore))
            throw root.Error("全域の樹木と、鉱石・宝石それぞれの定義が必要です。");
        for (int z = Game.MinZ; z <= 0; z++)
            if (!strata.ContainsKey(z) || !rocks.Any(d => Universal(d) && z >= d.MinZ && z <= d.MaxZ))
                throw root.Error($"{Game.LevelName(z)}の地層か全域の母岩が未定義です。");
    }

    static Deposit? Choose(List<Deposit> candidates, Tile top, int z, uint value)
    {
        int total = 0;
        foreach (var d in candidates) if (d.Fits(top, z)) total += d.Weight;
        if (total == 0) return null;
        int roll = (int)(value % total);
        foreach (var d in candidates)
            if (d.Fits(top, z) && (roll -= d.Weight) < 0) return d;
        return null;
    }

    // The kind of mineral is shared over a patch. A separate, finer-grained
    // sample opens gaps in the deposit. Neither draw advances game time or RNG.
    internal static Deposit Stone(Game g, int x, int y, int z)
    {
        var top = g.At(x, y);
        int seed = unchecked(g.Seed + z * 14831);
        uint patch = WorldGen.Sample(seed ^ 0x66DA27, x / span, y / span);
        if (WorldGen.Sample(seed ^ 0x11B9, x, y) % 100 < strata[z].Density &&
            Choose(veins, top, z, patch) is { } mineral) return mineral;
        return Choose(rocks, top, z, patch ^ 0x75ae3789u)!;
    }

    internal static bool Magma(Game g, int x, int y, int z) =>
        WorldGen.Sample(unchecked(g.Seed ^ (z * 5209 + 9301)), x, y) % 100 < LavaChance(z);

    static Deposit Wood(Game g, int x, int y) =>
        Choose(trees, g.At(x, y), 0, WorldGen.Sample(g.Seed ^ 0x124C79, x, y))!;

    public static Deposit? Outcrop(Game g, int x, int y, int z)
    {
        if (z > 0 || !g.Inside(x, y, z)) return null;
        var tile = g.At(x, y, z);
        if (tile.Terrain != Terrain.Rock) return null;
        if (tile.SiteId != 0)
        {
            // Keep the authored boundary intact. Natural rock spurs within
            // underground caves can be extracted, never structural walls.
            if (z == 0 || g.Site(tile.SiteId) is not { Kind: SiteKind.Dungeon } cavern ||
                Math.Abs(cavern.X - x) >= 6 || Math.Abs(cavern.Y - y) >= 5) return null;
        }
        else if (z < 0 && !tile.Mine) return null;
        return Stone(g, x, y, z);
    }

    public static string Summary(Game g, int x, int y, int z)
    {
        if (g.At(x, y, z) is { Terrain: Terrain.Tree, SiteId: 0 } && z == 0)
            return Loc.T("Text.Geology.Summary.01", Wood(g, x, y).Name);
        if (Outcrop(g, x, y, z) is { } deposit) return Loc.T("Text.Geology.Summary.02", deposit.Name);
        return g.At(x, y, z).Mine ? Loc.T("Text.Geology.Summary.03") : "";
    }
}
