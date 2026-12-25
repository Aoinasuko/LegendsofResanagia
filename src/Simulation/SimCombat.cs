namespace Resanagia;

public partial class Game
{
    // During a single action the player can both take damage and regain HP.
    // Count the impacts, independently of any healing. Not part of saved state.
    internal long PlayerHits;
    // Transient, like PlayerHits. Keep the music steady between blows.
    internal long BattleUntil;
    internal void MarkCombat(Actor attacker, Actor target)
    {
        if ((attacker == Player || attacker.Companion) != (target == Player || target.Companion))
            BattleUntil = Turn + 4;
    }
}

public static partial class Sim
{
    // Wounds are measured relative to this creature's own limbs.
    static int Impairment(Actor a, int first)
    {
        int loss = 100 - a.Hp[first] * 50 / a.MaxHp[first] - a.Hp[first + 1] * 50 / a.MaxHp[first + 1];
        int ends = first == 2 ? AnatomyRules.MissingPair(a, BodySlot.LeftHand, BodySlot.RightHand) :
            AnatomyRules.MissingPair(a, BodySlot.LeftFoot, BodySlot.RightFoot);
        loss = Math.Min(100, loss + ends * 25);
        return a.MindLimb > 0 ? loss / 2 : loss;
    }
    // A score of ten in each ability preserves the ordinary 95 vs. 20 contest.
    static int Coordination(Actor a, Stat supporting) =>
        2 * Stats.Delta(a, Stat.器用) + Stats.Delta(a, supporting);
    public static int Accuracy(Actor a) => Accuracy(a, a.Weapon);
    static int Accuracy(Actor a, Item? weapon) =>
        Math.Clamp(95 + Coordination(a, Gear.Range(weapon) > 1 ? Stat.知力 : Stat.筋力) - Impairment(a, 2) * 55 / 100 +
            a.Precision + Society.Bonus(a, "命中") - (a.Dizziness > 0 ? 25 : 0) - (a.Confusion > 0 ? 30 : 0), 0, 150);
    static bool CanDodge(Actor a) => a.Sleep <= 0 && !Immobilized(a);
    public static int Evasion(Actor a) => !CanDodge(a) ? 0 :
        Math.Clamp(20 + Coordination(a, Stat.耐久) + (Talents.Level(a, Talent.回避) - 1) / 3 - Impairment(a, 4) / 5 +
            a.Dodge + Family.Evasion(a) + Society.Bonus(a, "回避") - (a.Dizziness > 0 ? 10 : 0)
            - 4 * AnatomyRules.MissingPair(a, BodySlot.LeftEar, BodySlot.RightEar)
            - (AnatomyRules.Lost(a, BodySlot.Tail) ? 8 : 0) - (AnatomyRules.Lost(a, BodySlot.Spine) ? 15 : 0), 0, 95);
    static bool Ally(Actor a) => a.Role == Role.Player || a.Companion;
    static string Who(Game g, Actor a) => a.Role == Role.Player ? Loc.T("Text.SimCombat.Who.01") : a.DisplayName(g);
    internal static bool Witnessed(Game g, Actor? attacker, Actor victim) =>
        Ally(victim) || (attacker != null && Ally(attacker)) ||
        (victim.Distance(g.Player) <= 5 && CanSee(g, victim));

    internal static int HitLocation(Game g, Actor target)
    {
        int roll = g.Roll(100);
        int location = roll < PartRules.Head ? 0 : roll < PartRules.Head + PartRules.Core ? 1 : g.Roll(2, 6);
        // Only intact surface parts can be selected directly. Preserve the
        // ordinary six-region table when the body has no other exterior.
        if (target.Hp.Length > 6 && EffectRoll(g, 100) < PartRules.Additional)
        {
            bool Exposed(int i) => target.Hp[i] > 0 && AnatomyRules.Surface(target, i) == i;
            int count = 0;
            for (int i = 6; i < target.Hp.Length; i++) if (Exposed(i)) count += PartRules.Of(target, i).Weight;
            if (count > 0)
            {
                int choice = EffectRoll(g, count);
                for (int i = 6; i < target.Hp.Length; i++)
                    if (Exposed(i) && (choice -= PartRules.Of(target, i).Weight) < 0) return i;
            }
        }
        // A creature bound to its skull can outlive the entire torso.
        return target.Hp[location] > 0 ? location : target.Hp[1] > 0 ? 1 : 0;
    }

    static void Harm(Game g, Actor? attacker, Actor target, int slot, int damage, string source, string element = "",
        string wound = "", Wound? continuing = null, string contest = "", bool impact = true, StrikeContext? strike = null)
    {
        if (!target.Alive || damage <= 0) return;
        if (attacker == target) attacker = null;
        if (attacker != null && impact && continuing == null) g.MarkCombat(attacker, target);
        if (element.Length > 0)
        {
            int ward = Resistance(target, slot, element);
            if (CombatRules.Active)
                ward = CombatRules.Modify(g, strike ?? new(attacker, target, null, null, slot, element), CombatStat.Resistance, ward);
            damage = Scale(damage, ward);
        }
        if (ModHooks.Active)
        {
            ModHooks.Damage(g, attacker, target, slot, ref damage);
            if (damage <= 0 || !target.Alive) return;
        }
        int dealt = Math.Min(damage, target.Hp[slot]);
        if (slot == 1 && dealt == target.Hp[1] && !target.HeadOnly && !target.HeartSpent && target.Passives.Contains("SpareHeart") &&
            !target.Erased && !target.UnderKnife && source != Flora.Label(Essence.InstantDeath) && source != Flora.Label(Essence.DeathClock))
        {
            target.HeartSpent = true;
            if (Witnessed(g, attacker, target)) g.Log(Loc.T("Log.SimCombat.Harm.01", Who(g, target)));
            dealt--;
        }
        if (dealt <= 0) return;
        if (target == g.Player) g.PlayerHits++;
        bool wasOut = target.Unconscious;
        if (wound.Length == 0) wound = ElementData.Attacks.GetValueOrDefault(element)?.Wound ??
            (source == "落下" ? "打撲" : "負傷");
        if (wound == "切傷" && target.Passives.Contains("Bloodless")) wound = "裂傷";
        if (wound == "凍傷" && Passives.Blocks(target, Essence.Frostbite)) wound = "冷傷";
        target.Sleep = 0;
        target.Alert = 8;
        bool visible = Witnessed(g, attacker, target);
        bool hidden = visible && Perception.Hidden(g, target);

        void DamagePart(int part, int loss, string cause, Wound? previous, string details)
        {
            target.Hp[part] -= loss;
            if (visible && !hidden) g.Log(Loc.T("Log.SimCombat.DamagePart.01", cause, Who(g, target), BodyPart(target, part), loss, details));
            if (target.Hp[part] > 0)
            {
                Injury(g, target, part, loss, wound, cause, previous, attacker);
                return;
            }
            AnatomyRules.Sever(target, part, attacker, g);
            if (visible && !hidden && !Perception.Hidden(g.Player, target))
            {
                g.Log(Loc.T("Log.SimCombat.DamagePart.02", Who(g, target), BodyPart(target, part)) + AnatomyRules.Detail(target, part));
                if (target.Alive && AnatomyRules.Failing(target)) g.Log(Loc.T("Log.SimCombat.DamagePart.03", AnatomyRules.LossPerTurn(target)));
            }
            if (part is 2 or 3 || AnatomyRules.Kind(target, part) is BodySlot.LeftHand or BodySlot.RightHand)
                Hands.DropUnusable(g, target);
        }

        if (hidden) g.Log(Loc.T("Log.SimCombat.Harm.02", source));
        DamagePart(slot, dealt, source, continuing, contest);
        // One impact, one vitality/death check. Organs under this surface independently
        // receive half the actual loss, without applying armor or resistance again.
        int internalLoss = 0;
        if (impact && continuing == null && dealt >= 2 && target.PartParents is { } parents)
        {
            for (int i = 6; target.Alive && i < parents.Length; i++)
            {
                if (parents[i] != slot || target.Hp[i] <= 0 || !Applies(g, target.PartChances![i], 0)) continue;
                int loss = Math.Min(target.Hp[i], dealt / 2);
                internalLoss += loss;
                DamagePart(i, loss, Loc.T("Log.SimCombat.Harm.03", source, BodyPart(target, slot)), null, "");
            }
        }
        VitalDamage(target, slot, dealt, internalLoss);
        if (target.Alive)
        {
            if (OrganDeath(g, target, attacker)) return;
            if (slot < 2 && AnatomyRules.Lethal(target, slot) && target.Hp[slot] * 10 < 3 * target.MaxHp[slot] && (target.Hp[slot] + dealt) * 10 >= 3 * target.MaxHp[slot])
                Passives.Trigger(g, target, PassiveKind.Crisis, target);
            if (!target.Alive) return;
            if (visible && target.Unconscious && !wasOut)
                g.Log(Loc.T("Log.SimCombat.Harm.04", Who(g, target)) + (CreatureLore.Certain(g, target) ? VitalStatus(target) : ""));
            if (target.Role == Role.Guard && target.Unconscious && !wasOut) Justice.ResolveRaids(g);
            return;
        }
        Die(g, attacker, target, visible);
    }

    internal static bool OrganDeath(Game g, Actor a, Actor? attacker = null)
    {
        if (!a.Alive || !a.HasVitality || a.VitalHp > 0 || !AnatomyRules.Failing(a)) return false;
        var cause = attacker ?? Originator(g, a.OrganSource);
        bool visible = Witnessed(g, cause, a);
        if (visible) g.Log(Loc.T("Log.SimCombat.OrganDeath.01", Who(g, a)));
        Die(g, cause, a, visible);
        return true;
    }

    static void Die(Game g, Actor? attacker, Actor target, bool visible)
    {
        if (target.Dead) return;
        target.Dead = true;
        target.Unconscious = false;
        if (visible) g.Log(Loc.T("Log.SimCombat.Die.01", Who(g, target)));
        if (attacker is { Diet: Diet.Carnivore } && target.Role == Role.Animal)
            Nutrition.Hunt(g, attacker, target);
        Society.OnDeath(g, target, attacker);
        if (ModHooks.Active) ModHooks.Death(g, attacker, target);
        if (attacker is { Alive: true })
        {
            Passives.Trigger(g, attacker, PassiveKind.Kill, attacker);
            Passives.Trigger(g, target, PassiveKind.Death, attacker);
        }
        Scenarios.Evaluate(g, target, attacker);
        if (target.IsBoss || target.Role is Role.Demon or Role.Giant or Role.Beast && attacker != null)
        {
            string name = target.DisplayName(g);
            if (target.Name != target.Species && !Perception.Hidden(g, target))
                name = Loc.T("Boss.Named", target.SpeciesLabel, name);
            string text = attacker != null ? Loc.T("Boss.Slain", attacker.DisplayName(g), name) :
                Loc.T("Boss.Fallen", g.Site(target.SiteId)?.Name, name);
            WorldGen.Record(g, Loc.T("Boss.Hunt"), text, target.IsBoss ? target.SiteId : 0);
        }
    }

    internal static void Provoke(Game g, Actor target)
    {
        // Even a missed arrow gives away the point it was fired from.
        Actor p = g.Player;
        CreatureLore.Engage(g, p, target);
        target.Pursuit = new Sighting(p.Id, p.X, p.Y, p.Z, g.Turn);
        if (target.Hostile) return;
        target.Hostile = true;
        target.Companion = false;
        target.Affinity = -100;
        target.Alert = 12;
        target.Sleep = 0;
        if (target.Role is not (Role.Resident or Role.Merchant or Role.Guard or Role.Recruit or Role.Captive)) return;
        Site? site = g.Site(target.SiteId);
        if (site is not { IsTown: true }) return;
        int response = 0;
        foreach (var actor in g.Actors)
        {
            if (!actor.Alive || actor.Companion || actor.SiteId != site.Id || actor == target || actor.Z != target.Z) continue;
            int outrage = Math.Clamp(25 + Personality.Change(actor, TraitEffect.Outrage), 1, 100);
            actor.Affinity = Math.Max(-100, actor.Affinity - outrage);
            if (actor.Role != Role.Guard || (site.Kind == SiteKind.Slum && actor.Distance(target.X, target.Y) > 4)) continue;
            actor.Alert = 36;
            actor.Sleep = 0;
            actor.Hostile = true;
            actor.Pursuit = target.Pursuit;
            response++;
        }
        g.Log(response > 0 ? Loc.T("Log.SimCombat.Provoke.01", site.Name) : Loc.T("Log.SimCombat.Provoke.02"));
    }

    enum Hazard { Fire, Corrosion, Impact, Lightning }

    static void Wear(Game g, Actor owner, Item? item, Hazard hazard, int amount, bool magic = false)
    {
        if (amount <= 0 || item is not { Durability: > 0 } || item.Rarity == Rarity.Unique || owner.Passives.Contains("IronGrip") ||
            MaterialDefinitions.Of(item) is not { } material) return;
        string? damage = hazard switch
        {
            Hazard.Fire when material.Burns => Loc.T("Text.SimCombat.Wear.01"),
            Hazard.Corrosion when material.Corrodes => Loc.T("Text.SimCombat.Wear.02"),
            Hazard.Lightning when material.Group == "gem" => Loc.T("Text.SimCombat.Wear.03"),
            Hazard.Impact when material.Brittle => item.Durability <= amount ? Loc.T("Text.SimCombat.Wear.04") : Loc.T("Text.SimCombat.Wear.05"),
            _ => null
        };
        if (damage == null || owner.Protection > 0) return;
        var element = hazard switch { Hazard.Fire => "火炎", Hazard.Corrosion => "毒", Hazard.Lightning => "電撃", _ => "物理" };
        int ItemWard(string name) => Society.Resistance(owner, -1, name) +
            item.Affixes.Where(f => f.Kind == AffixKind.Resist && f.Target == name && !f.Whole).Sum(f => f.Value);
        amount = Scale(amount, ItemWard(element));
        if (magic) amount = Scale(amount, ItemWard("魔法"));
        if (!ItemGuard.Damage(g, owner, item, amount)) return;
        if (Ally(owner)) g.Log(Loc.T("Log.SimCombat.Wear.01", Who(g, owner), item.Label, damage) +
            (item.Durability == 0 ? Loc.T("Log.SimCombat.Wear.02") : Loc.T("Log.SimCombat.Wear.03", item.Durability)));
    }

    static void ExposeGear(Game g, Actor owner, Hazard hazard, int amount, bool magic = false)
    {
        foreach (var item in Society.Equipped(owner)) Wear(g, owner, item, hazard, amount, magic);
    }

    internal static void Strike(Game g, Actor attacker, Actor defender)
    {
        if (!attacker.Alive || attacker.Unconscious || !defender.Alive || defender.Distance(attacker) > 1) return;
        Item? right = attacker.Weapon is { Durability: > 0 } main && !Gear.Bow(main) &&
            Hands.CanHold(attacker, WearSlot.MainHand, main) ? main : null;
        Item? left = Gear.At(attacker, WearSlot.OffHand) is { Durability: > 0 } off && Hands.CanHold(attacker, WearSlot.OffHand, off) ? off : null;
        Blow(g, attacker, defender, right ?? left, false);
        if (right != null && left is { Durability: > 0 } && attacker.Alive && !attacker.Unconscious && defender.Alive &&
            Gear.At(attacker, WearSlot.OffHand) == left && Hands.Left(attacker))
            Blow(g, attacker, defender, left, true);
    }

    public static bool Attack(Game g, Actor target)
    {
        if (g.Player.Unconscious || target == g.Player || !target.Alive || target.Distance(g.Player) > 1) return false;
        if (Gear.Range(g.Player.Weapon) > 1) return Shoot(g, target);
        Strike(g, g.Player, target);
        return true;
    }

    public static bool Cast(Game g, Actor target)
    {
        int bonus = Society.SpellPower(g.Player);
        if (bonus <= 0) { g.Log(Loc.T("Log.SimCombat.Cast.01")); return false; }
        if (!SpellStock.Check(g, g.Player, "火矢")) return false;
        if (!Mana.CanPay(g, g.Player, Talents.Cost(g.Player, "火矢"))) { g.Log(Loc.T("Log.SimCombat.Cast.02")); return false; }
        if (!Magic(g, target, SpellAmplification.Strength(g.Player, "火矢", bonus, false), true)) return false;
        return Mana.Pay(g, g.Player, "火矢", Talents.Cost(g.Player, "火矢"));
    }

    public static bool Magic(Game g, Actor target, int power, bool practice = false)
    {
        if (!g.Player.Alive || g.Player.Unconscious) return false;
        if (!target.Alive || target == g.Player || target.Distance(g.Player) > 8 ||
            !CanSee(g, target))
        {
            g.Log(Loc.T("Log.SimCombat.Magic.01"));
            return false;
        }
        Provoke(g, target);
        CombatVisuals.Spell(g, g.Player, target, "火矢");
        if (!practice || Talents.AimSpell(g, g.Player, "火矢"))
            ElementHit(g, g.Player, target, HitLocation(g, target), power, "火炎", "火矢", true);
        return true;
    }

    // True damage deliberately skips equipment, innate resistance and evasion.
    // Every body intersecting the ray can be hit, including a companion in front.
    static void Breath(Game g, Actor dragon, Actor target)
    {
        g.Log(Perception.Hidden(g, dragon) ? Loc.T("Log.SimCombat.Breath.01") : Loc.T("Log.SimCombat.Breath.02"));
        List<(int, int)>? breath = g.Frames == null ? null : [];
        int reachX = dragon.X + 6 * (target.X - dragon.X), reachY = dragon.Y + 6 * (target.Y - dragon.Y);
        foreach (var (x, y) in Line(dragon.X, dragon.Y, reachX, reachY))
        {
            if (!g.Inside(x, y, dragon.Z) || dragon.Distance(x, y) > 6) break;
            Tile t = g.At(x, y, dragon.Z);
            if (!t.Walkable && !t.Open) break;
            breath?.Add((x, y));
            Actor? victim = g.Player.Distance(x, y, dragon.Z) == 0 ? g.Player : g.Occupant(x, y, dragon.Z);
            if (victim != null)
                Harm(g, dragon, victim, HitLocation(g, victim), g.Roll(7, 12), "不死のブレス");
        }
        if (breath != null) CombatVisuals.Breath(g, dragon.Z, breath);
    }

    internal static bool Skill(Game g, Actor caster, Actor target, string? charged = null)
    {
        int distance = caster.Distance(target);
        if (Perception.Hidden(caster, target) || caster.Unconscious || caster.Silenced > 0 || caster.Cooldown > 0 || caster.Skills.Count == 0 || caster.Z != target.Z ||
            caster.Mp < Faiths.Cost(caster, EnemySkills.Default.Cost) && !caster.Skills.Any(s => caster.Mp >= Faiths.Cost(caster, EnemySkills.Get(s).Cost)) ||
            distance > Math.Max(EnemySkills.MaxRange, caster.Schools == null ? 0 : 10) || !Clear(g, caster.X, caster.Y, target.X, target.Y, caster.Z)) return false;
        bool boss = caster.Role == Role.Boss;
        bool tactical = !boss && caster.Wits == Intellect.高い;
        if (charged == null && !boss && !tactical && EnemySkills.Skip != 0 && g.Roll(EnemySkills.Skip) == 0) return false;
        string? known = charged ?? (tactical ? Tactics.BestSkill(g, caster, target, true) : g.Pick(caster.Skills));
        if (known == null) return false;
        if (!boss && caster.SpellRanks.ContainsKey(known) && Discipline.Spell(g, known) is { } formula)
        {
            if (caster.Wits >= Intellect.人間並み && Tactics.FormulaScore(g, caster, target, formula, false) <= 0) return false;
            if (!Arcana.Cast(g, caster, target, formula)) return false;
            caster.Cooldown = g.Roll(3, 7);
            return true;
        }
        var rule = EnemySkills.Get(known);
        if (!EnemySkills.CanCast(g, caster, target, rule)) return false;
        if (charged == null && rule.Windup > 0)
        {
            caster.ChargingSkill = new(known, target.Id, rule.Windup, caster.Z);
            if (Witnessed(g, caster, target)) g.Log(Loc.T("Combat.Charging", Who(g, caster), known));
            return true;
        }
        if (rule.Custom)
        {
            EnemySkills.Cast(g, caster, target, rule);
            return true;
        }
        string skill = known;
        if (SharedEffects.Skill(known, out var trait))
        {
            if (!boss && !tactical && caster.Wits == Intellect.人間並み &&
                Tactics.SharedScore(g, caster, target, known, trait) == 0) return false;
            var victim = Discipline.Harmful(trait) ? target : caster;
            caster.Cooldown = rule.Cooldown(g);
            caster.Mp -= Faiths.Cost(caster, rule.Cost);
            if (Witnessed(g, caster, victim)) g.Log(Loc.T("Log.SimCombat.Skill.01", Who(g, caster), Flora.Label(trait)));
            CombatVisuals.Spell(g, caster, victim, known);
            int amount = g.Roll(4, 9) / (AnatomyRules.Lost(caster, BodySlot.Gland) ? 2 : 1);
            Flora.Apply(g, victim, trait, SpellAmplification.Apply(caster, amount), caster, true, SharedEffects.Seed(g, known, caster.Id));
            return true;
        }
        if (skill == "火矢") skill = "火炎";
        if (skill == "治癒") skill = "治癒の歌";
        if (skill == "治癒の歌" && caster.Wits >= Intellect.人間並み && caster.Passives.Contains("Undead")) return false;
        if (!ElementData.Attacks.ContainsKey(skill) && skill is not ("不死のブレス" or "吸血" or "治癒の歌" or "地響き")) return false;
        if (skill == "石化の視線" && (target.Sleep > 0 ||
            Perception.Hidden(target, caster) || target == g.Player && !CanSee(g, caster))) return false;
        string source = Who(g, caster) + "の" + skill;
        if (skill != "治癒の歌") CreatureLore.Engage(g, caster, target);
        int power = g.Roll(4, 9);
        if (AnatomyRules.Lost(caster, BodySlot.Gland)) power /= 2;
        caster.Cooldown = rule.Cooldown(g);
        if (!boss)
        {
            caster.Mp -= Faiths.Cost(caster, rule.Cost);
            int rank = caster.SpellRanks.GetValueOrDefault(known, 1);
            power += Talents.Power(caster, known, rank) - 1;
            if (skill == "治癒の歌") Talents.TrainSpell(g, caster, known);
            else
            {
                int chance = Talents.SpellChance(caster, known);
                Talents.TrainSpell(g, caster, known);
                if (chance < 100 && g.Roll(100) >= chance)
                {
                    if (Witnessed(g, caster, target)) g.Log(source + Loc.T("Log.SimCombat.Skill.02"));
                    return true;
                }
            }
        }
        switch (skill)
        {
            case "不死のブレス":
                Breath(g, caster, target);
                break;
            case "吸血":
                CombatVisuals.Spell(g, caster, target, skill);
                Harm(g, caster, target, 1, SpellAmplification.Apply(caster, power), source, "魔法");
                // Stealing blood sustains vampires without applying a healing spell.
                if (caster.Alive) Heal(caster, 2);
                break;
            case "治癒の歌":
                CombatVisuals.Spell(g, caster, caster, skill);
                Heal(g, caster, SpellAmplification.Apply(caster, Math.Max(4, power)));
                if (!caster.Passives.Contains("Undead") && Witnessed(g, caster, target)) g.Log(source + Loc.T("Log.SimCombat.Skill.03"));
                break;
            case "地響き":
                CombatVisuals.Spell(g, caster, target, skill);
                ExposeGear(g, target, Hazard.Impact, power * 3);
                Harm(g, caster, target, 4, power, source, "物理");
                Harm(g, caster, target, 5, power, source, "物理");
                break;
            default:
                int slot = skill switch
                {
                    "致死毒の呪い" or "魔力吸収" => 1,
                    "凍傷の息" => g.Roll(2, 4),
                    _ => HitLocation(g, target)
                };
                int intensity = skill switch
                {
                    "灼熱の息" => power + 2,
                    "致死毒の呪い" or "革を蝕む霧" => Math.Max(3, power - 5),
                    "魔力吸収" => 0,
                    _ => power
                };
                if (skill == "麻痺毒の矢" && caster.Passives.Contains("Sniper")) intensity += 4;
                if (known == "火矢" || ElementData.Attacks[skill].Magic)
                    intensity = SpellAmplification.Apply(caster, intensity);
                CombatVisuals.Spell(g, caster, target, known);
                ElementHit(g, caster, target, slot, intensity, skill, source, known == "火矢");
                break;
        }
        return true;
    }

}
