using System.Xml.Linq;

namespace Resanagia;

public readonly record struct SpawnContext(int SiteId, SiteKind Kind, string Biome, int Tier, int X, int Y, int Z, int Minute, string Monster);
public abstract class Spawn_Behavior : DefinitionBehavior
{
    public virtual int Weight(Game game, SpawnContext context, int weight) => weight;
    public virtual void Placed(Game game, SpawnContext context, IReadOnlyList<Actor> group) { }
}

internal static class SpawnRules
{
    internal sealed record Rule(CreatureDefinition Type, SiteKind? Site, Biome? Habitat, int MinZ, int MaxZ,
        int Start, int End, int MinTier, int MaxTier, int Pack, int Limit, int Weight, Spawn_Behavior? Handler);

    static readonly List<Rule> rules = [];
    internal static readonly HashSet<CreatureDefinition> Managed = [];
    internal static int FloorsPerTier, CaveGuardians;
    internal static int FlasiaBeastChance, HerdMin, HerdMax;
    internal static int[] BeastWeights = [];
    static int defaultWeight;

    public static void Load(XElement root)
    {
        root.Only("floorsPerTier", "caveGuardians", "defaultWeight",
            "flasiaBeastChance", "nestWeight", "raiderWeight", "herdWeight", "nomadWeight", "herdMin", "herdMax");
        FlasiaBeastChance = root.IntOr("flasiaBeastChance", 6, 0, 100);
        BeastWeights = [root.IntOr("nestWeight", 40, 0, 10000), root.IntOr("raiderWeight", 10, 0, 10000),
            root.IntOr("herdWeight", 25, 0, 10000), root.IntOr("nomadWeight", 25, 0, 10000)];
        if (BeastWeights.Sum() == 0) throw root.Error("幻獣の生態の重みを一つ以上指定してください。");
        HerdMin = root.IntOr("herdMin", 3, 2, 12);
        HerdMax = root.IntOr("herdMax", Math.Max(5, HerdMin), HerdMin, 12);
        FloorsPerTier = root.Number("floorsPerTier", 1, 100);
        CaveGuardians = root.Number("caveGuardians", 0, 100);
        defaultWeight = root.Number("defaultWeight", 0, 100000);
        HashSet<string> ids = [];
        rules.Clear();
        Managed.Clear();
        foreach (var e in root.Elements())
        {
            e.Only("id", "monster", "site", "biome", "minZ", "maxZ", "start", "end", "minTier", "maxTier", "pack", "limit", "weight", "class");
            if (e.Name != "Spawn" || e.HasElements || !ids.Add(e.Required("id")) ||
                CreatureDefinitions.Find(e.Required("monster")) is not { Role: Role.Monster } type)
                throw e.Error("Spawn に重複しない ID と通常敵の名前が必要です。");
            int z = e.IntOr("minZ", Game.MinZ, Game.MinZ, Game.MaxZ);
            int tier = e.IntOr("minTier", 1, 1, 5);
            int limit = e.IntOr("limit", int.MaxValue, 1, 100000);
            if (rules.Any(r => r.Type == type && r.Limit != limit))
                throw e.Error("同種の出現上限 limit は統一してください。");
            SiteKind? site = e.Attribute("site") == null ? null : e.Choice<SiteKind>("site");
            if (site is not (null or SiteKind.Ruin or SiteKind.Fort or SiteKind.Tower or SiteKind.Dungeon))
                throw e.Error("通常敵が出現する建造物を指定してください。");
            Biome? habitat = e.Attribute("biome") == null ? null :
                BiomeData.TryParse(e.Required("biome"), out var b) ? b : throw e.Error("未知の biome です。");
            Managed.Add(type);
            rules.Add(new(type, site, habitat, z, e.IntOr("maxZ", Game.MaxZ, z, Game.MaxZ),
                e.IntOr("start", 0, 0, 23), e.IntOr("end", 24, 1, 24), tier, e.IntOr("maxTier", 5, tier, 5),
                e.IntOr("pack", 1, 1, 12), limit, e.Number("weight", 0, 10000), ModHooks.Bind<Spawn_Behavior>(e)));
        }
    }

    internal static (Rule? Rule, SpawnContext Context, int Count) Pick(Game g, Site site, int x, int y, int z, int tier)
    {
        if (rules.Count == 0) return default;
        var biome = g.At(site.X, site.Y).Biome;
        int hour = g.Minute / 60;
        var rng = ModApi.RandomFor(g, "Core.Spawns", site.Id, z);
        int total = defaultWeight;
        (Rule?, SpawnContext, int) choice = default;
        foreach (var rule in rules)
        {
            if (rule.Site != null && site.Kind != rule.Site || rule.Habitat != null && biome != rule.Habitat ||
                tier < rule.MinTier || tier > rule.MaxTier || z < rule.MinZ || z > rule.MaxZ ||
                (rule.Start <= rule.End ? hour < rule.Start || hour >= rule.End : hour < rule.Start && hour >= rule.End)) continue;
            int count = rule.Limit == int.MaxValue ? rule.Pack :
                Math.Min(rule.Pack, rule.Limit - g.Actors.Count(a => a.Alive && a.Species == rule.Type.Name));
            if (count <= 0) continue;
            var context = new SpawnContext(site.Id, site.Kind, BiomeData.Of(biome).Id, tier, x, y, z, g.Minute, rule.Type.Name);
            int weight = rule.Weight;
            if (rule.Handler is { } handler && ModHooks.Enabled(handler))
            {
                try { weight = Math.Clamp(handler.Weight(g, context, weight), 0, 10000); }
                catch (Exception error) { ModHooks.Failed(g, handler, error); }
            }
            total += weight;
            if (weight > 0 && rng.Next(total) < weight) choice = (rule, context, count);
        }
        return choice;
    }
}
