using System.Xml.Linq;

namespace Resanagia;

public abstract class NpcAction_Behavior : DefinitionBehavior
{
    public virtual Actor? Target(Game game, Actor actor, Actor opponent) => opponent;
    public virtual int Score(Game game, Actor actor, Actor? target, int score) => score;
    public virtual bool Act(Game game, Actor actor, Actor? target) => false;
}

internal static class NpcActions
{
    internal enum Mode { Use, Shoot, Melee, Skill, Wait, Custom }
    internal sealed record Rule(Mode Action, bool Combat, Role? Role, string? Species, Intellect Mind, bool? Hurt, string? Trait,
        int TraitMin, int MaxHunger, int Range, int MinLevel, int MaxLevel, int Score, NpcAction_Behavior? Handler);
    static readonly List<Rule> rules = [];
    internal static bool Active => rules.Count > 0;
    internal static void Load(XElement root)
    {
        root.Only();
        rules.Clear();
        HashSet<string> ids = [];
        foreach (var e in root.Elements())
        {
            e.Only("id", "action", "combat", "role", "species", "mind", "hurt", "trait", "traitMin", "maxHunger", "range", "minTargetLevel", "maxTargetLevel", "score", "class");
            var action = e.Choice<Mode>("action");
            var handler = ModHooks.Bind<NpcAction_Behavior>(e);
            string? trait = (string?)e.Attribute("trait");
            bool combat = e.Flag("combat");
            int level = e.IntOr("minTargetLevel", 1, 1, ItemLevels.MaxLevel);
            if (e.Name != "Choice" || e.HasElements || !ids.Add(e.Required("id")) ||
                action == Mode.Custom && handler == null || !combat && (action is Mode.Melee or Mode.Shoot or Mode.Skill ||
                    e.Attribute("minTargetLevel") != null || e.Attribute("maxTargetLevel") != null) ||
                trait != null && !Personality.Axes.Any(a => a.Id == trait))
                throw e.Error("Choice の ID、行動、戦闘条件、性格、class を確認してください。");
            rules.Add(new(action, combat, e.Attribute("role") == null ? null : e.Choice<Role>("role"),
                (string?)e.Attribute("species"), e.Attribute("mind") == null ? Intellect.無し : e.Choice<Intellect>("mind"),
                e.Attribute("hurt") == null ? null : e.Flag("hurt"), trait,
                e.IntOr("traitMin", 0, -100, 100), e.IntOr("maxHunger", 100, 0, 1000),
                e.IntOr("range", 20, 1, 20), level, e.IntOr("maxTargetLevel", ItemLevels.MaxLevel, level, ItemLevels.MaxLevel),
                e.Number("score", 0, 10000), handler));
        }
    }

    internal static bool Act(Game g, Actor actor, Actor? target)
    {
        if (!Active || actor.Sleep > 0 || !actor.Alive || Sim.Immobilized(actor) ||
            target != null && (target.Z != actor.Z || !target.Alive || Perception.Hidden(actor, target) ||
                !Sim.Clear(g, actor.X, actor.Y, target.X, target.Y, actor.Z))) return false;
        Rule? best = null;
        Actor? chosen = null;
        int score = 0;
        foreach (var r in rules)
        {
            if (r.Combat != (target != null) ||
                r.Role != null && r.Role != actor.Role || r.Species != null && r.Species != actor.Species ||
                r.Mind > actor.Wits || actor.Hunger > r.MaxHunger || r.Hurt != null && r.Hurt != Tactics.Hurt(actor) ||
                r.Trait != null && (!actor.Traits.TryGetValue(r.Trait, out int trait) || trait < r.TraitMin)) continue;
            var handler = r.Handler;
            if (handler != null && !ModHooks.Enabled(handler)) continue;
            Actor? candidate = target;
            int points = r.Score;
            try
            {
                if (target != null)
                {
                    if (handler != null) candidate = handler.Target(g, actor, target);
                    if (candidate == null || actor.Distance(candidate) > r.Range ||
                        candidate.Level < r.MinLevel || candidate.Level > r.MaxLevel) continue;
                    if (candidate != target)
                    {
                        bool party(Actor a) => a == g.Player || a.Companion;
                        if (!candidate.Alive || candidate.Z != actor.Z ||
                            candidate != g.Player && !g.Actors.Contains(candidate) ||
                            r.Action != Mode.Custom && (candidate == actor || party(target) != party(candidate) ||
                                target.Hostile != candidate.Hostile) ||
                            Perception.Hidden(actor, candidate) ||
                            !Sim.Clear(g, actor.X, actor.Y, candidate.X, candidate.Y, actor.Z)) continue;
                    }
                }
                if (handler != null) points = handler.Score(g, actor, candidate, points);
            }
            catch (Exception error) when (handler != null) { ModHooks.Failed(g, handler, error); continue; }
            if (points > score) { best = r; score = points; chosen = candidate; }
        }
        if (best == null) return false;
        target = chosen;
        switch (best.Action)
        {
            case Mode.Wait: return true;
            case Mode.Use: return Tactics.Act(g, actor, target);
            case Mode.Skill: return Sim.Skill(g, actor, target!);
            case Mode.Shoot: return Sim.Shoot(g, actor, target!);
            case Mode.Melee:
                if (actor.Distance(target!) > 1) return false;
                Sim.Strike(g, actor, target!);
                return true;
            default:
                try { return best.Handler!.Act(g, actor, target); }
                catch (Exception error) { ModHooks.Failed(g, best.Handler!, error); return false; }
        }
    }
}
