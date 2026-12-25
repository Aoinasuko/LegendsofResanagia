namespace Resanagia;

public static partial class Sim
{
    public static bool ShotClear(Game g, Actor target)
    {
        Actor p = g.Player;
        if (p.Weapon is not { } bow || !Hands.CanHold(p, WearSlot.MainHand, bow)) return false;
        int range = Gear.Range(bow);
        if (range <= 1 || !p.Alive || p.Unconscious || !target.Alive || target == p || p.Distance(target) > range ||
            !CanSee(g, target)) return false;
        foreach (var (x, y) in Line(p.X, p.Y, target.X, target.Y))
            if (g.Occupant(x, y, p.Z) is { } blocker && blocker != target) return false;
        return true;
    }

    public static bool Shoot(Game g, Actor target)
    {
        if (!Hands.Left(g.Player) || !Hands.Right(g.Player))
        {
            g.Log("弓を引くには両腕と両手が必要だ。義手か欠損再生で補おう。");
            return false;
        }
        if (!ShotClear(g, target)) { g.Log("射線が通らない。距離と遮蔽物を確かめよう。"); return false; }
        var arrow = Arrows.Ready(g.Player);
        if (arrow == null) { g.Log("使う矢を [Shift+O] で選ぼう。"); return false; }
        Arrows.Spend(g, arrow);
        Blow(g, g.Player, target, g.Player.Weapon, false, arrow);
        return true;
    }

    internal readonly record struct HitContest(int Aim, int Dodge)
    {
        public int Chance => Math.Clamp(Aim - Dodge, 1, 100);
        public bool Hits(int roll) => roll == 1 || Aim >= Dodge + roll;
    }

    internal static int AimScore(Actor attacker, Item? weapon, bool second = false)
    {
        int level = weapon == null ? Talents.Level(attacker, Talent.格闘) : Society.WeaponLevel(attacker, weapon.BaseId);
        return Accuracy(attacker, weapon) + Society.SkillAccuracy(level) - (second ? 10 : 0);
    }

    internal static HitContest PhysicalContest(Actor attacker, Actor defender, Item? weapon, bool second = false) =>
        new(AimScore(attacker, weapon, second), Evasion(defender));

    static void Blow(Game g, Actor attacker, Actor defender, Item? weapon, bool second, Item? arrow = null)
    {
        // Snapshot the matchup before the opening attack wakes the target or awards experience.
        bool mobile = CanDodge(defender);
        bool sleeping = defender.Sleep > 0;
        var contest = PhysicalContest(attacker, defender, weapon, second);
        int power = weapon == null ? Society.SkillDamage(Talents.Level(attacker, Talent.格闘)) : Society.WeaponPower(attacker, weapon);
        if (attacker == g.Player && !second) Provoke(g, defender);
        else if (defender == g.Player) CreatureLore.Engage(g, attacker, defender);
        int die = g.Roll(1, 101);
        string result = "";
        if (attacker == g.Player || defender == g.Player)
        {
            string aim = CreatureLore.Certain(g, attacker) ? contest.Aim.ToString() : "？";
            string dodge = CreatureLore.Certain(g, defender) ? contest.Dodge.ToString() : "？";
            result = $"  [命中 {aim} 対 回避 {dodge}＋{die}]";
        }
        if (weapon == null) Talents.Train(g, attacker, Talent.格闘);
        else Society.Practice(g, attacker, weapon);
        if (mobile) Talents.Train(g, defender, Talent.回避);
        Stats.Gain(g, attacker, Stat.器用, 2);
        if (!contest.Hits(die))
        {
            if (mobile) Stats.Gain(g, defender, Stat.器用, 3);
            if (Witnessed(g, attacker, defender)) g.Log(mobile
                ? $"{Who(g, attacker)}の攻撃を{Who(g, defender)}がかわした。{result}"
                : $"{Who(g, attacker)}の攻撃は外れた。{result}");
            return;
        }
        int roll = g.Roll(-1, 4);
        int attack = attacker.Attack + Stats.Attack(attacker) + Society.Bonus(attacker, "攻撃") + power + roll + (arrow?.Power ?? 0);
        int armor = Math.Max(0, defender.Defense + Society.Defense(defender));

        if (AnatomyRules.Lost(defender, BodySlot.Shell)) armor = Math.Max(0, armor - 4);
        int slot = HitLocation(g, defender);
        bool blade = Gear.Cuts(weapon);
        string source = Who(g, attacker) + (Gear.Range(weapon) > 1 ? "の矢" : second ? "の左手攻撃" : "の攻撃");
        List<(GearEffect Effect, int ItemId)>? bursts = null;
        if (attacker.Weapon != null || attacker.Armor != null || attacker.OtherGear.Count > 0)
        {
            foreach (var item in Society.Equipped(attacker))
            {
                if (item.Durability <= 0 || item.Kind == Kind.Weapon && item != weapon) continue;
                foreach (var f in item.Affixes)
                {
                    if (f.Kind == AffixKind.Slayer && (f.Target == defender.Species || f.Target == CreatureDefinitions.RaceOf(defender.Species)))
                    {
                        attack += f.Value;
                        source += $"【{f.Target}特効】";
                    }
                    if (f.Kind == AffixKind.Burst && g.Roll(100) < f.Chance) (bursts ??= []).Add((f, item.Id));
                }
            }
        }
        if (roll == 3)
        {
            Wear(g, attacker, weapon, Hazard.Impact, 8);
            var struck = defender.OtherGear.Values.FirstOrDefault(i => i.Durability > 0 &&
                i.Kind == Kind.Armor && Society.Covers(defender, i, slot));
            Wear(g, defender, struck ?? defender.Armor, Hazard.Impact, 8);
        }
        if (second) attack = attack * 2 / 3;
        if (attacker.Passives.Count > 0 || defender.Passives.Count > 0)
            Passives.ModifyAttack(g, attacker, defender, weapon, arrow != null, blade, sleeping, slot, ref attack, ref armor);
        int hp = defender.Hp[slot];
        Harm(g, attacker, defender, slot, Math.Max(1, attack - armor), source, "物理", blade ? "切傷" : "打撲", contest: result);
        if (defender.Alive && defender.Hp[slot] < hp)
        {
            Stats.Gain(g, defender, Stat.耐久, 4);
            Passives.Trigger(g, defender, PassiveKind.Retaliate, attacker);
            if (attacker.Alive) Passives.Trigger(g, attacker, PassiveKind.Hit, defender);
        }
        if (!attacker.Alive) return;
        if (arrow == null) Stats.Gain(g, attacker, Stat.筋力, 3);
        else
        {
            Stats.Gain(g, attacker, Stat.器用, 2);
            Stats.Gain(g, attacker, Stat.知力, 2);
        }
        if (arrow?.Formula is { Spell: false } dose && defender.Alive)
            Discipline.Apply(g, defender, dose, arrow.CoatPower - dose.Effects[0].Power, attacker);
        else if (arrow != null && arrow.Coating != "" && defender.Alive)
        {
            if (SharedEffects.Skill(arrow.Coating, out var coating))
                Flora.Apply(g, defender, coating, arrow.CoatPower, attacker, false, SharedEffects.Seed(g, arrow.Coating, arrow.Id));
            else ElementHit(g, attacker, defender, slot, arrow.CoatPower, arrow.Coating, "矢の" + arrow.Coating);
        }
        if (bursts == null) return;
        foreach (var (f, itemId) in bursts)
        {
            if (!attacker.Alive || !defender.Alive) break;
            string name = f.Target == "火炎" ? "火柱" : SharedEffects.SkillName(f.Target) + "の追撃";
            if (Witnessed(g, attacker, defender)) g.Log($"【付与】{name}が発動した！");
            if (SharedEffects.Skill(f.Target, out var effect))
                Flora.Apply(g, defender, effect, f.Value, attacker, true, SharedEffects.Seed(g, f.Target, itemId));
            else ElementHit(g, attacker, defender, HitLocation(g, defender), f.Value, f.Target, name, true);
        }
    }
}
