using System.Xml.Linq;

namespace Resanagia;

public enum FishingWater { Sea, River, Pond }

public readonly record struct FishingContext(FishingWater Water, int Seed, int X, int Y, int Year, int Day,
    int Minute, int SkillLevel, int Dexterity, string RodId, string BaitId);

/// <summary>Optional class on a Fishing.xml Water. Weight is called once per local species on a real cast.</summary>
public abstract class Fishing_Behavior : DefinitionBehavior
{
    public virtual int Weight(FishingContext context, WildFood fish, int weight) => weight;
    public virtual void OnCaught(Game game, Actor angler, Item fish, FishingContext context) { }
}

internal static partial class Fishing
{
    sealed record Pool(int Chance, int DefaultWeight, Dictionary<string, int> Weights, Fishing_Behavior? Behavior);
    static readonly Dictionary<FishingWater, Pool> waters = [];
    static readonly HashSet<string> rods = [], baits = [];
    static readonly HashSet<Biome> pondBiomes = [];
    static int pondChance, radius, perLevel, perDexterity, minChance, maxChance;
    static int orderChance, minCount, maxCount, goldPerFish;
    internal static int OrderGoodwill { get; private set; }
    static string skillId = "";
    internal static int MinTiles { get; private set; }
    internal static SkillDefinition Skill => SkillDefinitions.Action(skillId);

    internal static void Load()
    {
        XElement root = XmlData.Root("Fishing.xml", "Fishing");
        root.Only("skill", "minTiles", "perLevel", "perDexterity", "minChance", "maxChance");
        skillId = root.Required("skill");
        if (!ModApi.ActionSkills.Contains(skillId)) throw root.Error($"釣り技能「{skillId}」が見つかりません。");
        MinTiles = root.Number("minTiles", 1, 1024);
        perLevel = root.Number("perLevel", 0, 100);
        perDexterity = root.Number("perDexterity", 0, 100);
        minChance = root.Number("minChance", 0, 100);
        maxChance = root.Number("maxChance", minChance, 100);
        rods.Clear();
        baits.Clear();
        pondBiomes.Clear();
        waters.Clear();
        orderChance = -1;
        foreach (var e in root.Elements())
        {
            if (e.Name != "Water" && e.HasElements) throw e.Error("子要素は Water にのみ指定できます。");
            switch (e.Name.LocalName)
            {
                case "Rod" or "Bait":
                    e.Only("id");
                    string id = e.Required("id");
                    if (!ItemDefinitions.All.TryGetValue(id, out var item) || item.Kind != Kind.Tool ||
                        rods.Contains(id) || baits.Contains(id))
                        throw e.Error($"釣り道具「{id}」は Tool ではないか、重複しています。");
                    (e.Name == "Rod" ? rods : baits).Add(id);
                    break;
                case "Ponds":
                    e.Only("biomes", "chance", "radius");
                    if (pondBiomes.Count > 0) throw e.Error("Ponds は一つだけ指定できます。");
                    foreach (var biome in e.Required("biomes").Split(' ', StringSplitOptions.RemoveEmptyEntries))
                        if (!BiomeData.TryParse(biome, out var key) || !pondBiomes.Add(key))
                            throw e.Error($"池のバイオーム「{biome}」が不明か重複しています。");
                    pondChance = e.Number("chance", 0, 100);
                    radius = e.Number("radius", 2, 14);
                    break;
                case "Water":
                    e.Only("id", "chance", "defaultWeight", "class");
                    var water = e.Choice<FishingWater>("id");
                    Dictionary<string, int> weights = [];
                    foreach (var fish in e.Elements())
                    {
                        fish.Only("name", "weight");
                        if (fish.Name != "Fish" || fish.HasElements) throw fish.Error("Fish を指定してください。");
                        string name = fish.Required("name");
                        if (!Cooking.IsFish(name) || !weights.TryAdd(name, fish.Number("weight", 0, 10000)))
                            throw fish.Error($"魚「{name}」が Cooking.xml にないか重複しています。");
                    }
                    if (!waters.TryAdd(water, new(e.Number("chance", 0, 100), e.Number("defaultWeight", 0, 10000),
                            weights, ModHooks.Bind<Fishing_Behavior>(e))))
                        throw e.Error($"水域「{water}」が重複しています。");
                    break;
                case "Delivery":
                    e.Only("chance", "minCount", "maxCount", "goldPerFish", "goodwill");
                    if (orderChance >= 0) throw e.Error("Delivery は一つだけ指定できます。");
                    orderChance = e.Number("chance", 0, 100);
                    minCount = e.Number("minCount", 1, 99);
                    maxCount = e.Number("maxCount", minCount, 99);
                    goldPerFish = e.Number("goldPerFish", 1, 10000);
                    OrderGoodwill = e.Number("goodwill", 0, 100);
                    break;
                default: throw e.Error("未知の釣り設定です。");
            }
        }
        if (rods.Count == 0 || baits.Count == 0 || pondBiomes.Count == 0 || orderChance < 0 ||
            waters.Count != Enum.GetValues<FishingWater>().Length)
            throw root.Error("Rod・Bait・Ponds・Delivery と Sea・River・Pond の Water が必要です。");
    }

    // Sector-local coordinates keep ponds independent of exploration order and the live RNG.
    internal static bool IsPond(int seed, Biome biome, int x, int y)
    {
        if (!pondBiomes.Contains(biome)) return false;
        uint roll = WorldGen.Sample(seed ^ 0x4f6345, x >> 7, y >> 7);
        if (roll % 100 >= pondChance) return false;
        int dx = (x & 127) - 16 - (int)((roll >> 8) % 96);
        int dy = (y & 127) - 16 - (int)((roll >> 16) % 96);
        return dx * dx + 2 * dy * dy <= radius * radius;
    }
}
