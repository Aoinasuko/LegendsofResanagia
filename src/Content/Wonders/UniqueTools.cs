namespace Resanagia;

internal static partial class Wonders
{
    internal sealed record ToolType(string Id, string Name, bool AncientOnly, string Source, int Power, int Interval, Essence? Effect);
    internal static int AncientChance { get; private set; }
    static Dictionary<string, Rule[]> types = [];

    static void LoadTools(Dictionary<string, Rule> rules)
    {
        var root = XmlData.Root("UniqueTools.xml", "UniqueTools");
        root.Only("ancientChance");
        AncientChance = root.Number("ancientChance", 0, 100);
        HashSet<string> ids = [];
        foreach (var row in root.Elements())
        {
            row.Only("id", "name", "base", "source", "ancientOnly", "power", "interval");
            string id = row.Required("id"), source = row.Required("source");
            string name = Loc.Xml("UniqueTools", id, "name", row.Required("name"));
            if (row.Name != "Tool" || row.HasElements || !ids.Add(id) || rules.ContainsKey(id))
                throw row.Error($"唯一道具の形式または ID「{id}」が不正です。");
            if (!ItemDefinitions.All.TryGetValue(row.Required("base"), out var basis))
                throw row.Error($"唯一道具「{id}」のベースアイテムが存在しません。");
            bool ancient = row.Flag("ancientOnly");
            int power = row.IntOr("power", 1, 1, 999);
            int interval = row.IntOr("interval", 0, 0, 100000);
            if (!ancient)
            {
                // Group disjoint variants without changing their symbolic IDs used by history events.
                foreach (string key in source.Split(' ', StringSplitOptions.RemoveEmptyEntries))
                {
                    if (!rules.TryGetValue(key, out var rule) || rule.Tool != null || rule.Basis.Kind != basis.Kind)
                        throw row.Error($"効能「{key}」は不明、指定済み、またはベースの種類が異なります。");
                    rules[key] = rule with { Basis = basis, Tool = new(id, name, false, key, 0, 0, null) };
                }
                continue;
            }
            Essence? effect = null;
            bool valid = source switch
            {
                "EternalTorch" => basis.Kind == Kind.Torch,
                "EternalLantern" => basis.Kind == Kind.Tool,
                "InfiniteWand" => basis.Kind == Kind.Wand,
                "Transmute" => basis.Kind == Kind.Tool && power <= 100,
                "Storm" or "Prospect" => basis.Kind == Kind.Tool && interval > 0,
                _ => false
            };
            if (SharedEffects.TryResolve(source, out var shared))
            {
                valid = basis.Kind == Kind.Tool && interval > 0;
                effect = shared;
            }
            if (!valid) throw row.Error($"道具「{id}」の効能「{source}」、種類、再使用間隔を確認してください。");
            rules.Add(id, new(id, name, basis) { Tool = new(id, name, true, source, power, interval, effect) });
        }
        types = rules.Values.GroupBy(r => r.TypeId).ToDictionary(g => g.Key, g => g.ToArray());
    }

    // An event may commission a named type or one exact variant.
    internal static Rule[] Plans(string id) => types.TryGetValue(id, out var variants) ? variants :
        All.TryGetValue(id, out var rule) ? [rule] : [];

    // One representative of each named type per world, including scripted commissions.
    internal static bool Made(Game g, string id)
    {
        string type = All.GetValueOrDefault(id)?.TypeId ?? id;
        return g.MadeWonders.Any(key => All[key].TypeId == type);
    }

    internal static IEnumerable<Rule> Available(Game g, bool ancientOnly)
    {
        var used = g.MadeWonders.Select(key => All[key].TypeId).ToHashSet();
        return All.Values.Where(r => r.AncientOnly == ancientOnly && !used.Contains(r.TypeId));
    }

    internal static bool IsArtifact(Item item) => Of(item)?.AncientOnly == true;
    internal static bool IsUrn(Item item) => Of(item)?.Tool?.Source == "Transmute";
}

