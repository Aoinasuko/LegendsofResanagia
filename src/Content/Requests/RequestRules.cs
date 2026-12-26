using System.Xml.Linq;

namespace Resanagia;

public abstract class Request_Behavior : DefinitionBehavior
{
    public virtual bool CanPost(Game game, Site town, Actor client) => true;
    // Prepare runs on a private draft. Return false to free the posting slot.
    public virtual bool Prepare(Game game, Site town, Actor client, Errand request, Random random) => true;
    public virtual bool Valid(Game game, Errand request) => true;
    public virtual bool Begin(Game game, Errand request) => true;
    public virtual void Arrived(Game game, Errand request, Site? site, int z) { }
    public abstract bool Ready(Game game, Errand request);
    public virtual void Changed(Game game, Errand request) { }
}

internal static class RequestRules
{
    internal sealed record Defaults(int Min, int Max, int Goodwill, int Bonus, int Chance)
    {
        public int Gold(Random rng) => rng.Next(Min, Max + 1);
    }
    internal sealed record Request(string Id, string Goal, string Brief, string? Item, int Count, string? Skill,
        int Level, int Days, SiteKind? Town, Role? Role, Facility? Facility, int Chance, int Gold, int Goodwill,
        string? Reward, Request_Behavior? Handler)
    {
        public bool Eligible(Game g, Site town, Actor client) =>
            (Role == null || Role == client.Role) && (Facility == null || Facility == client.Facility) &&
            (Handler == null || SocietyExtensions.Call(g, Handler, () => Handler.CanPost(g, town, client), false));
        public Errand Create() => new()
        {
            RuleId = Id, Kind = Item != null ? ErrandKind.Supply : ErrandKind.Assignment,
            Key = Item ?? Id, Count = Count, Goal = Goal, Gold = Gold,
            Goodwill = Goodwill, RewardId = Reward ?? "", Brief = Brief
        };
    }

    internal static readonly Dictionary<ErrandKind, Defaults> BuiltIn = [];
    internal static readonly Dictionary<string, Request> All = [];
    internal static int Period, Slots;
    static int[] distances = [];
    static int step;

    internal static int Range(int distance)
    {
        foreach (int radius in distances)
            if (distance <= radius) return radius;
        int last = distances[^1];
        return last + (distance - last + step - 1) / step * step;
    }

    internal static void Load()
    {
        var root = XmlData.Root("Requests.xml", "Requests");
        root.Only("period", "slots", "distances", "step");
        distances = ((string?)root.Attribute("distances") ?? "500 1000 3000 5000").Split(' ', StringSplitOptions.RemoveEmptyEntries)
            .Select(s => int.TryParse(s, out int n) && n is > 0 and <= Game.W ? n : throw root.Error("依頼の探索半径が範囲外です。")).ToArray();
        if (distances.Length == 0 || !distances.SequenceEqual(distances.Distinct().Order()))
            throw root.Error("依頼の探索半径は小さい順に指定してください。");
        step = root.IntOr("step", 2000, 1, Game.W);
        Period = root.Number("period", 1, 120);
        Slots = root.Number("slots", 1, 50);
        All.Clear();
        BuiltIn.Clear();
        foreach (var e in root.Elements())
        {
            if (e.HasElements) throw e.Error("子要素を指定できません。");
            if (e.Name == "Type")
            {
                e.Only("id", "minGold", "maxGold", "goodwill", "bonusOneIn", "chance");
                var kind = e.Choice<ErrandKind>("id");
                int min = e.Number("minGold", 0, 100000);
                if (kind is ErrandKind.Assignment or ErrandKind.Fish or ErrandKind.Courier or ErrandKind.Expedition or ErrandKind.Flasia || !BuiltIn.TryAdd(kind, new(min,
                    e.Number("maxGold", min, 100000), e.Number("goodwill", 0, 100),
                    e.Number("bonusOneIn", 0, 10000), e.IntOr("chance", 100, 0, 100))))
                    throw e.Error($"依頼種別 {kind} が無効または重複しています。");
            }
            else if (e.Name == "Request")
            {
                var rule = Read(e);
                if (!All.TryAdd(rule.Id, rule)) throw e.Error($"依頼 {rule.Id} が重複しています。");
            }
            else throw e.Error("Type または Request を指定してください。");
        }
        foreach (var k in new[] { ErrandKind.Herb, ErrandKind.Meat, ErrandKind.Bounty, ErrandKind.BossHunt, ErrandKind.Supply })
            if (!BuiltIn.ContainsKey(k)) throw root.Error($"依頼種別 {k} が必要です。");
    }

    internal static Request Read(XElement e)
    {
        e.Only("id", "goal", "brief", "item", "count", "skill", "level", "days", "town", "role", "facility",
            "chance", "gold", "goodwill", "reward", "class");
        string id = e.Required("id");
        string Tr(string field) => Loc.Xml("Requests", id, field, e.Required(field));
        string? item = e.IfPresent("item"), skill = e.IfPresent("skill"), reward = e.IfPresent("reward");
        var behavior = ModHooks.Bind<Request_Behavior>(e);
        if (item == null && (e.Attribute("count") != null || skill == null && behavior == null) ||
            item != null && (behavior is Request_Courier or Request_Expedition or Request_Flasia || !ItemDefinitions.All.TryGetValue(item, out var def) || def.Kind is Kind.Blood or Kind.Container) ||
            skill != null && !ModApi.ActionSkills.Contains(skill) || skill == null && e.Attribute("level") != null ||
            reward != null && (!ItemDefinitions.All.TryGetValue(reward, out var prize) || prize.Materials.Length != 1 ||
                prize.Kind is Kind.Blood or Kind.Wand or Kind.Weapon or Kind.Armor))
            throw e.Error($"依頼 {id} の品目、技能、達成条件、報酬を確認してください。");
        var role = e.Optional<Role>("role");
        if (role != null && role is not (Resanagia.Role.Resident or Resanagia.Role.Merchant or Resanagia.Role.Guard))
            throw e.Error($"依頼人の職業 {role} は指定できません。");
        return new(id, Tr("goal"), Tr("brief"), item, e.IntOr("count", 1, 1, 99), skill,
            e.IntOr("level", 1, 1, 99), e.IntOr("days", Period, 1, Period), e.Optional<SiteKind>("town"),
            role, e.Optional<Facility>("facility"), e.IntOr("chance", 100, 0, 100),
            e.Number("gold", 0, 100000), e.Number("goodwill", 0, 100), reward, behavior);
    }

    internal static Request_Behavior? Handler(Errand q) =>
        q.RuleId == null ? null : All.GetValueOrDefault(q.RuleId)?.Handler;

    internal static bool Complete(Game g, Errand q)
    {
        if (q.RuleId == null) return true;
        return All.TryGetValue(q.RuleId, out var rule) &&
            (rule.Skill == null || ModApi.ActionSkillLevel(g.Player, rule.Skill) >= rule.Level) &&
            (rule.Handler == null || SocietyExtensions.Call(g, rule.Handler, () => rule.Handler.Ready(g, q), false));
    }

    internal static void Changed(Game g, Errand q, ErrandState state)
    {
        q.State = state;
        if (q.RuleId != null && All.GetValueOrDefault(q.RuleId)?.Handler is { } handler)
            SocietyExtensions.Call(g, handler, () => { handler.Changed(g, q); return true; }, false);
        if (ModHooks.Active) ModHooks.Requested(g, q);
    }
}
