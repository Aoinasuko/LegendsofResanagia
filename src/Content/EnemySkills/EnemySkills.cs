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

internal static partial class EnemySkills
{
    internal enum Pattern { Direct, Projectile, Ray, Cone, Burst }

    internal sealed record Technique(string Id, int Range, int Cost, int Min, int Max, int Windup, bool Self,
        bool Hurt, bool Magic, int Score, int Power, string? Attack, Essence? Effect, EnemySkill_Behavior? Handler)
    {
        internal bool Breath { get; init; }
        internal int PowerMax { get; init; }
        internal Pattern Shape { get; init; }
        internal int Radius { get; init; }
        internal int EffectPower { get; init; }
        internal int Chance { get; init; }
        internal bool Custom => Handler != null || Attack != null || Effect != null;
        internal int Cooldown(Game g) => Max == Min ? Min : g.Roll(Min, Max + 1);
    }

    static readonly Dictionary<string, Technique> rules = [];
    internal static Technique Default = null!;
    internal static int Skip, MaxRange;
    internal static Technique Get(string id) => rules.GetValueOrDefault(id, Default);
    internal static IEnumerable<string> Names => rules.Keys;
    internal static bool Custom(string id) => Get(id).Custom;

    internal static int Reach(Actor a, int minimum)
    {
        int reach = Math.Max(minimum, a.Schools != null ? 10 : a.LearnedArts.Count > 0 ? 8 : 0);
        foreach (string skill in a.Skills)
            reach = Math.Max(reach, Get(skill).Range);
        return reach;
    }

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
                "score", "power", "powerMax", "breath", "attack", "effect", "class",
                "shape", "radius", "effectPower", "chance");
            string id = e.Required("id");
            int min = e.IntOr("cooldownMin", Default.Min, 0, 100);
            var r = new Technique(id, e.IntOr("range", Default.Range, 1, 20), e.IntOr("cost", Default.Cost, 0, 1000),
                min, e.IntOr("cooldownMax", Math.Max(min, Default.Max), min, 100), e.IntOr("windup", 0, 0, 100),
                e.Flag("self"), e.Flag("hurt"), e.Flag("magic"), e.IntOr("score", 40, 0, 10000),
                e.IntOr("power", 5, 1, 10000), (string?)e.Attribute("attack"),
                e.Attribute("effect") == null ? null : e.Choice<Essence>("effect"), ModHooks.Bind<EnemySkill_Behavior>(e))
            {
                Shape = e.Attribute("shape") == null ? Pattern.Direct : e.Choice<Pattern>("shape"),
                Radius = e.IntOr("radius", 0, 0, 10),
                EffectPower = e.IntOr("effectPower", 0, 1, 10000),
                Chance = e.IntOr("chance", 100, 1, 100)
            };
            if (r.Shape != Pattern.Direct && (!r.Custom || r.Handler != null || e.Flag("breath")) ||
                r.Self && r.Shape is not (Pattern.Direct or Pattern.Burst) ||
                r.Shape is Pattern.Cone or Pattern.Burst && r.Radius == 0 ||
                r.Shape is Pattern.Direct or Pattern.Ray && r.Radius > 0 ||
                (e.Attribute("chance") != null || r.EffectPower > 0) && (r.Effect == null || e.Flag("breath")))
                throw e.Error($"敵技 {id} の形状・半径と追加効能を確認してください。");
            if (e.Flag("breath"))
            {
                if (r.Effect == null || r.Handler != null || r.Self || r.Attack != null)
                    throw e.Error("吐息には対象に与える effect を1つ指定してください。");
                r = r with { Breath = true, PowerMax = e.IntOr("powerMax", r.Power, r.Power, 10000) };
            }
            else if (e.Attribute("powerMax") != null) throw e.Error("powerMax は吐息専用です。");
            if (e.Name != "Skill" || e.HasElements || id.Any(char.IsWhiteSpace) || !rules.TryAdd(id, r) ||
                r.Attack != null && !ElementData.Attacks.ContainsKey(r.Attack) ||
                !r.Custom && !ElementData.Attacks.ContainsKey(id) && !SharedEffects.Skill(id, out _) &&
                    id is not ("吸血" or "地響き" or "治癒の歌" or "火矢" or "治癒"))
                throw e.Error($"敵技 {id} の ID、attack、effect または class を確認してください。");
            MaxRange = Math.Max(MaxRange, r.Range);
        }
    }

    internal static bool CanCast(Game g, Actor a, Actor foe, Technique r, bool requireMp = true)
    {
        if (requireMp && a.Mp < Faiths.Cost(a, r.Cost) || a.Distance(foe) > r.Range || r.Hurt && !Tactics.Hurt(a)) return false;
        if (r.Attack == "石化の視線" && (foe.Sleep > 0 || Perception.Hidden(foe, a) || foe == g.Player && !Sim.CanSee(g, a))) return false;
        if (r.Self && r.Effect is Essence.Heal or Essence.InstantHeal && a.Passives.Contains("Undead")) return false;
        if (r.Shape != Pattern.Direct)
        {
            var aim = Trace(g, a, foe, r);
            if (!aim.Targets.Contains(foe) || Unsafe(g, a, foe, aim.Targets)) return false;
        }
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
        if (r.Breath && r.Effect is { } breath)
        {
            Sim.Breath(g, a, foe, r, breath);
            return;
        }
        if (Sim.Witnessed(g, a, target)) g.Log(Loc.T("Log.SimCombat.Skill.01", a.DisplayName(g), Loc.Label(r.Id)),
            target != a && (target == g.Player || target.Companion) ? LogTone.Danger : LogTone.Normal);
        var aim = Trace(g, a, foe, r);
        if (r.Shape == Pattern.Cone) CombatVisuals.Breath(g, a.Z, aim.Cells);
        else if (r.Shape == Pattern.Direct) CombatVisuals.Spell(g, a, target, r.Id);
        else
        {
            CombatVisuals.Flight(g, a, aim.Path, r.Shape == Pattern.Ray, Ink.Aqua);
            if (r.Radius > 0) CombatVisuals.Burst(g, a.Z, aim.Cells, Ink.Aqua);
        }
        int power = r.Power;
        if (SkillDefinitions.HasSpell(r.Id) && r.Handler == null)
        {
            power = Talents.Power(a, r.Id, power);
            if (r.Magic) power = SpellAmplification.Apply(a, power);
            Talents.TrainSpell(g, a, r.Id);
        }
        foreach (var victim in aim.Targets)
        {
            if (!victim.Alive) continue;
            if (victim != a) CreatureLore.Engage(g, a, victim);
            if (r.Attack != null)
                Sim.ElementHit(g, a, victim, Sim.HitLocation(g, victim), power, r.Attack, r.Id, r.Magic);
            if (victim.Alive && r.Effect is { } effect && Sim.Applies(g, r.Chance, 0))
                Flora.Apply(g, victim, effect, r.EffectPower > 0 ? r.EffectPower : power,
                    a, r.Magic, SharedEffects.Seed(g, r.Id, a.Id), announce: false);
        }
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
