using System.Xml.Linq;

namespace Resanagia;

internal sealed class EcologyRule
{
    internal readonly string Id, EggItem;
    internal readonly bool Hunt, NestEggs, Household, Courtship, SeedPairs;
    internal readonly int RaidChance, RaidRadius, RaidMin, RaidMax, PatrolChance, NestRadius;
    internal readonly int EggInterval, Incubation, BreedChance, PregnancyMin, PregnancyMax, PopulationLimit, Range;
    internal readonly string[] Partners;

    internal EcologyRule(XElement e)
    {
        e.Only("id", "hunt", "household", "courtship", "partners", "seedPairs", "raidChance", "raidRadius", "raidMin",
            "raidMax", "patrolChance", "nestRadius", "eggInterval", "eggItem", "incubation", "nestEggs", "breedChance",
            "pregnancyMin", "pregnancyMax", "populationLimit", "range");
        Id = e.Required("id");
        Hunt = e.Flag("hunt");
        Household = e.Flag("household");
        Courtship = e.Flag("courtship");
        SeedPairs = e.Flag("seedPairs");
        Partners = ((string?)e.Attribute("partners") ?? "").Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        RaidChance = e.IntOr("raidChance", 0, 0, 100);
        RaidRadius = e.IntOr("raidRadius", 1500, 1, Game.W);
        RaidMin = e.IntOr("raidMin", 2, 2, 32);
        RaidMax = e.IntOr("raidMax", Math.Max(RaidMin, 5), RaidMin, 32);
        PatrolChance = e.IntOr("patrolChance", 0, 0, 100);
        NestRadius = e.IntOr("nestRadius", 6, 1, 64);
        NestEggs = e.Flag("nestEggs");
        EggInterval = e.IntOr("eggInterval", 0, 0, 1200);
        Incubation = e.IntOr("incubation", EggInterval > 0 ? 4 : 0, EggInterval > 0 ? 1 : 0, 1200);
        EggItem = e.Attribute("eggItem") == null ? "egg" : e.Required("eggItem");
        BreedChance = e.IntOr("breedChance", 0, 0, 100);
        PregnancyMin = e.IntOr("pregnancyMin", 3, 1, 1200);
        PregnancyMax = e.IntOr("pregnancyMax", Math.Max(10, PregnancyMin), PregnancyMin, 1200);
        PopulationLimit = e.IntOr("populationLimit", 6, 1, 100);
        Range = e.IntOr("range", 12, 1, 64);
        if (EggInterval > 0 && (!ItemDefinitions.All.TryGetValue(EggItem, out var egg) || egg.Kind != Kind.Food))
            throw e.Error($"{EggItem} は食べられる卵のベースアイテムにしてください。");
        if (EggInterval > 0 && BreedChance > 0 || EggInterval == 0 && (NestEggs || Incubation > 0))
            throw e.Error("産卵と胎生の設定を確認してください。");
        if (Courtship && Partners.Length == 0) throw e.Error("求愛相手の種族を指定してください。");
    }
}

internal static partial class Ecology
{
    static readonly Dictionary<string, EcologyRule> rules = [];

    internal static void Load()
    {
        rules.Clear();
        var root = XmlData.Root("Ecology.xml", "Ecology");
        root.Only();
        foreach (var e in root.Elements())
            if (e.Name != "Rule" || e.HasElements || !rules.TryAdd(e.Required("id"), new(e)))
                throw e.Error("生態は一意の id を持つ Rule で指定してください。");
    }

    internal static EcologyRule Rule(XElement e, string id) => rules.GetValueOrDefault(id)
        ?? throw e.Error($"生態「{id}」は未定義です。");

    internal static EcologyRule? Of(Actor a) => Family.Definition(a)?.Ecology;
}
