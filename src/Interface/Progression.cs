using static Resanagia.Ink;

namespace Resanagia;

internal sealed partial class Adventure
{
    static string Signed(int value) => value.ToString("+0;-0;±0");
    static string AttributesOf(Func<Stat, int> value) =>
        string.Join("\n", Stats.All.Chunk(3).Select(group =>
            string.Join("   ", group.Select(stat => $"{Stats.Label(stat)} {value(stat),2}"))));

    Row AttributeRow(Stat stat)
    {
        int natural = Stats.Base(P, stat), xp = Stats.Xp(P, stat);
        int gear = Stats.Equipment(P, stat), mutation = Stats.Mutation(P, stat);
        int actual = Stats.Value(P, stat);
        string label = Loc.T("UI.Progression.AttributeRow.01", Stats.Label(stat), actual, Signed(actual - natural), xp, Stats.Threshold);
        var (effect, practice) = stat switch
        {
            Stat.筋力 => (Loc.T("UI.Progression.AttributeRow.02", Signed(Stats.Attack(P)), Signed(actual - 10)), Loc.T("UI.Progression.AttributeRow.03")),
            Stat.耐久 => (Loc.T("UI.Progression.AttributeRow.04", Signed((actual - 10) * 2), Signed(actual - 10), Signed(Stats.Defense(P)), Signed(actual - 10)), Loc.T("UI.Progression.AttributeRow.05")),
            Stat.器用 => (Loc.T("UI.Progression.AttributeRow.06", Signed(2 * (actual - 10))), Loc.T("UI.Progression.AttributeRow.07")),
            Stat.知力 => (Loc.T("UI.Progression.AttributeRow.08", Signed(actual - 10), Signed(actual - 10)), Loc.T("UI.Progression.AttributeRow.09")),
            Stat.魔力 => (Loc.T("UI.Progression.AttributeRow.10", Signed(2 * (actual - 10)), Signed((actual - 10) / 2)), Loc.T("UI.Progression.AttributeRow.11")),
            _ => (Loc.T("UI.Progression.AttributeRow.12", Talents.Discount(P), Signed(Talents.Taming(P))), Loc.T("UI.Progression.AttributeRow.13"))
        };
        var foods = ItemDefinitions.All.Values.Where(d => d.Kind == Kind.Food)
            .SelectMany(d => d.Nutrients.Where(n => n.Stat == stat).Select(n => $"{Loc.Label(d.Name)}  +{n.Xp}"));
        string bar = new string('#', xp / 5) + new string('.', 20 - xp / 5);
        string text = Loc.T("UI.Progression.AttributeRow.14", natural, Signed(gear), Signed(mutation)) +
            (Faiths.Attribute(P, stat) is > 0 and var blessing ? Loc.T("Faith.Bonus", blessing) : "") +
            Loc.T("UI.Progression.AttributeRow.15", bar, Stats.Threshold - xp) +
            Loc.T("UI.Progression.AttributeRow.16", effect, practice) + string.Join("\n", foods) +
            Loc.T("UI.Progression.AttributeRow.17");
        return new(label, text, null, actual > natural ? Moss : actual < natural ? Coral : Paper);
    }

    Row TalentRow(Talent talent)
    {
        var skill = SkillDefinitions.Action(talent);
        int level = skill.Level(P);
        var (action, result) = talent switch
        {
            Talent.格闘 => (Loc.T("UI.Progression.TalentRow.01"), Loc.T("UI.Progression.TalentRow.02", Society.SkillDamage(level), Society.SkillAccuracy(level))),
            Talent.回避 => (Loc.T("UI.Progression.TalentRow.03"), Loc.T("UI.Progression.TalentRow.04", (level - 1) / 3, Sim.Evasion(P))),
            Talent.交渉 => (Loc.T("UI.Progression.TalentRow.05"), Loc.T("UI.Progression.TalentRow.06", 2 + Talents.Rapport(P), 12 + Talents.Rapport(P), Talents.Discount(P))),
            Talent.調教 => (Loc.T("UI.Progression.TalentRow.07"), Loc.T("UI.Progression.TalentRow.08", Signed(Talents.Taming(P)), 15 + Talents.Taming(P), 30 + Talents.Taming(P))),
            Talent.採食 => (Loc.T("UI.Progression.TalentRow.09"), Loc.T("UI.Progression.TalentRow.10", Signed(Talents.Harvest(P)))),
            Talent.調合 => (Loc.T("UI.Progression.TalentRow.11"), Loc.T("UI.Progression.TalentRow.12", Signed(Talents.Coating(P)))),
            Talent.制圧 => (Loc.T("UI.Progression.TalentRow.13"), Loc.T("UI.Progression.TalentRow.14", Talents.InitialUnrest(P))),
            Talent.水泳 => (Loc.T("UI.Progression.TalentRow.15"), Loc.T("UI.Progression.TalentRow.16", Talents.Breath(P))),
            Talent.受け身 => (Loc.T("UI.Progression.TalentRow.17"), Loc.T("UI.Progression.TalentRow.18", Talents.Cushion(P))),
            Talent.農業 => (Loc.T("UI.Progression.TalentRow.19"), Loc.T("UI.Progression.TalentRow.20", (level - 1) / 2, (level - 1) / 25)),
            Talent.伐採 => (Loc.T("UI.Progression.TalentRow.21"), Loc.T("UI.Progression.TalentRow.22", (level - 1) / 15)),
            Talent.採掘 => (Loc.T("UI.Progression.TalentRow.23"), Loc.T("UI.Progression.TalentRow.24", (level - 1) / 20)),
            Talent.探知 => (Loc.T("UI.Progression.TalentRow.25"), Loc.T("UI.Progression.TalentRow.26", Stats.Value(P, Stat.器用))),
            Talent.料理 => (Loc.T("UI.Progression.TalentRow.27"), Loc.T("UI.Progression.TalentRow.28", level - 1, 100 + Cooking.Bonus(P, null))),
            Talent.武器鍛冶 or Talent.防具鍛冶 => (Loc.T("UI.Progression.TalentRow.31", (talent == Talent.武器鍛冶 ? Loc.T("UI.Progression.TalentRow.29") : Loc.T("UI.Progression.TalentRow.30"))), ForgeEffect(level)),
            Talent.製薬 => (Loc.T("UI.Progression.TalentRow.32"), Loc.T("UI.Progression.TalentRow.33", (level - 1) / 6)),
            Talent.道具製作 => (Loc.T("UI.Progression.TalentRow.34"), Loc.T("UI.Progression.TalentRow.35", (level - 1) / 10, 3 * (level - 1))),
            Talent.製本 => (Loc.T("UI.Progression.TalentRow.36"), Loc.T("UI.Progression.TalentRow.37", 1 + (level - 1) / 12)),
            Talent.読書 => (Loc.T("UI.Progression.TalentRow.38"), Loc.T("UI.Progression.TalentRow.39", Stats.Value(P, Stat.知力), Stats.Value(P, Stat.魔力))),
            Talent.窃盗 => (Loc.T("Theft.Help"), Loc.T("Theft.Limit", Inventory.Kg(Society.TheftLimit(P)))),
            _ => throw new ArgumentOutOfRangeException(nameof(talent))
        };
        return new($"{Column(Loc.Label(skill.Name), 12)}Lv {level,2}    {skill.Progress(P)}",
            Loc.T("UI.Progression.TalentRow.40", result, action, skill.Describe(P)), null, level > 1 ? Gold : Paper);
    }

    static string ForgeEffect(int level)
    {
        var (min, max) = Smithing.Range(level);
        return Loc.T("UI.Progression.ForgeEffect.01", min, max, (1 + 2 * (level - 1)) / 10m);
    }

    Row TechniqueRow(SkillDefinition skill)
    {
        int level = skill.Level(P);
        return new($"{Column(Loc.Label(skill.Name), 12)}Lv {level,2}    {skill.Progress(P)}",
            Loc.T("UI.Progression.TechniqueRow.01", skill.Source!.Name, skill.Attribute, skill.Reward) +
            Loc.T("UI.Progression.TechniqueRow.02", skill.Source.Name, skill.Describe(P)), null, level > 1 ? Gold : Paper);
    }

    Row AptitudeRow(SkillDefinition skill)
    {
        if (skill.Kind == SkillKind.Spell && SpellKnowledge.Unknown(P, skill.Id))
            return new(Loc.T("UI.Progression.AptitudeRow.01", SpellKnowledge.Label(P, skill.Id)), SpellSummary(skill.Id), null, Sky);
        var ability = skill.For(P);
        string kind = skill.Kind switch
        {
            SkillKind.Weapon => Loc.T("UI.Progression.AptitudeRow.02"),
            SkillKind.Spell => Loc.T("UI.Progression.AptitudeRow.03"),
            SkillKind.Action => Loc.T("UI.Progression.AptitudeRow.04"),
            _ => Loc.T("UI.Progression.AptitudeRow.05")
        };
        string note = skill.Kind == SkillKind.Spell && !P.Skills.Contains(skill.Id)
            ? Loc.T("UI.Progression.AptitudeRow.06") : "";
        if (P.Parents?.Blood is { Count: > 1 } blood)
            note += Loc.T("UI.Progression.AptitudeRow.07") + string.Join("\n", blood.Select(b =>
                Loc.T("UI.Progression.AptitudeRow.08", b.Key, b.Value, skill.For(b.Key).Start, skill.For(b.Key).Rate)));
        return new(Loc.T("UI.Progression.AptitudeRow.09", kind, Column(Loc.Label(skill.Name), 16), ability.Start, ability.Rate),
            Loc.T("UI.Progression.AptitudeRow.10", skill.Describe(P), skill.Level(P), skill.Progress(P)) +
            Loc.T("UI.Progression.AptitudeRow.11") + note,
            null, ability.Rate > 100 ? Moss : ability.Rate < 100 ? Coral : Paper);
    }

    string ScrollPreview(Item item) => item.Identified && item.Kind == Kind.Scroll && item.Effect != "白紙" &&
        item.WonderId.Length == 0 ? Loc.T("UI.Progression.ScrollPreview.01") + SpellSummary(item.Effect, item.Power) : "";

    decimal TameChance(Actor animal)
    {
        int need = Talents.TameThreshold(animal) - animal.Affinity - Talents.Taming(P);
        return Math.Clamp(31 - need, 0, 16) * 100m / 16;
    }

    bool KnowsSpell(string name) => P.Skills.Contains(name) && !SpellKnowledge.Unknown(P, name);

    string SpellSummary(string name, int? scroll = null)
    {
        if (scroll == null && SpellKnowledge.Unknown(P, name))
            return $"{SpellKnowledge.Label(P, name)}    Lv {Talents.SpellLevel(P, name)}\n" +
                Loc.T("UI.Progression.SpellSummary.01");
        int rank = scroll ?? P.SpellRanks.GetValueOrDefault(name, 1);
        int rate = scroll == null && name is not ("鑑定" or Recall.Spell) ? SpellAmplification.Rate(P) : 0;
        string amplification = rate == 0 ? "" : $"   {Loc.T("Gear.CastAmplification")} {Signed(rate)}%";
        if (Discipline.Spell(g, name) is { } spell)
        {
            var study = Arcana.Skill(spell);
            if (scroll == null) spell = spell with { Cost = Faiths.Cost(P, spell.Cost) };
            int modifier = Talents.SpellBonus(P, study);
            int strength = Math.Max(1, rank + modifier);
            if (rate != 0) spell = SpellAmplification.ForCast(P, spell, strength, null);
            string outcome = Arcana.Aimed(spell) ? Loc.T("UI.Progression.SpellSummary.02", Talents.SpellChance(P, study)) : "";
            string cost = scroll == null ? "" : Loc.T("UI.Progression.SpellSummary.03");
            return $"{name}  Lv {study.Level(P)}    {study.Progress(P)}\n{study.Describe(P)}\n" +
                Loc.T("UI.Progression.SpellSummary.04", rank, Signed(modifier), strength) +
                amplification + cost + outcome + Arcana.Summary(g, spell, strength);
        }
        int power = Talents.Power(P, name, rank);
        int amount = SpellAmplification.Strength(P, name, power, scroll != null);
        int level = Talents.SpellLevel(P, name);
        var skill = SkillDefinitions.Spell(name);
        string practice = $"{Loc.Label(skill.Name)}  Lv {level}    {skill.Progress(P)}\n{skill.Describe(P)}";
        string result = name switch
        {
            "鑑定" => scroll == null ? Loc.T("UI.Progression.SpellSummary.06", Talents.Cost(P, name)) : Loc.T("UI.Progression.SpellSummary.07"),
            "灯明" or "守護" => Loc.T("UI.Progression.SpellSummary.08", amount),
            Wands.ChargeSpell => Loc.T("UI.Progression.SpellSummary.09", amount),
            Recall.Spell => Loc.T("Recall.Description"),
            "治癒" => Loc.T("UI.Progression.SpellSummary.10", amount, amount * 2, amount * 3),
            _ => Loc.T("UI.Progression.SpellSummary.11", Talents.SpellChance(P, name), amount)
        };
        string formula = name is "鑑定" or Recall.Spell ? "" :
            Loc.T("UI.Progression.SpellSummary.12", rank, Signed(Talents.SpellBonus(P, name)), power);
        return $"{practice}{formula}{amplification}\n\n{result}";
    }

    void Abilities(int tab = 0, Action? cancel = null)
    {
        string[] pages = [Loc.T("UI.Progression.Abilities.01"), Loc.T("UI.Progression.Abilities.02"), Loc.T("UI.Progression.Abilities.03"), Loc.T("UI.Progression.Abilities.04")];
        var studies = Discipline.Spells(g).Select(Arcana.Skill);
        var allSkills = SkillDefinitions.All.Concat(studies);
        var spells = allSkills.Where(s => s.Kind == SkillKind.Spell);
        var entries = tab switch
        {
            0 => Stats.All.Select(AttributeRow).Concat(FaithInfo()),
            1 => Enum.GetValues<Talent>().Select(TalentRow)
                .Concat(SkillDefinitions.AdditionalActions.Select(s =>
                    new Row($"{Column(Loc.Label(s.Name), 12)}Lv {s.Level(P),2}    {s.Progress(P)}",
                        s.Describe(P), null, Gold)))
                .Concat(SkillDefinitions.All
                .Where(s => s.Kind == SkillKind.Technique).Select(TechniqueRow)),
            2 => P.Skills.Concat(spells.Where(s => s.Practiced(P)).Select(s => s.Id)).Distinct().Select(name =>
                new Row($"{(SpellKnowledge.Unknown(P, name) ? SpellKnowledge.Label(P, name) : SkillDefinitions.Spell(P, name).Name)}    Lv {Talents.SpellLevel(P, name)}" +
                    (P.Skills.Contains(name) ? "    " + StockLabel(name) : Loc.T("UI.Progression.Abilities.05")),
                    (P.Skills.Contains(name) ? StockNotes(name) : "") + SpellSummary(name), null,
                    SpellStock.Remaining(P, name) == 0 ? Dim : Sky)),
            _ => allSkills.Where(s => s.Kind != SkillKind.Spell || Guilds.Spells.Contains(s.Id) ||
                    P.Skills.Contains(s.Id) || s.Practiced(P) || s.For(P) != new Aptitude(1, 100))
                .OrderBy(s => s.For(P).Rate switch { > 100 => 0, < 100 => 1, _ => 2 })
                .ThenByDescending(s => Math.Abs(s.For(P).Rate - 100)).ThenByDescending(s => s.For(P).Start).Select(AptitudeRow)
        };
        int next = (tab + 1) % pages.Length;
        Open(Loc.T("UI.Progression.Abilities.06", pages[tab], P.Name), entries, cancel, 0,
            Loc.T("UI.Progression.Abilities.07", pages[next]), () => Abilities(Cycle(tab + TabStep, pages.Length), cancel));
    }
}
