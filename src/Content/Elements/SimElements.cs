namespace Resanagia;

public sealed class Cloud
{
    public int X, Y, Z, Power;
    public int? Owner;
    public long Start, End;
    public string Effect = "";
    public bool Frozen, Magic;
}

public partial class Game
{
    public List<Cloud> Clouds = [];
    public uint EffectState;
}

public static partial class Sim
{
    internal static bool FireAt(Game g, int x, int y, int z) =>
        g.At(x, y, z).Terrain == Terrain.Lava || Cooking.Burning(g, x, y, z) ||
        Discipline.Covering(g, x, y, z).Any(Discipline.BurningField);

    internal static void FlameContact(Game g, int x, int y, int z)
    {
        if (g.At(x, y, z).Rope == null) return;
        if (g.ItemImpactDepth == 0) BurnRope(g, x, y, z);
        else (g.BurningRopes ??= []).Add((x, y, z));
    }

    public static int Resistance(Actor a, int slot, string element)
    {
        int native = a.Innate.GetValueOrDefault(element);
        if (element == "毒") native -= 4 * AnatomyRules.MissingPair(a, BodySlot.LeftKidney, BodySlot.RightKidney);
        if (a.Passives.Count > 0) native += Passives.Bonus(a, PassiveKind.Ward, element);
        return Math.Clamp(native + Society.Resistance(a, slot, element) + (a.Protection > 0 ? 10 : 0), -20, 20);
    }

    internal static int Scale(int amount, int steps) => (amount * (20 - Math.Clamp(steps, -20, 20)) + 10) / 20;

    // Isolate secondary effects, including those on remote floors, from encounter and pathfinding rolls.
    static int EffectRoll(Game g, int bound)
    {
        if (g.EffectState == 0) g.EffectState = unchecked((uint)g.Seed * 2246822519u) | 1;
        uint n = g.EffectState;
        n ^= n << 13;
        n ^= n >> 17;
        n ^= n << 5;
        g.EffectState = n;
        return (int)(n % (uint)bound);
    }

    internal static bool Applies(Game g, int chance, int resistance, int spell = 0)
    {
        int adjusted = Scale(Scale(chance, resistance), spell);
        return adjusted >= 100 || adjusted > 0 && EffectRoll(g, 100) < adjusted;
    }

    public static void ElementHit(Game g, Actor? attacker, Actor target, int slot, int damage, string element,
        string source, bool magic = false)
    {
        if (!target.Alive) return;
        using var impact = new ItemGuard.Impact(g);
        slot = AnatomyRules.Surface(target, slot);
        var attack = ElementData.Attacks[element];
        CreatureLore.Engage(g, attacker, target);
        magic |= attack.Magic;
        if (magic && attacker != null && target.Passives.Count > 0 && Passives.Intercept(g, attacker, target, damage,
            () =>
            {
                // Reflected magic hits the corresponding surface of the caster.
                // Slot numbers beyond the main regions differ between species.
                int reflected = AnatomyRules.Index(attacker, AnatomyRules.Kind(target, slot));
                if (reflected < 0) reflected = AnatomyRules.Region(target, slot);
                if (AnatomyRules.Missing(attacker, reflected)) reflected = 1;
                ElementHit(g, target, attacker, reflected, damage, element, "反射された" + attack.Name, true);
            })) return;
        if (attack.Element == "火炎" && damage > 0) FlameContact(g, target.X, target.Y, target.Z);
        int ward = Resistance(target, slot, attack.Element);
        if (CombatRules.Active)
            ward = CombatRules.Modify(g, new(attacker, target, null, null, slot, attack.Element), CombatStat.Resistance, ward);
        int spell = magic && attack.Element != "魔法" ? Resistance(target, slot, "魔法") : 0;
        int actual = Scale(Scale(damage, ward), spell);
        if (attack.Cloud != "")
        {
            bool frozen = attack.Evaporate > Temperature(g, target.X, target.Y, target.Z);
            g.Clouds.RemoveAll(c => c.X == target.X && c.Y == target.Y && c.Z == target.Z && c.Effect == attack.Name);
            g.Clouds.Add(new()
            {
                X = target.X,
                Y = target.Y,
                Z = target.Z,
                Effect = attack.Name,
                Owner = attacker?.Id,
                Power = damage,
                Frozen = frozen,
                Magic = magic,
                Start = g.Turn + 1,
                End = g.Turn + (frozen ? Game.TurnsPerDay : attack.Turns)
            });
            if (g.Frames != null && !frozen && attack.Radius > 0)
            {
                var cloud = g.Clouds[^1];
                CombatVisuals.Impact(g, target, attack.Name, (x, y) => InCloud(g, cloud, attack, x, y, cloud.Z));
            }
            if (Witnessed(g, attacker, target)) g.Log(frozen ? Loc.T("Log.SimElements.ElementHit.01") : Loc.T("Log.SimElements.ElementHit.02", attack.Cloud));
        }
        string wound = attack.Wound;
        foreach (var rule in attack.Touch)
        {
            if (rule.Threshold > damage || rule.Unguarded && ward > 0) continue;
            // Fire, corrosion and item transmutation use the protection of the item itself.
            if (rule.Op is EffectOp.Scorch or EffectOp.Acid or EffectOp.Shatter or EffectOp.BurnPaper or EffectOp.Soak or EffectOp.Taint)
            {
                AffectItems(g, target, attack, rule, damage, magic);
                continue;
            }
            if (rule.Op == EffectOp.Conduct)
            {
                // The medium carries the charge. Each exposed creature uses its own resistance.
                if (Applies(g, rule.Chance, 0)) Conduct(g, attacker, target, damage, magic);
                continue;
            }
            if (!Applies(g, rule.Chance, ward, spell)) continue;
            if (rule.Effect is { } shared)
                Flora.Apply(g, target, shared, rule.Amount, attacker, magic, SharedEffects.Seed(g, attack.Name, (int)shared));
            else if (rule.Op == EffectOp.Cut) wound = "切傷";
            else if (rule.Op == EffectOp.Frostbite) wound = "凍傷";
            else if (rule.Op == EffectOp.HolyBurn)
                Harm(g, attacker, target, slot, Scale(Scale(rule.Amount, ward), spell), source, wound: "火傷");
            else Ail(g, attacker, target, slot, rule, source);
            if (!target.Alive) return;
        }
        // Damage was scaled before secondary effects could change a resistance or destroy equipment.
        Harm(g, attacker, target, slot, actual, source, wound: wound);
        if (actual > 0 && target.Alive) ElementData.Impact(g, attacker, target, slot, attack, actual, magic);
        if (target.Role == Role.Guard && Immobilized(target)) Justice.ResolveRaids(g);
    }

    static void Ail(Game g, Actor? caster, Actor target, int slot, EffectRule rule, string source)
    {
        if (target.Passives.Count > 0 && rule.Op switch
        {
            EffectOp.Ignite => Passives.Blocks(target, Essence.Ignite),
            EffectOp.Dizzy => Passives.Blocks(target, Essence.Dizzy),
            EffectOp.Petrify => Passives.Blocks(target, Essence.Petrify),
            EffectOp.Stun => Passives.Blocks(target, Essence.Stun),
            EffectOp.Nerve => Passives.Blocks(target, Essence.Paralysis),
            _ => false
        }) return;
        int n = rule.Amount;
        switch (rule.Op)
        {
            case EffectOp.Ignite:
                if (g.At(target.X, target.Y, target.Z).Aquatic) return;
                target.BurnSlot = slot;
                target.IgnitedBy = caster?.Id;
                target.Burning = Math.Max(n, target.Burning);
                break;
            case EffectOp.Dizzy: target.Dizziness = Math.Max(n, target.Dizziness); break;
            case EffectOp.Stun: target.Paralysis = Math.Max(n, target.Paralysis); break;
            case EffectOp.Petrify: target.Stone = Math.Max(n, target.Stone); break;
            case EffectOp.Nerve: target.NervePoison = Math.Max(n, target.NervePoison); break;
            case EffectOp.Venom: AddPoison(target, n, caster); break;
            case EffectOp.SlowPoison:
                AddPoison(target, n, caster, delayed: true);
                return;
            case EffectOp.Mutate: Mutate(g, target); return;
            case EffectOp.Drain:
                int drained = Math.Min(target.Mp, n);
                target.Mp -= drained;
                if (caster != null) caster.Mp = Math.Min(caster.MaxMp, caster.Mp + drained);
                if (Witnessed(g, caster, target)) g.Log(Loc.T("Log.SimElements.Ail.01", source, Who(g, target), drained));
                return;
        }
        if (Ally(target)) g.Log($"{source} → {Who(g, target)}  " + (rule.Op == EffectOp.Venom ? Loc.T("Log.SimElements.Ail.02", target.Poison) : Statuses(target)));
    }

    static void AffectItems(Game g, Actor target, ElementAttack attack, EffectRule rule, int power, bool magic)
    {
        if (target.Protection > 0) return;
        if (rule.Op is EffectOp.Scorch or EffectOp.Acid)
        {
            if (!Applies(g, rule.Chance, 0)) return;
            if (rule.Op == EffectOp.Scorch) ExposeGear(g, target, Hazard.Fire, power * rule.Amount, magic);
            else ExposeGear(g, target, Hazard.Corrosion, rule.Amount, magic);
            return;
        }
        int ward = Society.Resistance(target, -1, attack.Element);
        int spell = magic ? Society.Resistance(target, -1, "魔法") : 0;
        if (!Applies(g, rule.Chance, ward, spell)) return;
        bool water = rule.Op is EffectOp.Soak or EffectOp.Taint;
        if (rule.Op == EffectOp.Shatter) ExposeGear(g, target, Hazard.Lightning, rule.Amount, magic);
        var candidates = Inventory.Exposed(target, water).Where(i =>
        {
            var m = MaterialDefinitions.Of(i);
            if (m == null) return false;
            if (water) return m.WaterWeak && i.Kind is Kind.Book or Kind.Scroll or Kind.Potion;
            return rule.Op == EffectOp.Shatter ? m.Group == "gem" : m.Burns;
        }).ToArray();
        if (candidates.Length == 0) return;
        Item item = candidates[EffectRoll(g, candidates.Length)];
        string label = item.Label;
        if (water)
        {
            if (ItemGuard.Blocks(g, target, item)) return;
            if (item.Kind == Kind.Potion)
            {
                item.Effect = rule.Op == EffectOp.Taint ? "毒液" : "水";
                item.Name = item.Appearance = item.Effect;
                item.Formula = null;
                item.Identified = true;
                item.Price = 1;
                item.Rarity = Rarity.Common;
            }
            else Journals.Blank(item);
            if (Ally(target)) g.Log(Loc.T("Log.SimElements.AffectItems.01", label, item.Label));
        }
        else if (Inventory.Destroy(target, item, g) && Ally(target))
            g.Log(Loc.T("Log.SimElements.AffectItems.02", label) + (rule.Op == EffectOp.Shatter ? Loc.T("Log.SimElements.AffectItems.03") : Loc.T("Log.SimElements.AffectItems.04")));
    }

    static bool Conducts(Actor a) => Society.Equipped(a).Any(i => MaterialDefinitions.Of(i)?.Conductive == true);

    // Walk only the connected water and conductive equipment, on the impact floor.
    internal static IEnumerable<(Actor Target, int Loss)> Conducted(Game g, Actor first)
    {
        bool Wet(int x, int y) => g.At(x, y, first.Z) is { Aquatic: true } or { Terrain: Terrain.Oasis or Terrain.Water or Terrain.Sea };
        if (!Wet(first.X, first.Y) && !Conducts(first)) yield break;
        var queue = new Queue<(int X, int Y, int D)>();
        queue.Enqueue((first.X, first.Y, 0));
        HashSet<(int, int)> seen = [(first.X, first.Y)];
        while (queue.TryDequeue(out var c))
        {
            foreach (var (dx, dy) in Cardinal)
            {
                int x = c.X + dx, y = c.Y + dy;
                if (!g.Inside(x, y, first.Z) || !seen.Add((x, y))) continue;
                var target = g.Player.Distance(x, y, first.Z) == 0 ? g.Player : g.Occupant(x, y, first.Z);
                if (!Wet(x, y) && (target == null || !Conducts(target))) continue;
                if (c.D < 3) queue.Enqueue((x, y, c.D + 1));
                if (target is { Alive: true }) yield return (target, c.D);
            }
        }
    }

    static void Conduct(Game g, Actor? attacker, Actor first, int power, bool magic)
    {
        foreach (var (target, loss) in Conducted(g, first))
        {
            int ward = Resistance(target, 1, "電撃"), spell = magic ? Resistance(target, 1, "魔法") : 0;
            if (Applies(g, 20, ward, spell)) target.Paralysis = Math.Max(2, target.Paralysis);
            Harm(g, attacker, target, 1, Scale(Scale(Math.Max(1, power / 2 - loss), ward), spell), "通電", wound: "電撃痕");
        }
    }

    static readonly (int X, int Y)[] Cardinal = [(1, 0), (-1, 0), (0, 1), (0, -1)];

    static void AdvanceClouds(Game g)
    {
        g.Clouds.RemoveAll(c => g.Turn > c.End || !ElementData.Attacks.ContainsKey(c.Effect));
        foreach (var c in g.Clouds)
        {
            if (!c.Frozen) continue;
            var effect = ElementData.Attacks[c.Effect];
            if (Temperature(g, c.X, c.Y, c.Z) < effect.Evaporate) continue;
            c.Frozen = false;
            c.Start = g.Turn;
            c.End = g.Turn + effect.Turns - 1;
        }
    }

    static bool InCloud(Game g, Cloud c, ElementAttack attack, int x, int y, int z)
    {
        if (z != c.Z || g.Turn > c.End) return false;
        int extent = c.Frozen ? 0 : Math.Min(Math.Max((int)(g.Turn - c.Start) + 1, 1), attack.Radius);
        return Math.Abs(x - c.X) <= extent && Math.Abs(y - c.Y) <= extent && Clear(g, c.X, c.Y, x, y, z);
    }

    public static string? CloudAt(Game g, int x, int y, int z)
    {
        foreach (var c in g.Clouds)
            if (ElementData.Attacks.TryGetValue(c.Effect, out var def) && InCloud(g, c, def, x, y, z))
                return c.Frozen ? "氷片" : def.Cloud;
        return null;
    }

    static void BreatheClouds(Game g, Actor a)
    {
        if (a.Protection > 0 || a.Marine || a.Z < 0 && g.At(a.X, a.Y, a.Z).Aquatic) return;
        foreach (var c in g.Clouds.ToArray())
        {
            if (c.Frozen || g.Turn < c.Start) continue;
            var effect = ElementData.Attacks[c.Effect];
            if (!InCloud(g, c, effect, a.X, a.Y, a.Z)) continue;
            using var impact = new ItemGuard.Impact(g);
            int ward = Resistance(a, 0, effect.Element);
            int spell = c.Magic && effect.Element != "魔法" ? Resistance(a, 0, "魔法") : 0;
            foreach (var rule in effect.Inhale)
            {
                if (c.Power < rule.Threshold || rule.Unguarded && ward > 0 || !Applies(g, rule.Chance, ward, spell)) continue;
                var owner = Originator(g, c.Owner);
                if (rule.Effect is { } shared)
                    Flora.Apply(g, a, shared, rule.Amount, owner, c.Magic, SharedEffects.Seed(g, effect.Name, (int)shared));
                else if (rule.Op == EffectOp.Choke) Harm(g, owner, a, 1, Scale(rule.Amount, spell), effect.Cloud, effect.Element, "吸入傷", impact: false);
                else Ail(g, owner, a, 1, rule, effect.Cloud);
                if (!a.Alive) return;
            }
        }
    }
}
