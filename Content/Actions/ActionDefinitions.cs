namespace Resanagia;

public abstract class Action_Behavior : DefinitionBehavior
{
    public virtual string Unavailable(Game game) => "";
    public virtual bool Candidate(Game game, Actor target) => true;
    public virtual bool Execute(Game game, Actor target) => Execute(game);
    public virtual bool Execute(Game game) => false;
}

internal static class ActionDefinitions
{
    internal enum Selection { Self, Visible, Enemy, Friendly }
    internal enum Group { Explore = 1, Items, Society, Craft, Records }

    internal sealed record Entry(string Id, string Name, Group Category, string Info, bool Nearby, Action_Behavior Handler,
        Keys Key, bool Confirm, int Cost, Selection Target, int Range, SkillDefinition? Skill, int MinLevel, int Training)
    {
        public string Reason(Game game)
        {
            if (ModHooks.Enabled(Handler))
            {
                try
                {
                    if (Skill != null && Skill.Level(game.Player) < MinLevel) return Loc.T("Action.Skill", Skill.Name, MinLevel);
                    if (Skill != null && !Skill.CanLearn(game, game.Player)) return Loc.T("Action.Locked");
                    var reason = Handler.Unavailable(game) ?? "";
                    if (reason == "" && Target != Selection.Self && !Candidates(game).Any()) return Loc.T("Action.NoTarget");
                    return reason;
                }
                catch (Exception ex) { ModHooks.Failed(game, Handler, ex); }
            }
            return Loc.T("Action.Unavailable");
        }

        public IEnumerable<Actor> Candidates(Game game)
        {
            foreach (var a in game.Actors.Where(a => a.Alive && a.Distance(game.Player) <= Range && Sim.CanSee(game, a))
                         .OrderBy(a => a.Distance(game.Player)))
            {
                if (Target == Selection.Enemy && !a.Hostile || Target == Selection.Friendly && a.Hostile) continue;
                bool allowed;
                if (!ModHooks.Enabled(Handler)) yield break;
                try { allowed = Handler.Candidate(game, a); }
                catch (Exception ex) { ModHooks.Failed(game, Handler, ex); yield break; }
                if (allowed) yield return a;
            }
        }

        public bool Execute(Game game, Actor? actor = null)
        {
            if (Reason(game) != "") return false;
            if (Target != Selection.Self && (actor == null || !Candidates(game).Contains(actor))) return false;
            try
            {
                if (!(actor == null ? Handler.Execute(game) : Handler.Execute(game, actor))) return false;
                if (Training > 0) Skill?.Practice(game, game.Player, Training);
                return true;
            }
            catch (Exception ex) { ModHooks.Failed(game, Handler, ex); return false; }
        }
    }
    internal static readonly List<Entry> All = [];

    public static void Load()
    {
        var root = XmlData.Root("Actions.xml", "Actions");
        root.Only();
        All.Clear();
        foreach (var e in root.Elements())
        {
            e.Only("id", "name", "info", "group", "nearby", "class", "key", "confirm", "cost", "target", "range", "skill", "level", "training");
            string id = e.Required("id");
            if (e.Name != "Action" || e.HasElements || All.Any(r => r.Id == id))
                throw e.Error($"行動 {id} が重複しているか、形式が正しくありません。");
            Keys key = Keys.None;
            if (e.Attribute("key") != null)
            {
                string text = e.Required("key");
                var parsed = Enumerable.Range(0, 10).Select(i => Keys.D0 + i)
                    .Concat(Enumerable.Range(0, 26).Select(i => Keys.Shift | (Keys.A + i)));
                key = parsed.FirstOrDefault(k => Shortcuts.Available(k) && Shortcuts.Label(k) == text);
                if (key == Keys.None || All.Any(r => r.Key == key)) throw e.Error($"使用できないキーか重複です。{text}");
            }
            var skill = e.Attribute("skill") == null ? null : SkillDefinitions.All.FirstOrDefault(s =>
                s.Kind == SkillKind.Action && s.Id == e.Required("skill"));
            if (skill == null && (e.Attribute("skill") != null || e.Attribute("level") != null || e.Attribute("training") != null))
                throw e.Error("有効な行動技能 ID が必要です。");
            All.Add(new(id, Loc.Xml("Actions", id, "name", e.Required("name")), e.Choice<Group>("group"),
                Loc.Xml("Actions", id, "info", e.Required("info")), e.Flag("nearby"),
                ModHooks.Bind<Action_Behavior>(e) ?? throw e.Error("class が必要です。"), key, e.Flag("confirm"),
                e.IntOr("cost", 1, 0, 24), e.Attribute("target") == null ? Selection.Self : e.Choice<Selection>("target"),
                e.IntOr("range", 1, 1, 20), skill, e.IntOr("level", 1, 1, 99), e.IntOr("training", 0, 0, 100)));
        }
    }
}

internal sealed partial class Adventure
{
    void RunAction(ActionDefinitions.Entry row)
    {
        string reason = row.Reason(g);
        if (reason.Length != 0) { g.Log(reason); return; }
        void Choose(Actor? target)
        {
            void Perform() => Act(() => row.Execute(g, target), row.Cost > 0, row.Cost);
            if (row.Confirm) Confirm(Loc.T("Action.Confirm", row.Name), row.Info, Perform);
            else Perform();
        }
        if (row.Target == ActionDefinitions.Selection.Self) Choose(null);
        else Open(Loc.T("Action.Target"), row.Candidates(g).Select(a =>
            new Row(a.DisplayName(g) + "  " + Bearing(a.X, a.Y), row.Info, () => Choose(a))).ToList());
    }

    void AddActions(List<Choice> choices, bool nearby)
    {
        foreach (var row in ActionDefinitions.All)
        {
            if (nearby && !row.Nearby) continue;
            string why = row.Reason(g);
            if (nearby && why != "") continue;
            string key = row.Key == Keys.None || Settings.Bindings.ContainsValue(row.Key) ? "" : Shortcuts.Label(row.Key);
            choices.Add(new("action:" + row.Id, (int)row.Category, row.Name, key, row.Info,
                () => RunAction(row), why));
        }
    }
}
