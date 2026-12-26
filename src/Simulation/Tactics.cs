namespace Resanagia;

// Plan against the live actor, inventory and line of fire. Only the chosen
// action rolls accuracy, spends a charge, or moves an item out of a bag.
internal static class Tactics
{
    internal static void Supply(Game g, Actor a)
    {
        if (a.Wits == Intellect.無し || a.Role is not (Role.Monster or Role.Giant or Role.Demon or
            Role.Beast or Role.Guard or Role.Recruit or Role.Resident) || a.CaravanId != 0 ||
            (a.Role is Role.Resident or Role.Guard or Role.Recruit) && Family.Child(a)) return;
        var rng = new Random(unchecked(g.Seed + 7927 * a.Id));
        if (rng.Next(100) >= (a.Role == Role.Resident ? 18 : a.Wits == Intellect.高い ? 80 : 45)) return;
        a.Bag.Add(ItemDefinitions.Supply(g, rng.Next(5) == 0 ? "antidote" : "healing"));
        if (a.Role == Role.Resident || rng.Next(3) == 0) return;
        if (a.Wits >= Intellect.人間並み && rng.Next(3) == 0 && Discipline.Spells(g).Any())
            a.Bag.Add(Wands.Make(g, rng, a.Level));
        else a.Bag.Add(ItemDefinitions.Supply(g, rng.Next(2) == 0 ? "fireScroll" : "healScroll"));
    }

    internal static bool Hurt(Actor a)
    {
        if (a.HasVitality && a.VitalHp * 3 <= a.MaxVitalHp * 2) return true;
        for (int i = 0; i < a.Hp.Length; i++) if (a.Hp[i] * 3 <= a.MaxHp[i] * 2) return true;
        return false;
    }

    static bool Poisoned(Actor a) => a.Poison > 0 || a.NervePoison > 0 || a.HiddenPoison > 0;
    static bool BodyCursed(Actor a) => a.BodyClock is { Doom: > 0 } or { Fever: > 0 } or { Still: > 0 } or { Wither: > 0 };
    static bool NeedsCare(Actor a) => Poisoned(a) || a.Burning > 0 || Hurt(a) || a.Mp < 4 || a.Stone > 0 ||
        a.Air <= 3 || a.Exposure > 0 || a.Hunger <= 35 || BodyCursed(a) || EquipmentCurse.Bound(a) ||
        a.Wounds.Exists(w => w.Bleeding);
    static bool Eligible(Actor a, Item i) => i.Identified && !Markets.Unpaid(i) &&
        i.WonderId.Length == 0 && i.Effect is not ("白紙" or Recall.Spell) && (ItemDefinitions.Behavior(i) is Item_Usable || i.Kind switch
        {
            Kind.Potion => !PotionMixing.Failed(i) && !Arrows.Oil(i.Effect),
            Kind.Scroll => true,
            Kind.Wand => a.Wits >= Intellect.人間並み && i.Charges > 0 && i.Formula != null,
            _ => false
        });

    static bool Inverted(Actor a, Essence e) => a.Passives.Contains("Undead") &&
        e is Essence.Heal or Essence.InstantHeal or Essence.Spring;
    static bool Returned(Actor foe) => foe.Passives.Contains("Reflect") || foe.Passives.Contains("Manavore");

    static int Benefit(Game g, Actor a, Essence e, bool combat) => e switch
    {
        Essence.Regrow when AnatomyRules.Failing(a) => 240,
        Essence.Regrow when a.Hp.Contains(0) => 105,
        _ when Inverted(a, e) => 0,
        Essence.Invisibility when combat && !Perception.Invisible(a) => 35,
        Essence.Infrared when combat && Perception.Range(a, true) == 0 => 14,
        Essence.Telepathy when combat && Perception.Range(a, false) == 0 => 14,
        Essence.Purify when BodyCursed(a) => a.BodyClock!.Doom > 0 ? 200 : 95,
        Essence.BreakCurse when EquipmentCurse.Bound(a) => 30,
        Essence.PurgeStone when a.Stone > 0 => 160,
        Essence.Air when a.Air <= 3 => 150,
        Essence.Douse or Essence.WashAway when a.Burning > 0 => 120,
        Essence.InstantHeal when Hurt(a) => 115,
        Essence.Staunch when a.Wounds.Exists(w => w.Bleeding) => 95,
        Essence.VitalSurge when a.HasVitality && a.VitalHp * 3 <= a.MaxVitalHp * 2 => 100,
        Essence.NullPoison when a.Poison > 0 || a.HiddenPoison > 0 => 112,
        Essence.ShareWounds when a.Wounds.Any(w => w.Slot < 2 && w.Loss > 1) => 48,
        Essence.Rescue when g.Actors.Append(g.Player).Any(t => t != a && t.Alive && t.Distance(a) <= 6 &&
            (a.Companion ? t == g.Player || t.Companion : t != g.Player && !t.Companion && t.Hostile == a.Hostile) && Hurt(t)) => 82,
        Essence.Shelter when a.Exposure > 0 => 75,
        Essence.Spring when Hurt(a) || Poisoned(a) => 65,
        Essence.Escape when combat && Hurt(a) => 55,
        Essence.Refuge when combat && a.Protection == 0 => 34,
        Essence.LastBreath when combat && !(a.BodyClock?.Lifeline > 0) => 38,
        Essence.Haste when combat && !(a.BodyClock?.Haste > 0) => 37,
        Essence.ManaShield when combat && a.Mp >= 10 && !(a.BodyClock?.Shield > 0) => 33,
        Essence.Repair when Society.Equipped(a).Any(i => i.Durability < 60) => 26,
        Essence.Charge when a.Bag.Any(w => Wands.NeedsCharge(w) && w.Charges == 0) => 25,
        Essence.Identify when a.Bag.Any(i => !i.Identified && !Markets.Unpaid(i)) => 5,
        Essence.Lunar when a.Z < 0 || g.Minute is < 360 or >= 1080 => a.Mp < 4 && a.Mp < a.MaxMp ? 40 : 0,
        Essence.Feast or Essence.Lunar when a.Hunger <= 35 => 45,
        Essence.Heal when Hurt(a) => 90,
        Essence.Antidote when Poisoned(a) => 110,
        Essence.Mana when a.Mp < 4 && a.Mp < a.MaxMp => 40,
        Essence.Ward when combat && a.Protection == 0 => 36,
        Essence.Light when combat && a.Torch == 0 => 12,
        Essence.Food when a.Hunger <= 35 => 45,
        _ => 0
    };

    static int Risk(string name) => ElementData.Attacks.TryGetValue(name, out var attack) ?
        Math.Max(attack.Radius, attack.Touch.Any(rule => rule.Op == EffectOp.Conduct) ? 4 : 0) : 0;
    // Innate powers roll between 4 and 8 only after committing. Plan for the
    // largest possible area without disturbing the simulation's random stream.
    internal static int SharedScore(Game g, Actor a, Actor foe, string name, Essence effect)
    {
        if (!Discipline.Harmful(effect)) return Benefit(g, a, effect, true);
        if (a.Wits == Intellect.高い && (Returned(foe) || Passives.Blocks(foe, effect))) return 0;
        var risk = new EffectRisk(g);
        int power = Talents.Power(a, name, 8);
        risk.Shared(foe, effect, SpellAmplification.Apply(a, power), SharedEffects.Seed(g, name, a.Id));
        if (risk.Threatens(a, foe)) return 0;
        return Offense(a, foe, SharedEffects.Of(effect), 4);
    }

    static bool CanStrike(Game g, Actor a, Actor? foe, int range) => foe is { Alive: true } && a != foe && a.Z == foe.Z &&
        a.Distance(foe) <= range && Sim.Clear(g, a.X, a.Y, foe.X, foe.Y, a.Z);

    // Includes secondary hazards (explosion, clouds, conduction). A clever
    // caster also avoids catching friendly bystanders in those hazards.
    static bool Safe(Game g, Actor a, Actor target, int radius)
    {
        if (a.Distance(target) <= radius) return false;
        if (radius == 0 || a.Wits != Intellect.高い) return true;
        if (a.Companion && g.Player.Distance(target) <= radius) return false;
        return !g.Actors.Any(b => b.Alive && b != target && b.Hostile == a.Hostile && b.Distance(target) <= radius);
    }

    static int Offense(Actor a, Actor target, EffectDefinition effect, int power) =>
        Offense(a, target, effect.IgnoresResistance ? null : effect.Element, power);

    static int Offense(Actor a, Actor target, string? element, int power)
    {
        int rank = element != null && a.Wits == Intellect.高い ? Sim.Resistance(target, 1, element) : 0;
        return rank == 20 ? 0 : Math.Max(1, 26 + power - rank * 2);
    }

    internal static int FormulaScore(Game g, Actor a, Actor? foe, Formula f, bool potion, Item? source = null)
    {
        if (a.Wits == Intellect.低い && potion) return 1;
        var victim = f.Offensive ? foe : a;
        if (victim == null || f.Year > g.Year) return 0;
        if (potion && f.Offensive && (!CanStrike(g, a, foe, f.Range) || !g.At(victim.X, victim.Y, victim.Z).Walkable)) return 0;
        var encounter = !f.Spell ? f.Offensive ? Encounter.Drift : Encounter.Swallow :
            Arcana.Ground(f) ? Encounter.Drift : Encounter.Spell;
        bool valid(Dose d) => d.When == Trigger.滞在 ? f.Duration >= SpellShapes.Delay(f) && (f.Spell || f.Offensive) :
            Exposure.Enters(g, victim, d, encounter);
        if (a.Wits == Intellect.低い) return 1;
        if (!f.Offensive)
        {
            if (f.Effects.Any(d => Discipline.Harmful(d.Effect) || Inverted(a, d.Effect))) return 0;
            return f.Effects.Where(valid).Select(d => Benefit(g, a, d.Effect, foe != null)).DefaultIfEmpty().Max();
        }
        if (f.Spell && a.Wits == Intellect.高い && Returned(victim)) return 0;
        int bonus = EffectRisk.Bonus(a, f, source);
        f = SpellAmplification.ForCast(a, f, bonus, source);
        var risk = new EffectRisk(g);
        if (potion)
        {
            foreach (var t in g.Actors.Append(g.Player))
            {
                if (!t.Alive || t.Distance(victim) > f.Radius || !SpellShapes.Contains(g, f, t.X - victim.X, t.Y - victim.Y) ||
                    !Sim.Clear(g, victim.X, victim.Y, t.X, t.Y, t.Z)) continue;
                if (t == a || t != victim && a.Wits == Intellect.高い && (t == g.Player ? a.Companion : t.Hostile == a.Hostile)) return 0;
                risk.Dose(t, f, encounter, bonus);
            }
        }
        else
        {
            var aim = Arcana.Trace(g, a, f, victim.X, victim.Y);
            if (aim.Error.Length > 0 || !aim.Targets.Contains(victim) ||
                aim.Targets.Any(t => t == a || t != victim && t.Hostile == a.Hostile)) return 0;
            foreach (var t in aim.Targets) risk.Dose(t, f, encounter, bonus);
        }
        if (risk.Threatens(a, victim)) return 0;
        return f.Effects.Where(d => valid(d) && Discipline.Harmful(d.Effect))
            .Select(d => Offense(a, victim, SharedEffects.Of(d.Effect), d.Power)).DefaultIfEmpty().Max();
    }

    static int Score(Game g, Actor a, Actor? foe, Item i)
    {
        if (!Eligible(a, i)) return 0;
        if (ItemDefinitions.Behavior(i) is Item_Usable handler)
        {
            if (!ModHooks.Enabled(handler) || i.Durability <= 0) return 0;
            try { return handler.NpcScore(g, a, foe, i); }
            catch (Exception ex) { ModHooks.Failed(g, handler, ex); return 0; }
        }
        if (i.Formula is { } f) return FormulaScore(g, a, foe, f, i.Kind == Kind.Potion, i);
        if (i.Effect == Wands.ChargeSpell) return a.Bag.Any(w => Wands.NeedsCharge(w) && w.Charges == 0) ? 25 : 0;
        if (i.Effect == "鑑定") return a.Bag.Any(b => !b.Identified && !Markets.Unpaid(b)) ? 5 : 0;
        if (i.Kind == Kind.Scroll && (i.Effect == "火矢" || Spellcraft.Attack(i.Effect)))
        {
            string skill = i.Effect == "火矢" ? "火炎" : i.Effect;
            if (a.Wits == Intellect.高い && foe != null && Returned(foe)) return 0;
            if (!CanStrike(g, a, foe, 8) || a.Wits >= Intellect.人間並み && !Safe(g, a, foe!, Risk(skill))) return 0;
            return Offense(a, foe!, ElementData.Attacks[skill].Element, i.Power * 2);
        }
        if (a.Wits == Intellect.低い) return 1;
        if (a.Passives.Contains("Undead") && i.Effect is "治癒" or "解毒") return 0;
        return i.Effect switch
        {
            "治癒" => Benefit(g, a, Essence.Heal, foe != null),
            "解毒" => Benefit(g, a, Essence.Antidote, foe != null),
            "魔力" => Benefit(g, a, Essence.Mana, foe != null),
            "守護" => Benefit(g, a, Essence.Ward, foe != null),
            "灯明" => Benefit(g, a, Essence.Light, foe != null),
            "水" when a.Burning > 0 => 120,
            _ => 0
        };
    }

    internal static bool Useful(Game g, Actor a, Item i) => a.Wits != Intellect.無し && Eligible(a, i) &&
        (Score(g, a, null, i) > 0 || i.Formula?.Offensive == true || i.Effect is "火矢" or "守護" ||
         i.Kind == Kind.Scroll && Spellcraft.Attack(i.Effect));

    internal static bool Act(Game g, Actor a, Actor? foe = null)
    {
        if (a == g.Player || !a.Alive || a.Sleep > 0 || Sim.Immobilized(a) || a.Detained && !a.Companion ||
            a.Wits == Intellect.無し || a.Role == Role.Boss || a.CaravanId != 0 && a.Role == Role.Merchant ||
            foe == null && !NeedsCare(a) || foe != null && Perception.Hidden(a, foe)) return false;
        Item? item = null;
        Formula? spell = null;
        int best = 0, count = 0;
        foreach (var i in a.Bag)
        {
            int score = Score(g, a, foe, i);
            if (score <= 0) continue;
            if (a.Wits == Intellect.低い ? g.Roll(++count) == 0 : score > best)
            {
                best = score;
                item = i;
            }
        }
        if (a.Wits == Intellect.高い && a.Silenced <= 0 && a.Cooldown == 0 && a.Schools != null)
        {
            foreach (var name in a.Skills)
            {
                if (!a.Schools.ContainsKey(name) || Discipline.Spell(g, name) is not { } f || a.Mp < Faiths.Cost(a, f.Cost)) continue;
                int score = FormulaScore(g, a, foe, f, false);
                if (score > 0 && score + 4 > best) { spell = f; best = score + 4; }
            }
        }
        if (spell != null && Arcana.Cast(g, a, foe, spell)) { a.Cooldown = 3; return true; }
        if (item == null || !UseItem(g, a, foe, item)) return false;
        if (ModHooks.Active) ModHooks.Used(g, a, item);
        return true;
    }

    static bool UseItem(Game g, Actor a, Actor? foe, Item item)
    {
        if (ItemDefinitions.Behavior(item) is Item_Usable handler)
            return ModHooks.Use(g, a, item, handler, foe);
        bool witnessed = Sim.Witnessed(g, a, foe ?? a);
        if (item.Formula is { Spell: true } formula)
            return Arcana.Cast(g, a, foe, formula, item);
        if (item.Effect == Wands.ChargeSpell)
            return Wands.Recharge(g, a, a.Bag.First(w => Wands.NeedsCharge(w) && w.Charges == 0), item);
        if (!a.Bag.Remove(item)) return false;
        if (witnessed) g.Log(Loc.T("Log.Tactics.Act.01", a.DisplayName(g), item.Label));
        if (item.Formula is { Spell: false } potion)
        {
            if (a.Wits >= Intellect.人間並み && potion.Offensive && foe != null)
                Discipline.Place(g, potion, Discipline.Bonus(item), a, foe.X, foe.Y, a.Z);
            else Discipline.Apply(g, a, potion, Discipline.Bonus(item));
        }
        else if (item.Kind == Kind.Potion)
        {
            if (item.Effect is "水" or "毒液" or "変異") Sim.Drink(g, item, a);
            else if (item.Effect == "魔力") a.Mp = Math.Min(a.MaxMp, a.Mp + item.EffectivePower);
            else if (item.Effect == "解毒") { Sim.Detox(a, item.EffectivePower); Sim.Heal(g, a, item.EffectivePower / 2); }
            else Sim.Heal(g, a, item.EffectivePower);
        }
        else
        {
            int power = Talents.Power(a, item.Effect, item.EffectivePower);
            switch (item.Effect)
            {
                case "治癒": Sim.Heal(g, a, 8 + power * 2); break;
                case "灯明": a.Torch += 120 + power * 15; break;
                case "守護": Sim.Ward(a, 30 + power * 5); break;
                case "鑑定": a.Bag.First(i => !i.Identified && !Markets.Unpaid(i)).Identified = true; break;
                default:
                    if (foe != null) CreatureLore.Engage(g, a, foe);
                    if (foe != null && Talents.AimSpell(g, a, item.Effect, witnessed))
                    {
                        string skill = item.Effect == "火矢" ? "火炎" : item.Effect;
                        CombatVisuals.Spell(g, a, foe, item.Effect);
                        Sim.ElementHit(g, a, foe, 1, 7 + power * 2, skill, item.Label, true);
                    }
                    return true;
            }
            Talents.TrainSpell(g, a, item.Effect);
        }
        return true;
    }

    internal static string? BestSkill(Game g, Actor a, Actor foe, bool requireMp = false)
    {
        if (a.Silenced > 0 || a.Schools == null && a.Distance(foe) > EnemySkills.MaxRange) return null;
        string? result = null;
        int best = 0;
        foreach (var name in a.Skills)
        {
            int score;
            if (a.Schools?.ContainsKey(name) == true && Discipline.Spell(g, name) is { } f)
            {
                if (requireMp && a.Mp < Faiths.Cost(a, f.Cost)) continue;
                score = FormulaScore(g, a, foe, f, false);
                if (score > best) { best = score; result = name; }
                continue;
            }
            var rule = EnemySkills.Get(name);
            if (!EnemySkills.CanCast(g, a, foe, rule, requireMp)) continue;
            if (rule.Custom) score = EnemySkills.Score(g, a, foe, rule);
            else if (SharedEffects.Skill(name, out var trait))
                score = SharedScore(g, a, foe, name, trait);
            else if (name is "治癒" or "治癒の歌") score = Benefit(g, a, Essence.Heal, true);
            else if (name == "吸血") score = Hurt(a) ? 50 : 25;
            else if (name == "地響き") score = 27;
            else if (ElementData.Attacks.TryGetValue(name == "火矢" ? "火炎" : name, out var attack) &&
                (!(attack.Magic || name == "火矢") || !Returned(foe)) &&
                Safe(g, a, foe, Risk(attack.Name))) score = Offense(a, foe, attack.Element, a.SpellRanks.GetValueOrDefault(name));
            else continue;
            if (score > best) { best = score; result = name; }
        }
        return result;
    }
}
