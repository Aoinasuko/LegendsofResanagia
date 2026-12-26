using System.Xml.Linq;

namespace Resanagia;

public partial class Game
{
    public string ScenarioId = Scenarios.Default;
    public int GoalKills;
}

public abstract class Scenario_Behavior : DefinitionBehavior
{
    public virtual bool Achieved(Game game, Actor? victim, Actor? killer, bool achieved) => achieved;
    public virtual void OnCompleted(Game game) { }
}

internal static class Scenarios
{
    internal enum Goal { Boss, Hunt, Item, Gold, Towns, Skill, Custom }
    internal sealed record Story(string Id, string Name, char Glyph, Goal Objective, string? Target, int Count, string? Reward,
        string Background, string? Welcome, string Title, string Speech, string Ending, string Log, string History, string Event,
        Scenario_Behavior? Handler);
    internal static string Default { get; private set; } = "resanagia";
    internal static readonly List<Story> All = [];
    internal static Story Current(Game game) => All.FirstOrDefault(d => d.Id == game.ScenarioId)
        ?? throw new InvalidDataException(Loc.T("Scenario.Missing"));

    internal static void Load()
    {
        var root = XmlData.Root("Scenarios.xml", "Scenarios");
        root.Only("default");
        Default = root.Required("default");
        All.Clear();
        foreach (var e in root.Elements())
        {
            e.Only("id", "name", "glyph", "goal", "target", "count", "reward", "class", "background", "welcome",
                "title", "speech", "ending", "log", "history", "event");
            string id = e.Required("id");
            var goal = e.Choice<Goal>("goal");
            string? target = (string?)e.Attribute("target"), reward = (string?)e.Attribute("reward");
            if (e.Name != "Scenario" || e.HasElements || All.Any(d => d.Id == id) ||
                reward != null && !ItemDefinitions.All.ContainsKey(reward) ||
                goal == Goal.Custom && e.Attribute("class") == null ||
                goal == Goal.Item && !ItemDefinitions.All.ContainsKey(target ?? "") ||
                goal == Goal.Skill && !ModApi.ActionSkills.Contains(target) ||
                goal == Goal.Hunt && string.IsNullOrWhiteSpace(target))
                throw e.Error($"物語 {id} の目標、報酬、重複を確認してください。");
            string Key(string key)
            {
                string value = e.Required(key);
                if (!Loc.Keys.ContainsKey(value)) throw e.Error($"翻訳キー {value} がありません。");
                try { _ = string.Format(Loc.Keys[value], key is "history" or "welcome" ? new object[] { "" } : []); }
                catch (FormatException) { throw e.Error($"翻訳キー {value} の引数が不正です。"); }
                return value;
            }
            All.Add(new(id, Loc.Xml("Scenarios", id, "name", e.Required("name")),
                e.Attribute("glyph") == null ? '@' : e.Glyph(), goal, target,
                e.IntOr("count", 1, 1, goal == Goal.Skill ? 99 : 100000000), reward, Key("background"), e.Attribute("welcome") == null ? null : Key("welcome"),
                Key("title"), Key("speech"), Key("ending"), Key("log"), Key("history"), Key("event"),
                ModHooks.Bind<Scenario_Behavior>(e)));
        }
        int first = All.FindIndex(d => d.Id == Default);
        if (first < 0) throw root.Error("既定の物語が必要です。");
        (All[0], All[first]) = (All[first], All[0]);
    }

    internal static void Evaluate(Game game, Actor? victim = null, Actor? killer = null)
    {
        if (game.Won || game.AwaitingHeir) return;
        var s = Current(game);
        if (s.Objective == Goal.Hunt && victim?.Species == s.Target &&
            (killer == game.Player || killer?.Companion == true)) game.GoalKills++;
        bool complete = s.Objective switch
        {
            Goal.Boss => victim?.Role == Role.Boss,
            Goal.Hunt => game.GoalKills >= s.Count,
            Goal.Item => game.Player.Bag.Count(i => i.BaseId == s.Target && !Markets.Unpaid(i)) >= s.Count,
            Goal.Gold => game.Player.Gold >= s.Count,
            Goal.Towns => game.Sites.Count(a => a.IsTown && a.Discovered) >= s.Count,
            Goal.Skill => ModApi.ActionSkillLevel(game.Player, s.Target!) >= s.Count,
            _ => false
        };
        if (s.Handler is { } h && ModHooks.Enabled(h))
        {
            try { complete = h.Achieved(game, victim, killer, complete); }
            catch (Exception ex) { ModHooks.Failed(game, h, ex); }
        }
        if (!complete || game.Won || !game.Player.Alive) return;
        game.Won = true;
        if (s.Reward != null)
        {
            var gift = ModApi.CreateItem(game, s.Reward);
            if (Society.CanCarry(game.Player, [gift])) game.Player.ReceiveItem(gift);
            else Society.DropAt(game, game.Player, gift);
        }
        game.Log(Loc.T(s.Log));
        WorldGen.Record(game, Loc.T(s.Event), Loc.T(s.History, game.Player.Name));
        if (s.Handler is { } handler && ModHooks.Enabled(handler))
            try { handler.OnCompleted(game); }
            catch (Exception ex) { ModHooks.Failed(game, handler, ex); }
        if (ModHooks.Active) ModHooks.Completed(game);
    }
}

public abstract partial class GameMod
{
    public virtual void OnScenarioCompleted(Game game, string id) { }
    public virtual void OnJourneyStarted(Game game, string? kitId, bool inherited) { }
}

internal static partial class ModHooks
{
    internal static void Completed(Game g) => Notify(g, static (m, game) => m.OnScenarioCompleted(game, game.ScenarioId));
    internal static void Journey(Game g, string? kit) => Notify(g, (m, game) => m.OnJourneyStarted(game, kit, kit == null));
}
