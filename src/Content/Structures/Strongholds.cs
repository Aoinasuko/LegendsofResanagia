using System.Xml.Linq;

namespace Resanagia;

public partial class Site
{
    public string StrongholdId = "", ClanId = "";
    public char PackGlyph => Strongholds.Glyph(ClanId);
}

internal static class Strongholds
{
    internal enum Habitat { Cave, Ruin }
    sealed record Clan(string Id, string Name, char Glyph, CreatureDefinition[] Members);
    sealed record Pack(string Id, string Name, Habitat Kind, Clan[] Candidates, int Min, int Max, string Story);
    static readonly Dictionary<string, Clan> clans = [];
    static readonly Dictionary<string, Pack> packs = [];
    static int minCaves, maxCaves, minRuins, maxRuins;
    internal static IEnumerable<string> SaveKeys => packs.Keys.Select(id => "pack/" + id)
        .Concat(clans.Values.Select(c => $"clan/{c.Id}/{c.Glyph}"));
    internal static char Glyph(string id) => id == "" ? '\0' : clans[id].Glyph;

    internal static void Load(XElement root)
    {
        root.Only("minCaves", "maxCaves", "minRuins", "maxRuins");
        minCaves = root.Number("minCaves", 0, StructureCatalog.AspectCount);
        maxCaves = root.Number("maxCaves", minCaves, StructureCatalog.AspectCount);
        if (maxCaves * StructureCatalog.PackForms.Length > 400)
            throw root.Error("群れの洞窟は合計 400 か所までです。", "maxCaves");
        minRuins = root.Number("minRuins", 0, 1000);
        maxRuins = root.Number("maxRuins", minRuins, 1000);
        clans.Clear();
        packs.Clear();
        foreach (var e in root.Elements())
        {
            if (e.HasElements || e.Name.LocalName is not ("Clan" or "Pack")) throw e.Error("Clan または Pack を指定してください。");
            if (e.Name != "Clan") continue;
            e.Only("id", "glyph", "name");
            char symbol = e.Glyph();
            string id = e.Required("id");
            // Never draw a boss, a unique character, or a type managed by a MOD spawn rule.
            var members = CreatureDefinitions.Monsters.Where(m => m.Glyph == symbol && !SpawnRules.Managed.Contains(m)).ToArray();
            if (members.Length == 0) throw e.Error($"「{symbol}」の群れに使える通常敵がいません。", "glyph");
            if (clans.Values.Any(c => c.Glyph == symbol) || !clans.TryAdd(id, new(id, e.Required("name"), symbol, members)))
                throw e.Error("Clan の ID または記号が重複しています。");
        }
        foreach (var e in root.Elements("Pack"))
        {
            e.Only("id", "name", "kind", "clans", "min", "max", "story");
            string id = e.Required("id");
            var kind = e.Choice<Habitat>("kind");
            string[] ids = e.Required("clans").Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (ids.Length == 0 || ids.Distinct().Count() != ids.Length || ids.Any(key => !clans.ContainsKey(key)))
                throw e.Error("clans に重複しない Clan の ID が必要です。", "clans");
            int min = e.Number("min", 2, 12);
            if (!packs.TryAdd(id, new(id, e.Required("name"), kind, ids.Select(key => clans[key]).ToArray(),
                min, e.Number("max", min, 12), e.Required("story")))) throw e.Error("Pack の ID が重複しています。", "id");
        }
        if (!StructureCatalog.PackForms.ToHashSet().SetEquals(packs.Values.Where(p => p.Kind == Habitat.Cave).Select(p => p.Id)))
            throw root.Error("Structures.xml の pack と洞窟の Pack ID が一致しません。");
    }

    // Roll once per design. Shuffle the expanded list so each design has a
    // fair chance at an early discovery or one of a limited number of ruins.
    static string[] Draw(Game g, Habitat kind, int min, int max)
    {
        var ids = packs.Values.Where(p => p.Kind == kind).Select(p => p.Id).Order(StringComparer.Ordinal);
        var choices = ids.SelectMany(id => Enumerable.Repeat(id,
            g.StructureCount(ModApi.RandomFor(g, "Core.PackCount." + id, 0, 0).Next(min, max + 1)))).ToArray();
        ModApi.RandomFor(g, "Core.PackOrder." + kind, 0, 0).Shuffle(choices);
        return choices;
    }

    internal static string[] Caves(Game g) => Draw(g, Habitat.Cave, minCaves, maxCaves);
    internal static string[] Ruins(Game g) => Draw(g, Habitat.Ruin, minRuins, maxRuins);

    // Settle only after the last wars. Ruined towns retain their original names,
    // buildings, dates, and salvage. One clan controls every floor of a cave.
    internal static void Settle(Game g)
    {
        var rng = ModApi.RandomFor(g, "Core.Strongholds", 0, 0);
        var ruins = g.Sites.Where(s => s.Kind == SiteKind.Ruin).ToArray();
        var designs = Ruins(g);
        rng.Shuffle(ruins);
        if (ruins.Length < designs.Length) throw new InvalidDataException("群れが住める廃墟が足りません。");
        for (int i = 0; i < designs.Length; ++i)
            ruins[i].StrongholdId = designs[i];

        var taken = new HashSet<string>();
        foreach (var site in g.Sites.Where(s => s.StrongholdId != "").OrderBy(s => Math.Max(s.Founded, s.Ruined)))
        {
            var pack = packs[site.StrongholdId];
            var candidates = pack.Candidates.Where(c => !taken.Contains(c.Id)).ToArray();
            if (candidates.Length == 0) candidates = pack.Candidates;
            var clan = candidates[rng.Next(candidates.Length)];
            site.ClanId = clan.Id;
            taken.Add(clan.Id);
            int start = Math.Max(site.Ruined, site.Founded);
            int year = rng.Next(Math.Min(start + 1, g.Year - 1), g.Year);
            g.History.Add(new(year, Loc.T("Stronghold.Claim", site.Name, Loc.Label(clan.Name),
                Loc.Xml("Strongholds", pack.Id, "story", pack.Story)), site.Id));
        }
    }

    internal static string Note(Site site)
    {
        if (site.ClanId == "") return "";
        var pack = packs[site.StrongholdId];
        var clan = clans[site.ClanId];
        return Loc.T("Stronghold.Note", Loc.Label(pack.Name), clan.Glyph, Loc.Label(clan.Name)) + "\n";
    }

    internal static CreatureDefinition[] Group(Game g, Site site, int tier, int z)
    {
        var pack = packs[site.StrongholdId];
        var members = clans[site.ClanId].Members;
        var rng = ModApi.RandomFor(g, "Core.Pack", site.Id, z);
        var result = new CreatureDefinition[rng.Next(pack.Min, pack.Max + 1)];
        // Start with a leader close to the target tier, then vary the ranks.
        // A small roster can repeat, but only after every suitable type had a turn.
        var pool = new List<CreatureDefinition>();
        for (int i = 0; i < result.Length; ++i)
        {
            if (pool.Count == 0) pool.AddRange(members);
            int target = Math.Max(1, tier - (i == 0 ? 0 : rng.Next(2)));
            int gap = pool.Min(m => Math.Abs(m.Tier - target));
            var closest = pool.Where(m => Math.Abs(m.Tier - target) == gap).ToArray();
            result[i] = closest[rng.Next(closest.Length)];
            pool.Remove(result[i]);
        }
        return result;
    }
}
