namespace Resanagia;

internal static class Spellcraft
{
    public static bool Attack(string effect) => ElementData.Attacks.ContainsKey(effect);
    public static string Details(string effect)
    {
        if (!ElementData.Attacks.TryGetValue(effect, out var skill)) return "";
        static string Describe(EffectRule rule)
        {
            string result = rule.Op switch
            {
                EffectOp.Scorch => "可燃性装備が燃える",
                EffectOp.Ignite => "着火",
                EffectOp.BurnPaper => "持ち物を焼く",
                EffectOp.Acid => "腐食",
                EffectOp.Venom => $"毒 +{rule.Amount}",
                EffectOp.Choke => "窒息",
                EffectOp.Soak => "水損",
                EffectOp.Taint => "薬を毒液に変える・水損",
                EffectOp.Frostbite => "凍傷",
                EffectOp.Conduct => "水・金属を伝う",
                EffectOp.Shatter => "宝石を砕く",
                EffectOp.Stun => "感電",
                EffectOp.SlowPoison => "遅効性の毒",
                EffectOp.Nerve => "神経麻痺",
                EffectOp.Dizzy => "めまい",
                EffectOp.Petrify => "石化",
                EffectOp.HolyBurn => "火傷",
                EffectOp.Mutate => "突然変異",
                EffectOp.Cut => "切傷",
                EffectOp.Drain => $"MP 吸収 {rule.Amount}",
                _ => rule.Op.ToString()
            };
            if (rule.Threshold > 0) result += $"（威力 {rule.Threshold} 以上）";
            if (rule.Unguarded) result += "（耐性なし）";
            if (rule.Chance < 100) result += $" {rule.Chance}%";
            return result;
        }
        string text = $"属性  {skill.Element}   射程 8 歩\n巻物は近くの敵に、習得した術は指定した相手に使う。";
        if (skill.Touch.Length > 0) text += "\n\n接触  " + string.Join("・", skill.Touch.Select(Describe));
        if (skill.Cloud != "") text += $"\n発生  {skill.Cloud}   半径 {skill.Radius} 歩";
        if (skill.Inhale.Length > 0) text += "\n吸入  " + string.Join("・", skill.Inhale.Select(Describe));
        return text + "\n表示は耐性による補正前の効能。";
    }

    public static Item Make(Game g, string skill, Kind kind, int rank) =>
        ItemKnowledge.Track(g, Inscribe(skill, kind, rank, g.Year, g.Id(), Discipline.Spell(g, skill)));

    internal static Item Inscribe(string skill, Kind kind, int rank, int year, int id = 0, Formula? formula = null)
    {
        var defs = ItemDefinitions.All.Values.Where(d => d.Kind == kind).ToList();
        var def = defs.Find(d => d.Effect == skill) ?? defs.First(d => d.Effect == "火矢");
        var i = def.Create(id, def.Materials[0]);
        i.Effect = skill;
        i.Formula = formula;
        i.Power = rank;
        i.Price += (rank - 1) * 3;
        i.Rarity = (Rarity)Math.Min(4, (rank - 1) / 2);
        i.Year = year;
        i.Name = $"{skill}の{(kind == Kind.Book ? "魔法書" : "巻物")}〈{rank}〉";
        i.Recipe = formula == null ? $"{skill}の術式を写したもの" : $"{formula.Year}年に生まれた「{skill}」の写し";
        i.Appearance = "藍色の封蝋";
        return i;
    }

    public static void AddStock(Game g, Actor mage, Random rng)
    {
        if (mage.SpellRanks.Count == 0)
        {
            foreach (var skill in ItemDefinitions.Spells.Concat(Guilds.Spells.Where(Attack).OrderBy(_ => rng.Next()).Take(2)))
            {
                if (!mage.Skills.Contains(skill)) mage.Skills.Add(skill);
                mage.SpellRanks[skill] = rng.Next(1, 6);
            }
        }
        // Keep the merchant's established school and the former editions.
        // At each delivery the merchant also studies new local inventions.
        var school = new Random(unchecked(g.Seed + 7103 * mage.Id));
        var local = Discipline.Spells(g).OrderByDescending(f => f.SiteId == mage.SiteId)
            .ThenBy(f => f.SiteId == mage.SiteId ? -f.Year : school.Next()).Take(8).ToList();
        foreach (var f in local)
        {
            if (!mage.Skills.Contains(f.Name)) mage.Skills.Add(f.Name);
            mage.SpellRanks.TryAdd(f.Name, school.Next(1, 6));
            Arcana.Study(mage, f);
        }
        foreach (string spell in mage.SpellRanks.Keys.Where(s => Attack(s) || Discipline.Spell(g, s) != null))
        {
            mage.Bag.Add(Make(g, spell, Kind.Book, mage.SpellRanks[spell]));
            mage.Bag.Add(Make(g, spell, Kind.Scroll, mage.SpellRanks[spell]));
        }
        if (rng.Next(5) == 0 && Guilds.Catalogue(g).Except(mage.SpellRanks.Keys).OrderBy(_ => rng.Next()).FirstOrDefault() is { } rare)
            mage.Bag.Add(Make(g, rare, Kind.Book, rng.Next(2, 6)));
    }

    public static bool Cast(Game g, Actor? target, string skill, Item? scroll = null)
    {
        var p = g.Player;
        bool Fail(string message) { g.Log(message); return false; }
        if (Discipline.Spell(g, skill) is { } formula)
            return Arcana.Cast(g, p, target, formula, scroll);
        if (!p.Alive || p.Unconscious || !Attack(skill)) return false;
        if (scroll == null && !p.Skills.Contains(skill)) return Fail("まだ習得していない。");
        if (scroll == null && !SpellStock.Check(g, p, skill)) return false;
        if (scroll == null && !Mana.CanPay(g, p, 4)) return Fail("魔力が足りない。必要 4 MP");
        if (target == null || target == p || !target.Alive || target.Distance(p) > 8 || !Sim.CanSee(g, target))
            return Fail("視界内の 8 歩以内に標的がいない。");
        int power = scroll == null ? p.SpellRanks.GetValueOrDefault(skill, 1) : scroll.Power;
        int loss = scroll == null ? Mana.Reserve(g, p, skill, 4) : 0;
        Sim.Provoke(g, target);
        int hit = 7 + Talents.Power(p, skill, power) * 2;
        if (Talents.AimSpell(g, p, skill))
            Sim.ElementHit(g, p, target, 1, Math.Max(1, hit), skill, skill, true);
        return Mana.Complete(g, loss);
    }
}
