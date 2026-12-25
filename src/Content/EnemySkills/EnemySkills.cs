using System.Xml.Linq;

namespace Resanagia;

public abstract class EnemySkill_Behavior : DefinitionBehavior
{
    public virtual int Score(Game game, Actor caster, Actor target, int score) => score;
    public virtual bool CanCast(Game game, Actor caster, Actor target) => true;
    public virtual void Cast(Game game, Actor caster, Actor target, int power) { }
    public virtual void Interrupted(Game game, Actor caster) { }
}

public sealed record PendingSkill(string Id, int Target, int Remaining, int Z);

public partial class Actor
{
    public PendingSkill? ChargingSkill;
}

internal static class EnemySkills
{
    internal sealed record Technique(string Id, int Range, int Cost, int Min, int Max, int Windup, bool Self,
        bool Hurt, bool Magic, int Score, int Power, string? Attack, Essence? Effect, EnemySkill_Behavior? Handler)
    {
        internal bool Custom => Handler != null || Attack != null || Effect != null;
        internal int Cooldown(Game g) => Max == Min ? Min : g.Roll(Min, Max + 1);
    }

    static readonly Dictionary<string, Technique> rules = [];
    internal static Technique Default = null!;
    internal static int Skip, MaxRange;
    internal static Technique Get(string id) => rules.GetValueOrDefault(id, Default);
    internal static IEnumerable<string> Names => rules.Keys;
    internal static bool Custom(string id) => Get(id).Custom;
    internal static void Load(XElement root)
    {
        root.Only("range", "cost", "cooldownMin", "cooldownMax", "skipChanceDenominator");
        int low = root.Number("cooldownMin", 0, 100);
        MaxRange = root.Number("range", 1, 20);
        Default = new("", MaxRange, root.Number("cost", 0, 1000), low,
            root.Number("cooldownMax", low, 100), 0, false, false, false, 0, 0, null, null, null);
        Skip = root.Number("skipChanceDenominator", 0, 100);
        rules.Clear();
        foreach (var e in root.Elements())
        {
            e.Only("id", "range", "cost", "cooldownMin", "cooldownMax", "windup", "self", "hurt", "magic",
                "score", "power", "attack", "effect", "class");
            string id = e.Required("id");
            int min = e.IntOr("cooldownMin", Default.Min, 0, 100);
            var r = new Technique(id, e.IntOr("range", Default.Range, 1, 20), e.IntOr("cost", Default.Cost, 0, 1000),
                min, e.IntOr("cooldownMax", Math.Max(min, Default.Max), min, 100), e.IntOr("windup", 0, 0, 100),
                e.Flag("self"), e.Flag("hurt"), e.Flag("magic"), e.IntOr("score", 40, 0, 10000),
                e.IntOr("power", 5, 1, 10000), (string?)e.Attribute("attack"),
                e.Attribute("effect") == null ? null : e.Choice<Essence>("effect"), ModHooks.Bind<EnemySkill_Behavior>(e));
            if (e.Name != "Skill" || e.HasElements || id.Any(char.IsWhiteSpace) || !rules.TryAdd(id, r) ||
                r.Attack != null && (r.Effect != null || !ElementData.Attacks.ContainsKey(r.Attack)) ||
                !r.Custom && !ElementData.Attacks.ContainsKey(id) && !SharedEffects.Skill(id, out _) &&
                    id is not ("不死のブレス" or "吸血" or "地響き" or "治癒の歌" or "火矢" or "治癒"))
                throw e.Error($"敵技 {id} の ID、attack、effect または class を確認してください。");
            MaxRange = Math.Max(MaxRange, r.Range);
        }
    }

    internal static bool CanCast(Game g, Actor a, Actor foe, Technique r, bool requireMp = true)
    {
        if (requireMp && a.Mp < Faiths.Cost(a, r.Cost) || a.Distance(foe) > r.Range || r.Hurt && !Tactics.Hurt(a)) return false;
        if (r.Handler is not { } handler) return true;
        if (!ModHooks.Enabled(handler)) return false;
        try { return handler.CanCast(g, a, r.Self ? a : foe); }
        catch (Exception error) { ModHooks.Failed(g, handler, error); return false; }
    }

    internal static int Score(Game g, Actor a, Actor foe, Technique r)
    {
        if (r.Handler is not { } handler) return r.Score;
        try { return handler.Score(g, a, r.Self ? a : foe, r.Score); }
        catch (Exception error) { ModHooks.Failed(g, handler, error); return 0; }
    }

    internal static void Cast(Game g, Actor a, Actor foe, Technique r)
    {
        var target = r.Self ? a : foe;
        a.Mp -= Faiths.Cost(a, r.Cost);
        a.Cooldown = r.Cooldown(g);
        CombatVisuals.Spell(g, a, target, r.Id);
        if (target != a) CreatureLore.Engage(g, a, target);
        if (r.Attack != null)
            Sim.ElementHit(g, a, target, Sim.HitLocation(g, target), r.Power, r.Attack, r.Id, r.Magic);
        if (r.Effect is { } effect)
            Flora.Apply(g, target, effect, r.Power, a, r.Magic, SharedEffects.Seed(g, r.Id, a.Id));
        if (r.Handler is not { } handler || !ModHooks.Enabled(handler)) return;
        try { handler.Cast(g, a, target, r.Power); }
        catch (Exception error) { ModHooks.Failed(g, handler, error); }
    }

    internal static bool Resume(Game g, Actor a, PendingSkill pending)
    {
        var target = pending.Target == g.Player.Id ? g.Player : g.Actors.Find(other => other.Id == pending.Target);
        a.ChargingSkill = null;
        var r = Get(pending.Id);
        if (target is { Alive: true } && target.Z == pending.Z && a.Z == pending.Z && a.Silenced <= 0 &&
            a.Sleep <= 0 && a.Skills.Contains(pending.Id) && !Perception.Hidden(a, target) &&
            Sim.Clear(g, a.X, a.Y, target.X, target.Y, a.Z) && CanCast(g, a, target, r))
        {
            if (pending.Remaining <= 1) return Sim.Skill(g, a, target, pending.Id);
            a.ChargingSkill = pending with { Remaining = pending.Remaining - 1 };
            return true;
        }
        if (r.Handler is { } handler && ModHooks.Enabled(handler))
        {
            try { handler.Interrupted(g, a); }
            catch (Exception error) { ModHooks.Failed(g, handler, error); }
        }
        return false;
    }
}
