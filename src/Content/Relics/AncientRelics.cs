namespace Resanagia;

public static partial class Society
{
    static int ancientWonderChance;
    static Dictionary<Kind, string[]> ancientWonderOrigins = [];
    static Dictionary<string, string[]> artifactStories = [];
    static string[] commonStories = [];
    static int commonChance;

    static void LoadToolStories()
    {
        var root = XmlData.Root("AncientToolOrigins.xml", "AncientToolOrigins");
        root.Only();
        var stories = Wonders.All.Values.Where(w => w.AncientOnly)
            .ToDictionary(w => w.TypeId, _ => new List<string>());
        HashSet<string> ids = [];
        foreach (var row in root.Elements())
        {
            row.Only("id", "tool", "origin");
            if (!stories.TryGetValue(row.Required("tool"), out var choices))
                throw row.Error("古代限定の道具 ID を指定してください。");
            choices.Add(Story(row, "AncientToolOrigins"));
        }
        foreach (var (id, list) in stories)
            if (list.Count == 0) throw root.Error($"古代の道具「{id}」の来歴がありません。");
        artifactStories = stories.ToDictionary(pair => pair.Key, pair => pair.Value.ToArray());

        root = XmlData.Root("ToolOrigins.xml", "ToolOrigins");
        root.Only("chance");
        commonChance = root.Number("chance", 0, 100);
        ids.Clear();
        commonStories = root.Elements().Select(row =>
        {
            row.Only("id", "origin");
            return Story(row, "ToolOrigins");
        }).ToArray();
        if (commonStories.Length == 0) throw root.Error("汎用の来歴が必要です。");

        string Story(System.Xml.Linq.XElement row, string table)
        {
            string id = row.Required("id");
            if (row.Name != "Origin" || row.HasElements || !ids.Add(id)) throw row.Error($"来歴 ID「{id}」が重複または不正です。");
            string text = Loc.Xml(table, id, "origin", row.Required("origin"));
            if (text.Replace("{name}", "").IndexOfAny(['{', '}']) >= 0)
                throw row.Error("来歴に使える置換語は {name} です。");
            return text;
        }
    }

    static void LoadAncientWonders()
    {
        var root = XmlData.Root("AncientWonders.xml", "AncientWonders");
        root.Only("chance");
        var chance = root.Number("chance", 0, 100);
        var ids = new HashSet<string>();
        LoadToolStories();
        var origins = Wonders.All.Values.Where(w => !w.AncientOnly).Select(w => w.Basis.Kind).Distinct()
            .ToDictionary(kind => kind, _ => new List<string>());
        foreach (var row in root.Elements())
        {
            if (row.Name != "Origin" || row.HasElements) throw row.Error("Origin の属性で来歴を指定してください。");
            row.Only("id", "kind", "origin");
            string id = row.Required("id");
            if (!ids.Add(id)) throw row.Error($"古代の道具の来歴 {id} が重複しています。");
            Kind kind = row.Choice<Kind>("kind");
            if (!origins.TryGetValue(kind, out var list)) throw row.Error($"{kind} に対応する唯一品がありません。");
            string origin = Loc.Xml("AncientWonders", id, "origin", row.Required("origin"));
            if (origin.Replace("{name}", "").IndexOfAny(['{', '}']) >= 0)
                throw row.Error("古代の来歴に使える置換語は {name} です。");
            list.Add(origin);
        }
        foreach (var (kind, list) in origins)
            if (list.Count == 0) throw root.Error($"{kind} の来歴を一つ以上登録してください。");
        ancientWonderChance = chance;
        ancientWonderOrigins = origins.ToDictionary(kv => kv.Key, kv => kv.Value.ToArray());
    }

    // The relics and their makers predate the sites that will house them.
    internal sealed class AncientRelics
    {
        readonly List<Item> ancient = [];

        static Chronicle AncientRecord(Item item, int siteId = 0) =>
            new(0, $"{item.Name}\n{item.Origin}", siteId, item.Id);

        public AncientRelics(Game g)
        {
            uint state = g.State;
            try
            {
                g.State = (uint)ModApi.RandomFor(g, "Antiquities", 0, 0).Next() | 1u;
                int count = g.Roll(ancientMin, ancientMax + 1);
                List<RelicPattern> equipment = [];
                var stories = ancientWonderOrigins.Keys.ToDictionary(k => k, _ => new List<string>());
                List<Kind> available = [.. stories.Keys];
                List<Kind> first = [.. available];
                List<string> common = [];
                var artifacts = Wonders.Available(g, true).ToList();
                bool firstArtifact = Wonders.AncientChance > 0 && artifacts.Count > 0;
                for (int i = 0; i < count; i++)
                {
                    Item? item = null;
                    if (ancientWonderChance > 0 && (first.Count > 0 || firstArtifact || g.Roll(100) < ancientWonderChance))
                    {
                        if (first.Count == 0 && artifacts.Count > 0 && (firstArtifact || g.Roll(100) < Wonders.AncientChance))
                        {
                            firstArtifact = false;
                            var rule = g.Pick(artifacts);
                            artifacts.Remove(rule);
                            item = Wonders.Create(g, rule, 0);
                            item.Identified = g.Roll(4) == 0;
                            g.MadeWonders.Add(item.WonderId);
                            item.Origin = Story(() => g.Pick(artifactStories[rule.TypeId]));
                        }
                        // Give each family a turn. Exhausted effects, including
                        // the single endless journal, never enter a later draw.
                        while (item == null && available.Count > 0)
                        {
                            var kind = g.Pick(first.Count > 0 ? first : available);
                            first.Remove(kind);
                            item = CreateWonder(g, kind, 0);
                            if (item == null) { available.Remove(kind); continue; }
                            item.Origin = Story(() => Wonders.Tool(item)?.AncientOrigin ?? Draw(ancientWonderOrigins[kind], stories[kind]));
                            break;
                        }
                    }
                    if (item == null)
                    {
                        var pattern = Draw(antiquities, equipment);
                        item = DesignUnique(g, pattern.BaseId, 0);
                        item.Origin = pattern.Origin.Replace("{name}", GivenName(g));
                        item.Identified = g.Roll(4) == 0;
                    }
                    item.Origin = FaithOrigins.Append(g, item, item.Origin);
                    ancient.Add(item);
                    g.History.Add(AncientRecord(item));
                }
                string Story(Func<string> specific) =>
                    (g.Roll(100) < commonChance ? Draw(commonStories, common) : specific()).Replace("{name}", GivenName(g));
            }
            finally { g.State = state; }

            T Draw<T>(T[] all, List<T> remaining)
            {
                if (remaining.Count == 0) remaining.AddRange(all);
                int index = g.Roll(remaining.Count);
                var value = remaining[index];
                remaining.RemoveAt(index);
                return value;
            }
        }

        public void PlaceAntiquities(Game g)
        {
            var occupied = g.History.Where(e => e.ItemId != 0 && e.SiteId != 0).Select(e => e.SiteId).ToHashSet();
            var sites = g.Sites.Where(s => relicEvents.ContainsKey(s.Project))
                .OrderBy(s => occupied.Contains(s.Id)).ThenBy(_ => g.Roll(int.MaxValue)).ToList();
            if (sites.Count == 0) throw new InvalidOperationException("古代の唯一品を配置できる建造物がありません。");
            // Bind the legend to one real, recoverable relic without changing the world RNG.
            if (ancient.Count > 0 && StructureCatalog.FlasiaForms.Length != 0 &&
                StructureCatalog.FlasiaRolls > 0 && StructureCatalog.FlasiaChance > 0)
            {
                var sources = ancient.Where(Wonders.IsArtifact).ToList();
                if (sources.Count == 0) sources = ancient;
                var relic = sources[(int)(WorldGen.Sample(g.Seed, 17, 41) % sources.Count)];
                g.FlasiaRelicId = relic.Id;
                relic.Origin += "\n" + Loc.T("Flasia.Origin");
            }
            for (int i = 0; i < ancient.Count; i++)
            {
                var item = ancient[i];
                var site = sites[i % sites.Count];
                // The pending items were not yet visible to the name generator.
                if (g.Ground.Any(other => other.Name == item.Name))
                {
                    var def = ItemDefinitions.All[item.BaseId];
                    string basis = item.WonderId.Length > 0 ? Wonders.All[item.WonderId].Tool?.Name ?? def.Label :
                        def.FullName(MaterialDefinitions.All[item.MaterialId], 2);
                    item.Name = ItemNames.Unique(g, item, basis);
                }
                Cache(g, item, site, site.EndZ);
                int index = g.History.FindIndex(e => e.ItemId == item.Id);
                g.History[index] = AncientRecord(item, site.Id);
            }
        }
    }
}
