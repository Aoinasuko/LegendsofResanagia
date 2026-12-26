using System.Xml.Linq;

namespace Resanagia;

public static partial class Society
{
    sealed record RelicPattern(string BaseId, string Origin);
    sealed record RelicEvent(int Chance, int LaterChance, int WonderChance, RelicPattern[] Patterns);
    static Dictionary<Project, RelicEvent> relicEvents = [];
    static Dictionary<Kind, string> wonderOrigins = [];
    static RelicPattern[] antiquities = [];
    static int ancientMin, ancientMax;

    static RelicPattern ReadPattern(XElement item, bool ancient)
    {
        if (item.HasElements || !string.IsNullOrWhiteSpace(item.Value))
            throw item.Error("来歴は属性で定義してください。");
        item.Only(ancient ? ["id", "base", "origin"] : ["base", "origin"]);
        string id = item.Required("base"), origin = item.Required("origin");
        if (!ItemDefinitions.All.TryGetValue(id, out var def) || def.Kind is not (Kind.Weapon or Kind.Armor))
            throw item.Error($"base の {id} は武器または防具にしてください。");
        if (ancient) origin = Loc.Xml("Relics", item.Required("id"), "origin", origin);
        string rest = origin.Replace("{name}", "");
        if (!ancient) rest = rest.Replace("{nation}", "").Replace("{ruler}", "");
        if (rest.Contains('{') || rest.Contains('}'))
            throw item.Error(ancient ? "古代の来歴に使える置換語は {name} です。" : "来歴に使える置換語は {name}、{nation}、{ruler} です。");
        return new(id, origin);
    }

    internal static void LoadRelics()
    {
        Wonders.Load();
        LoadAncientWonders();
        LoadIncidents();
        var root = XmlData.Root("Relics.xml", "Relics");
        root.Only("ancientMin", "ancientMax");
        ancientMin = root.Number("ancientMin", 1, 1000);
        ancientMax = root.Number("ancientMax", ancientMin, 1000);
        Dictionary<string, RelicPattern> ancient = [];
        Dictionary<Project, RelicEvent> events = [];
        Dictionary<Kind, string> origins = [];
        foreach (var e in root.Elements())
        {
            if (e.Name == "Ancient")
            {
                if (!ancient.TryAdd(e.Required("id"), ReadPattern(e, true))) throw e.Error("古代の来歴の id が重複しています。");
                continue;
            }
            if (e.Name == "Wonder")
            {
                e.Only("kind", "origin");
                Kind kind = e.Choice<Kind>("kind");
                string origin = e.Required("origin");
                if (e.HasElements || !Wonders.All.Values.Any(r => r.Basis.Kind == kind) || !origins.TryAdd(kind, origin))
                    throw e.Error("不正または重複した唯一品の種類です。");
                if (origin.Replace("{name}", "").Replace("{nation}", "").IndexOfAny(['{', '}']) >= 0)
                    throw e.Error("来歴に使える置換語は {name}、{nation} です。");
                continue;
            }
            if (e.Name != "Event") throw e.Error("Ancient、Event または Wonder で定義してください。");
            e.Only("project", "chance", "laterChance", "wonderChance");
            Project key = e.Choice<Project>("project");
            if (key is Project.None or Project.Refuge or Project.Survey || events.ContainsKey(key))
                throw e.Error($"事業 {key} を指定できないか、重複しています。");
            List<RelicPattern> patterns = [];
            foreach (var item in e.Elements())
            {
                if (item.Name != "Relic") throw item.Error("来歴は Relic で定義してください。");
                patterns.Add(ReadPattern(item, false));
            }
            if (patterns.Count == 0) throw e.Error("Relic を一つ以上登録してください。");
            events.Add(key, new(e.Number("chance", 0, 100), e.Number("laterChance", 0, 100),
                e.IntOr("wonderChance", 0, 0, 100), patterns.ToArray()));
        }
        foreach (Project key in Enum.GetValues<Project>())
            if (key is not (Project.None or Project.Refuge or Project.Survey) && !events.ContainsKey(key))
                throw root.Error($"事業 {key} の定義がありません。");
        if (ancient.Count == 0) throw root.Error("古代の来歴を一つ以上登録してください。");
        antiquities = ancient.Values.ToArray();
        relicEvents = events;
        if (origins.Count != 4) throw root.Error("薬・巻物・鞄・手帳の唯一品に由来を設定してください。");
        wonderOrigins = origins;
    }

    internal static string HistoryDate(int year) => year == 0 ? Loc.T("Relics.Ancient") : Loc.T("Relics.Year", year);

    static string Ruler(Nation nation) => Loc.Xml("Polities", nation.PolityId, "ruler", nation.PolityId switch
    {
        "001" => "国王", "005" => "皇帝", "002" => "大公", "007" => "盟主",
        "003" => "議長", "006" => "執政官", _ => "領主"
    });

    static Item? CreateWonder(Game g, Kind kind, int year, Wonders.Blessing? preferred = null)
    {
        var unused = Wonders.Available(g, false).Where(r => r.Basis.Kind == kind).ToArray();
        if (unused.Length == 0) return null;
        var matching = preferred == null ? [] : unused.Where(r => r.Boon?.Effect == preferred).ToArray();
        var item = Wonders.Create(g, g.Pick(matching.Length == 0 ? unused : matching), year);
        g.MadeWonders.Add(item.WonderId);
        item.Identified = kind == Kind.Journal || g.Roll(4) == 0;
        return item;
    }

    static void PlaceRelic(Game g, Site site, Item item, string source, int sourceId)
    {
        item.RelicSource = source;
        item.RelicSourceId = sourceId;
        item.Origin = FaithOrigins.Append(g, item, item.Origin);
        Cache(g, item, site, site.EndZ);
        g.History.Add(new(item.Year, $"{item.Name}\n{item.Origin}", site.Id, item.Id));
    }

    // Roll once per real event. Crafting, affixes and placement must not
    // consume the random stream used to resolve campaigns or disasters.
    static void RelicRoll(Game g, string source, int id, int year, Action generate)
    {
        uint state = g.State;
        try
        {
            g.State = (uint)ModApi.RandomFor(g, "Relics." + source, id, year).Next() | 1u;
            generate();
        }
        finally { g.State = state; }
    }

    internal static void CommissionRelic(Game g, Site site)
    {
        if (!relicEvents.TryGetValue(site.Project, out var rule)) return;
        string source = site.Project.ToString();
        RelicRoll(g, source, site.Id, site.Founded, () =>
        {
            var nation = g.Nations.Single(n => n.Id == site.NationId);
            int chance = site.Founded <= g.HistoryYears ? rule.Chance : rule.LaterChance;
            Item item;
            string origin;
            if (g.Roll(100) < chance)
            {
                var pattern = g.Pick(rule.Patterns);
                item = DesignUnique(g, pattern.BaseId, site.Founded);
                item.Identified = g.Roll(4) == 0;
                origin = pattern.Origin;
            }
            else
            {
                if (g.Roll(100) >= rule.WonderChance) return;
                var kinds = Wonders.Available(g, false)
                    .Select(r => r.Basis.Kind).Distinct().ToArray();
                if (kinds.Length == 0 || CreateWonder(g, g.Pick(kinds), site.Founded) is not { } wonder) return;
                item = wonder;
                origin = Wonders.Tool(item)?.SiteOrigin ?? wonderOrigins[item.Kind];
            }
            item.WorkshopName = site.Name;
            item.Origin = origin.Replace("{name}", GivenName(g)).Replace("{nation}", nation.Name).Replace("{ruler}", Ruler(nation));
            PlaceRelic(g, site, item, source, site.Id);
        });
    }
}
