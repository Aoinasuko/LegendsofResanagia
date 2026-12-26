namespace Resanagia;

internal static class Spellcraft
{
    public static bool Attack(string effect) => ElementData.Attacks.ContainsKey(effect);
    public static string Details(string effect, bool onHit = false)
    {
        if (effect == Recall.Spell) return Loc.T("Recall.Description");
        if (!ElementData.Attacks.TryGetValue(effect, out var skill)) return "";
        string text = onHit ? Loc.T("ItemPage.Impact", Loc.Label(skill.Element))
            : Loc.T("Text.Spellcraft.Details.01", skill.Element);
        if (skill.Touch.Length > 0) text += Loc.T("Text.Spellcraft.Details.02") + string.Join("・", skill.Touch.Select(RuleDescription));
        if (skill.Cloud != "") text += Loc.T("Text.Spellcraft.Details.03", skill.Cloud, skill.Radius);
        if (skill.Inhale.Length > 0) text += Loc.T("Text.Spellcraft.Details.04") + string.Join("・", skill.Inhale.Select(RuleDescription));
        return text + Loc.T("Text.Spellcraft.Details.05");
    }

    internal static string RuleDescription(EffectRule rule)
    {
        string result = rule.Op switch
        {
            EffectOp.Scorch => Loc.T("Text.Spellcraft.Describe.01"),
            EffectOp.Ignite => Loc.T("Text.Spellcraft.Describe.02"),
            EffectOp.BurnPaper => Loc.T("Text.Spellcraft.Describe.03"),
            EffectOp.Acid => Loc.T("Text.Spellcraft.Describe.04"),
            EffectOp.Venom => Loc.T("Text.Spellcraft.Describe.05", rule.Amount),
            EffectOp.Choke => Loc.T("Text.Spellcraft.Describe.06"),
            EffectOp.Soak => Loc.T("Text.Spellcraft.Describe.07"),
            EffectOp.Taint => Loc.T("Text.Spellcraft.Describe.08"),
            EffectOp.Frostbite => Loc.T("Text.Spellcraft.Describe.09"),
            EffectOp.Conduct => Loc.T("Text.Spellcraft.Describe.10"),
            EffectOp.Shatter => Loc.T("Text.Spellcraft.Describe.11"),
            EffectOp.Stun => Loc.T("Text.Spellcraft.Describe.12"),
            EffectOp.SlowPoison => Loc.T("Text.Spellcraft.Describe.13"),
            EffectOp.Nerve => Loc.T("Text.Spellcraft.Describe.14"),
            EffectOp.Dizzy => Loc.T("Text.Spellcraft.Describe.15"),
            EffectOp.Petrify => Loc.T("Text.Spellcraft.Describe.16"),
            EffectOp.HolyBurn => Loc.T("Text.Spellcraft.Describe.17"),
            EffectOp.Mutate => Loc.T("Text.Spellcraft.Describe.18"),
            EffectOp.Cut => Loc.T("Text.Spellcraft.Describe.19"),
            EffectOp.Drain => Loc.T("Text.Spellcraft.Describe.20", rule.Amount),
            _ => rule.Op.ToString()
        };
        if (rule.Threshold > 0) result += Loc.T("Text.Spellcraft.Describe.21", rule.Threshold);
        if (rule.Unguarded) result += Loc.T("Text.Spellcraft.Describe.22");
        if (rule.Chance < 100) result += $" {rule.Chance}%";
        return result;
    }

    public static Item Make(Game g, string skill, Kind kind, int rank) =>
        ItemDefinitions.Materialize(g, Inscribe(skill, kind, rank, g.Year, formula: Discipline.Spell(g, skill)));

    internal static Item Inscribe(string skill, Kind kind, int rank, int year, int id = 0, Formula? formula = null)
    {
        formula ??= FixedFormulas.Template(skill);
        if (kind == Kind.Scroll && formula != null && !formula.Id.StartsWith("fixed-", StringComparison.Ordinal) &&
            !SharedEffects.Allows(formula, EffectSource.Scroll))
            throw new InvalidOperationException($"「{skill}」の効能は巻物に写せません。");
        var defs = ItemDefinitions.All.Values.Where(d => d.Kind == kind).ToList();
        var def = defs.Find(d => d.Effect == skill) ?? defs.First(d => d.Effect == "火矢");
        var i = def.Create(id, def.Materials[0]);
        i.Effect = skill;
        i.Formula = formula;
        i.Power = rank;
        i.Price = EffectPrices.Base(kind, skill, formula, rank, def.Price) + (rank - 1) * 3;
        i.Rarity = (Rarity)Math.Min(4, (rank - 1) / 2);
        i.Year = year;
        i.Name = $"{skill}の{(kind == Kind.Book ? "魔法書" : "巻物")}〈{rank}〉";
        i.Recipe = formula == null ? $"{skill}の術式を写したもの" : $"{formula.Year}年に生まれた「{skill}」の写し";
        i.Appearance = "藍色の封蝋";
        return i;
    }

    public static void AddStock(Game g, Actor mage, Random rng)
    {
        if (!ItemDefinitions.Spells.Any(mage.SpellRanks.ContainsKey))
        {
            foreach (var skill in ItemDefinitions.Spells.Concat(Guilds.Spells.Where(Attack).OrderBy(_ => rng.Next()).Take(2)))
            {
                if (!FixedFormulas.Stock(skill, Kind.Book)) continue;
                if (!mage.Skills.Contains(skill)) mage.Skills.Add(skill);
                mage.SpellRanks[skill] = rng.Next(1, 6);
            }
        }
        // Keep the merchant's established school and the former editions.
        // At each delivery the merchant also studies new local inventions.
        var school = new Random(unchecked(g.Seed + 7103 * mage.Id));
        var local = Discipline.Spells(g).OrderByDescending(Effect_Enhance.Targeted).ThenByDescending(f => f.SiteId == mage.SiteId)
            .ThenBy(f => f.SiteId == mage.SiteId ? -f.Year : school.Next()).Take(8).ToList();
        foreach (var f in local)
        {
            if (!mage.Skills.Contains(f.Name)) mage.Skills.Add(f.Name);
            mage.SpellRanks.TryAdd(f.Name, school.Next(1, 6));
            Arcana.Study(mage, f);
        }
        foreach (string spell in mage.SpellRanks.Keys.Where(s => Attack(s) || Discipline.Spell(g, s) != null))
        {
            if (FixedFormulas.Stock(spell, Kind.Book)) mage.Bag.Add(Make(g, spell, Kind.Book, mage.SpellRanks[spell]));
            if (FixedFormulas.Stock(spell, Kind.Scroll) && Discipline.CanInscribe(g, spell, Kind.Scroll)) mage.Bag.Add(Make(g, spell, Kind.Scroll, mage.SpellRanks[spell]));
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
        if (scroll == null && !p.Skills.Contains(skill)) return Fail(Loc.T("Log.Spellcraft.Cast.01"));
        if (scroll == null && !SpellStock.Check(g, p, skill)) return false;
        if (scroll == null && !Mana.CanPay(g, p, Talents.Cost(p, skill))) return Fail(Loc.T("Log.Spellcraft.Cast.02"));
        if (target == null || target == p || !target.Alive || target.Distance(p) > 8 || !Sim.CanSee(g, target))
            return Fail(Loc.T("Log.Spellcraft.Cast.03"));
        int power = scroll == null ? p.SpellRanks.GetValueOrDefault(skill, 1) : scroll.Power;
        int loss = scroll == null ? Mana.Reserve(g, p, skill, Talents.Cost(p, skill)) : 0;
        CombatVisuals.Spell(g, p, target, skill);
        Sim.Provoke(g, target);
        int hit = SpellAmplification.Strength(p, skill, Talents.Power(p, skill, power), scroll != null);
        if (Talents.AimSpell(g, p, skill))
            Sim.ElementHit(g, p, target, 1, Math.Max(1, hit), skill, skill, true);
        return Mana.Complete(g, loss);
    }
}
