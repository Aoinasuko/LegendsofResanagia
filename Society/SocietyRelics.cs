namespace Resanagia;

public static partial class Society
{
    sealed record RelicPattern(string BaseId, string Origin);
    sealed record RelicEvent(int LaterChance, RelicPattern[] Patterns);
    static Dictionary<Project, RelicEvent> relicEvents = [];
    static Dictionary<Kind, string> wonderOrigins = [];

    internal static void LoadRelics()
    {
        Wonders.Load();
        var root = XmlData.Root("Relics.xml", "Relics");
        root.Only();
        Dictionary<Project, RelicEvent> events = [];
        Dictionary<Kind, string> origins = [];
        foreach (var e in root.Elements())
        {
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
            if (e.Name != "Event") throw e.Error("Event または Wonder で定義してください。");
            e.Only("project", "laterChance");
            Project key = e.Choice<Project>("project");
            if (key is Project.None or Project.Refuge || events.ContainsKey(key))
                throw e.Error($"事業 {key} を指定できないか、重複しています。");
            List<RelicPattern> patterns = [];
            foreach (var item in e.Elements())
            {
                if (item.Name != "Relic" || item.HasElements || !string.IsNullOrWhiteSpace(item.Value))
                    throw item.Error("来歴は Relic の属性で定義してください。");
                item.Only("base", "origin");
                string id = item.Required("base"), origin = item.Required("origin");
                if (!ItemDefinitions.All.TryGetValue(id, out var def) || def.Kind is not (Kind.Weapon or Kind.Armor))
                    throw item.Error($"base の {id} は武器または防具にしてください。");
                string rest = origin.Replace("{name}", "").Replace("{nation}", "").Replace("{ruler}", "");
                if (rest.Contains('{') || rest.Contains('}')) throw item.Error("来歴に使える置換語は {name}、{nation}、{ruler} です。");
                patterns.Add(new(id, origin));
            }
            if (patterns.Count == 0) throw e.Error("Relic を一つ以上登録してください。");
            events.Add(key, new(e.Number("laterChance", 0, 100), patterns.ToArray()));
        }
        foreach (Project key in Enum.GetValues<Project>())
            if (key is not (Project.None or Project.Refuge) && !events.ContainsKey(key))
                throw root.Error($"事業 {key} の定義がありません。");
        relicEvents = events;
        if (origins.Count != 3) throw root.Error("薬・巻物・鞄の唯一品に由来を設定してください。");
        wonderOrigins = origins;
    }

    static string Ruler(string nation) => nation switch
    {
        _ when nation.EndsWith("王国") => "国王",
        _ when nation.EndsWith("帝国") => "皇帝",
        _ when nation.EndsWith("公国") => "大公",
        _ when nation.EndsWith("同盟") => "盟主",
        _ when nation.EndsWith("連邦") => "議長",
        _ when nation.EndsWith("共和国") => "執政官",
        _ => "領主"
    };

    // Each commission keeps its historical sponsor even when the capital
    // changes hands. Never infer the maker's country from today's borders.
    static void MakeRelic(Game g, Site site)
    {
        var pattern = g.Pick(relicEvents[site.Project].Patterns);
        string nation = g.Nations.Single(n => n.Id == site.NationId).Name;
        var item = DesignUnique(g, pattern.BaseId, site.Founded);
        item.Origin = pattern.Origin.Replace("{name}", GivenName(g)).Replace("{nation}", nation).Replace("{ruler}", Ruler(nation));
        if (g.Ground.Any(i => i.Name == item.Name) || g.Rumors.Any(r => r.ItemId != 0 && r.Name == item.Name))
            item.Name += $"〈{site.Name}〉";
        item.Identified = g.Roll(4) == 0;
        Cache(g, item, site, site.EndZ);
        g.History.Add(new(item.Year, $"「{item.Name}」{item.Origin}", site.Id, item.Id));
    }

    static void GenerateRelics(Game g)
    {
        // Represent each kind of event that occurred, then fill the remaining
        // places from other commissions. The lair and settlements never enter.
        var pool = g.Sites.Where(s => relicEvents.ContainsKey(s.Project)).ToList();
        List<Site> chosen = [];
        foreach (var group in pool.GroupBy(s => s.Project))
        {
            var candidates = group.ToList();
            if (group.Key == Project.Frontier)
            {
                var royal = candidates.Where(s => g.Nations.Any(n => n.Id == s.NationId && n.Name.EndsWith("王国"))).ToList();
                if (royal.Count > 0) candidates = royal;
            }
            chosen.Add(g.Pick(candidates));
        }
        pool.RemoveAll(chosen.Contains);
        while (chosen.Count < 10 && pool.Count > 0)
        {
            var site = g.Pick(pool);
            pool.Remove(site);
            chosen.Add(site);
        }
        foreach (var site in chosen.OrderBy(s => s.Founded)) MakeRelic(g, site);
        // A different set of sites houses the oddities. These use a local
        // stream so adding a new effect does not reshuffle the whole market.
        uint state = g.State;
        foreach (Kind kind in wonderOrigins.Keys)
        {
            if (pool.Count == 0) break;
            var site = g.Pick(pool);
            pool.Remove(site);
            MakeWonder(g, site, kind);
        }
        g.State = state;
    }

    static void MakeWonder(Game g, Site site, Kind kind)
    {
        var rules = Wonders.All.Values.Where(r => r.Basis.Kind == kind && !g.MadeWonders.Contains(r.Id)).ToArray();
        if (rules.Length == 0) return;
        var item = Wonders.Create(g, g.Pick(rules), site.Founded);
        g.MadeWonders.Add(item.WonderId);
        string nation = g.Nations.Single(n => n.Id == site.NationId).Name;
        item.Origin = wonderOrigins[kind].Replace("{name}", GivenName(g)).Replace("{nation}", nation);
        item.Identified = g.Roll(4) == 0;
        Cache(g, item, site, site.EndZ);
        g.History.Add(new(item.Year, $"「{item.Name}」{item.Origin}", site.Id, item.Id));
    }

    internal static void CommissionRelic(Game g, Site site)
    {
        if (relicEvents.TryGetValue(site.Project, out var rule) && g.Roll(100) < rule.LaterChance)
            MakeRelic(g, site);
        else if (site.Project is Project.Prospect or Project.Charter && g.Roll(10) == 0)
            MakeWonder(g, site, g.Pick(wonderOrigins.Keys.ToArray()));
    }
}
