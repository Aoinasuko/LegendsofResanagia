namespace Resanagia;

internal static partial class Flora
{
    public static string Label(Essence effect) => SharedEffects.Of(effect).Name;

    public static string Amount(Essence effect, int power) => effect switch
    {
        Essence.Light => Loc.T("Text.PlantEffects.Amount.01", power * 12),
        Essence.Ward => Loc.T("Text.PlantEffects.Amount.02", power * 4),
        Essence.Sleep => Loc.T("Text.PlantEffects.Amount.03", Math.Min(12, power)),
        Essence.Paralysis => Loc.T("Text.PlantEffects.Amount.04", Label(effect), Math.Min(12, power)),
        Essence.Drowsy => Loc.T("Text.PlantEffects.Amount.05", power * 2),
        Essence.Ignite => Loc.T("Text.PlantEffects.Amount.06", power),
        Essence.Blast => Loc.T("Text.PlantEffects.Amount.07", power),
        Essence.Mutation => Label(effect),
        Essence.Enhance => Loc.T("Infusion.Effect", Enhancement.Max),
        Essence.Antidote => Loc.T("Text.PlantEffects.Amount.08", power),
        Essence.Pain => Loc.T("Text.PlantEffects.Amount.09", power),
        Essence.Fire or Essence.Frost or Essence.Shock => $"{Label(effect)} {power}",
        >= Essence.Air => $"{Label(effect)} {power}（{SharedEffects.Of(effect).Description}）",
        _ => $"{Label(effect)} +{power}"
    };

    public static void Apply(Game g, Actor a, Essence effect, int power, Actor? source = null, bool magic = false, int seed = 0)
    {
        if (!a.Alive || power <= 0 || g.ReactionDepth >= 6) return;
        using var impact = new ItemGuard.Impact(g);
        // A movement can cross a puddle, and a shock can create another
        // discharge. Bound these secondary effects without losing the source.
        g.ReactionDepth++;
        try
        {
            ApplyCore(g, a, effect, power, source, magic,
                seed == 0 ? SharedEffects.Seed(g, SharedEffects.Key(effect)) : seed);
        }
        finally { g.ReactionDepth--; }
    }

    static void ApplyCore(Game g, Actor a, Essence effect, int power, Actor? source, bool magic, int seed)
    {
        if (magic && source != null && a.Passives.Count > 0 && Discipline.Harmful(effect) &&
            Passives.Intercept(g, source, a, power, () => ApplyCore(g, source, effect, power, a, true, seed))) return;
        if (effect is Essence.Ignite or Essence.Scorch or Essence.BurnPaper)
            Sim.FlameContact(g, a.X, a.Y, a.Z);
        if (Passives.Blocks(a, effect)) return;
        if (ModHooks.Active)
        {
            ModHooks.Effect(g, source, a, effect, ref power);
            if (power <= 0 || !a.Alive) return;
        }
        var behavior = SharedEffects.Behavior(effect);
        if (behavior == null) switch (effect)
        {
            case <= Essence.Food or >= Essence.Air and <= Essence.Shelter:
                Wonders.ApplyBlessing(g, a, effect, effect switch { Essence.Light => power * 12, Essence.Ward => power * 4, _ => power }, source: source);
                if (effect == Essence.Heal && a.Passives.Contains("Undead")) return;
                if (a == g.Player || a.Companion)
                    g.Log(Loc.T("Log.PlantEffects.ApplyCore.02", (a == g.Player ? Loc.T("Log.PlantEffects.ApplyCore.01") : a.DisplayName(g)), Amount(effect, power)));
                return;
            case Essence.Blast:
                Sim.Blast(g, a, power, source, magic);
                return;
            case Essence.Fire or Essence.Frost or Essence.Shock:
                Sim.ElementHit(g, source, a, 1, power, Label(effect), Label(effect), magic);
                return;
            case <= Essence.Drowsy:
                Sim.PlantHazard(g, a, effect, power, source, magic, Label(effect));
                return;
        }

        var def = SharedEffects.Of(effect);
        if (def.Harmful)
        {
            CreatureLore.Engage(g, source, a);
            if (source == g.Player && a != source && !a.Hostile && !a.Companion) Sim.Provoke(g, a);
            if (effect != Essence.DragonBreath)
            {
                int ward = Sim.Resistance(a, 1, def.Element);
                int spell = magic && def.Element != "魔法" ? Sim.Resistance(a, 1, "魔法") : 0;
                if (!Sim.Applies(g, 100, ward, spell)) return;
                if (effect != Essence.DeathClock) power = Sim.Scale(Sim.Scale(power, ward), spell);
                if (power <= 0) return;
            }
        }
        if (behavior == null && Sim.Witnessed(g, source, a)) g.Log($"【{def.Name}】{(a == g.Player ? Loc.T("Log.PlantEffects.ApplyCore.01") : effect == Essence.Invisibility ? Loc.T("Log.PlantEffects.ApplyCore.03") : a.DisplayName(g))}");
        if (behavior != null)
        {
            if (!ModHooks.Enabled(behavior)) return;
            try { behavior.Apply(g, a, power, source, magic, seed); }
            catch (Exception ex) { ModHooks.Failed(g, behavior, ex); }
            if (Sim.OrganDeath(g, a, source)) return;
        }
        else if (effect >= Essence.Infrared) ExtraEffects.Apply(g, a, effect, power, source);
        else if (effect >= Essence.ShatterGear)
        {
            BodyEffects.Apply(g, a, effect, power, source, magic, seed);
            if (Sim.OrganDeath(g, a, source)) return;
        }
        else if (effect >= Essence.Pillar) Sim.FieldEffect(g, a, effect, power, source, magic, seed);
        else Sim.LegacyEffect(g, a, effect, power, source, magic);
        if (a.Role == Role.Guard && Sim.Immobilized(a)) Justice.ResolveRaids(g);
    }

    public static void Touch(Game g, Actor a, Plant plant, Actor? source = null) => Exposure.Contact(g, a, plant, source);

    public static void Spores(Game g, Actor a, Plant plant, Actor? source = null) => Exposure.Scatter(g, a, plant, source);
}

public static partial class Sim
{
    // Capture the victims once. A blast is a pressure wave, not another
    // exposure. Corpses and items created by the hit cannot detonate again.
    internal static void Blast(Game g, Actor center, int power, Actor? source, bool magic)
    {
        if (g.Frames != null) CombatVisuals.Impact(g, center, "爆発", (_, _) => true);
        var victims = g.Actors.Prepend(g.Player).Prepend(center)
            .Where(a => a.Alive && a.Distance(center) <= 1).Distinct().ToArray();
        foreach (var victim in victims)
        {
            CreatureLore.Engage(g, source, victim);
            int raw = victim == center ? power : (power + 1) / 2;
            int force = magic ? Scale(raw, Resistance(victim, 1, "魔法")) : raw;
            if (source == g.Player && victim != source && !victim.Companion && !victim.Hostile)
                Provoke(g, victim);
            Harm(g, source, victim, 1, force, "爆発", "物理", "打撲");
        }
    }

    // The resistance roll and the damage use the same rules as contact
    // effects. Poison already has a separate per-turn damage calculation.
    internal static void PlantHazard(Game g, Actor a, Essence effect, int power, Actor? source, bool magic, string name)
    {
        CreatureLore.Engage(g, source, a);
        string element = effect switch
        {
            Essence.Sleep or Essence.Drowsy => "精神",
            Essence.Mutation => "混沌",
            Essence.Ignite => "火炎",
            _ => "毒"
        };
        int ward = Resistance(a, 1, element), spell = magic ? Resistance(a, 1, "魔法") : 0;
        int strength = Scale(Scale(power, ward), spell);
        if (effect == Essence.Pain)
        {
            Harm(g, source, a, 1, strength, name, wound: "激痛", impact: false);
            if (!a.Alive) return;
        }
        if (!Applies(g, 100, ward, spell))
        {
            if (Ally(a)) g.Log(Loc.T("Log.PlantEffects.PlantHazard.01", Who(g, a), name));
            return;
        }
        switch (effect)
        {
            case Essence.Mutation: Mutate(g, a); return;
            case Essence.Pain: if (!Passives.Blocks(a, Essence.Dizzy)) a.Dizziness = Math.Max(a.Dizziness, Math.Clamp(strength / 2, 2, 12)); break;
            case Essence.Poison: AddPoison(a, power, source); break;
            case Essence.Paralysis: a.NervePoison = Math.Max(a.NervePoison, Math.Min(12, strength)); break;
            case Essence.Sleep:
                if (!a.HasVitality || strength <= 0) return;
                KnockOut(a, Math.Min(12, strength));
                if (OrganDeath(g, a, source)) return;
                break;
            case Essence.Drowsy: a.Drowsy = Math.Max(a.Drowsy, strength * 2); break;
            case Essence.Ignite:
                if (g.At(a.X, a.Y, a.Z) is { Aquatic: true } or { Terrain: Terrain.Water or Terrain.Oasis or Terrain.Sea }) return;
                a.Burning = Math.Max(a.Burning, strength);
                a.IgnitedBy = source?.Id;
                a.BurnSlot = 1;
                break;
            default: throw new ArgumentOutOfRangeException(nameof(effect));
        }
        if (a.Role == Role.Guard && Immobilized(a)) Justice.ResolveRaids(g);
        if (Witnessed(g, source, a))
        {
            string result = effect switch
            {
                Essence.Poison => Loc.T("Text.PlantEffects.PlantHazard.01", power),
                Essence.Pain => Loc.T("Text.PlantEffects.PlantHazard.02", a.Dizziness),
                Essence.Paralysis => Loc.T("Text.PlantEffects.PlantHazard.03", a.NervePoison),
                Essence.Drowsy => Loc.T("Text.PlantEffects.PlantHazard.04", a.Drowsy),
                Essence.Ignite => Loc.T("Text.PlantEffects.PlantHazard.05", a.Burning),
                _ => CreatureLore.Certain(g, a) ? VitalStatus(a) : Loc.T("Text.PlantEffects.PlantHazard.06")
            };
            g.Log($"{name} → {Who(g, a)}  {result}");
        }
    }
}
