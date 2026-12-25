namespace Resanagia;

// Spell names stay separate from action names and weapon base IDs. Reading a
// higher-rank book replaces the formula, never the practice invested in it.
internal enum Talent { 格闘, 回避, 交渉, 調教, 採食, 調合, 制圧, 水泳, 受け身, 料理, 武器鍛冶, 防具鍛冶, 製薬, 道具製作, 製本, 農業, 伐採, 採掘, 探知, 読書 }

public partial class Actor
{
    public Dictionary<string, int> ActionUses = [];
    public Dictionary<string, int> SpellUses = [];
    public Dictionary<string, int>? TechniqueUses, SkillFractions;
}

internal static class Talents
{
    public static int Points(Actor a, Talent talent) => SkillDefinitions.Action(talent).Points(a);
    public static int Level(Actor a, Talent talent) => SkillDefinitions.Action(talent).Level(a);
    public static int SpellLevel(Actor a, string name) => SkillDefinitions.Spell(a, name).Level(a);
    public static void Train(Game g, Actor a, Talent talent) => SkillDefinitions.Action(talent).Practice(g, a);

    public static void TrainSpell(Game g, Actor a, string name)
    {
        SkillDefinitions.Spell(a, name).Practice(g, a);
        Stats.Gain(g, a, Stat.知力, name == "鑑定" ? 7 : 3);
        Stats.Gain(g, a, Stat.魔力, 5);
    }

    public static int SpellBonus(Actor a, string name) => SpellBonus(a, SkillDefinitions.Spell(a, name));
    public static int SpellBonus(Actor a, SkillDefinition skill) =>
        (skill.Level(a) - 1) / 2 + Stats.Delta(a, Stat.魔力) / 2 + Society.Bonus(a, "魔力");

    public static int Power(Actor a, string name, int rank) => Math.Max(1, rank + SpellBonus(a, name));

    public static int SpellChance(Actor a, string spell) => SpellChance(a, SkillDefinitions.Spell(a, spell));
    public static int SpellChance(Actor a, SkillDefinition skill) =>
        Math.Clamp(88 + 2 * Stats.Delta(a, Stat.知力) + skill.Level(a) - 1 - (a.Confusion > 0 ? 25 : 0), 35, 100);

    // Validate the target and compute power before this point. A genuine attempt
    // consumes its action and resource even when the attack misses.
    public static bool AimSpell(Game g, Actor caster, string name, bool witnessed = true)
    {
        int chance = SpellChance(caster, name);
        bool hit = chance == 100 || g.Roll(100) < chance;
        TrainSpell(g, caster, name);
        if (!hit && witnessed) g.Log(Loc.T("Log.Talents.AimSpell.01", name) +
            (CreatureLore.Certain(g, caster) ? Loc.T("Log.Talents.AimSpell.02", chance) : ""));
        return hit;
    }

    public static int Cost(Actor a, string name) => name switch
    {
        "鑑定" => Math.Clamp(3 - (SpellLevel(a, name) - 1 + Stats.Delta(a, Stat.知力)) / 5, 1, 3),
        "灯明" => 2,
        "渡りの術" => 6,
        _ => a.Schools?.GetValueOrDefault(name)?.Cost ?? 4
    };

    public static int TravelRange(Actor a) => 1000 + (SpellLevel(a, "渡りの術") - 1) * 50;
    public static int Rapport(Actor a) => Math.Max(-1, (Level(a, Talent.交渉) - 1 + Stats.Delta(a, Stat.魅力)) / 3);
    public static int Discount(Actor a) => Math.Clamp(Level(a, Talent.交渉) - 1 + Stats.Delta(a, Stat.魅力), 0, 20);
    public static int TameThreshold(Actor a) => a.Diet == Diet.Carnivore ? 35 : 18;
    public static int Taming(Actor a) => Level(a, Talent.調教) - 1 + Stats.Delta(a, Stat.魅力);
    public static int Harvest(Actor a) => Math.Max(-3, Level(a, Talent.採食) - 1 + Stats.Delta(a, Stat.知力) / 2);
    public static int Coating(Actor a) => (Level(a, Talent.調合) - 1 + Stats.Delta(a, Stat.器用)) / 2;
    public static int Breath(Actor a) => Math.Max(5, Sim.MaxAir + (Level(a, Talent.水泳) - 1) / 2 + Stats.Delta(a, Stat.耐久) / 2);
    public static int Cushion(Actor a) => Math.Clamp((Level(a, Talent.受け身) - 1) * 3 + Stats.Delta(a, Stat.器用) * 2, 0, 70);
    public static int InitialUnrest(Actor a) =>
        Math.Clamp(10 - (Level(a, Talent.制圧) - 1 + 2 * Stats.Delta(a, Stat.筋力)) / 9, 0, 10);
}
