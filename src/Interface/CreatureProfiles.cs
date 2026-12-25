namespace Resanagia;

internal sealed partial class Adventure
{
    static string CombatStats(Actor a) =>
        Loc.T("UI.CreatureProfiles.CombatStats.01", a.Attack + Society.Attack(a), a.Defense + Society.Defense(a), Sim.Speed(a)) +
        AttributesOf(s => Stats.Value(a, s)) +
        Loc.T("UI.CreatureProfiles.CombatStats.02", Sim.Accuracy(a), Sim.Evasion(a));

    static string Impression(Actor a)
    {
        string strength = (a.Attack + Society.Attack(a)) switch { < 7 => Loc.T("UI.CreatureProfiles.Impression.01"), < 14 => Loc.T("UI.CreatureProfiles.Impression.02"), _ => Loc.T("UI.CreatureProfiles.Impression.03") };
        string speed = Sim.Speed(a) switch { < 90 => Loc.T("UI.CreatureProfiles.Impression.04"), <= 110 => Loc.T("UI.CreatureProfiles.Impression.05"), _ => Loc.T("UI.CreatureProfiles.Impression.06") };
        return Loc.T("UI.CreatureProfiles.Impression.07", strength, speed);
    }

    static string CreatureTraits(Actor a)
    {
        string diet = a.Diet switch
        {
            Diet.Herbivore => Loc.T("UI.CreatureProfiles.CreatureTraits.01"),
            Diet.Carnivore => Loc.T("UI.CreatureProfiles.CreatureTraits.02"),
            Diet.Omnivore => Loc.T("UI.CreatureProfiles.CreatureTraits.03"),
            _ => Loc.T("UI.CreatureProfiles.CreatureTraits.04")
        };
        List<string> traits = [Loc.T("Rest." + a.Cycle), diet];
        if (a.Marine) traits.Add(Loc.T("UI.CreatureProfiles.CreatureTraits.05"));
        if (a.Territorial) traits.Add(Loc.T("UI.CreatureProfiles.CreatureTraits.06"));
        if (a.Flies || a.WingFlight) traits.Add(!Sim.CanFly(a) ? Loc.T("UI.CreatureProfiles.CreatureTraits.08") : a.WingFlight ? Loc.T("UI.CreatureProfiles.CreatureTraits.09") : Loc.T("UI.CreatureProfiles.CreatureTraits.10"));
        if (!a.HasVitality) traits.Add(Loc.T("UI.CreatureProfiles.CreatureTraits.11"));
        if (a.HeadOnly) traits.Add(Loc.T("UI.CreatureProfiles.CreatureTraits.12"));
        string moves = a.Skills.Count == 0 ? Loc.T("UI.CreatureProfiles.CreatureTraits.13") : string.Join(Loc.T("UI.CreatureProfiles.CreatureTraits.14"), a.Skills.Select(SharedEffects.SkillName));
        string text = Loc.T("UI.CreatureProfiles.CreatureTraits.15", string.Join(Loc.T("UI.CreatureProfiles.CreatureTraits.14"), traits), a.Wits, a.MinTemp, a.MaxTemp) +
            Loc.T("UI.CreatureProfiles.CreatureTraits.16", moves) +
            Loc.T("UI.CreatureProfiles.CreatureTraits.17", Talents.Level(a, Talent.格闘), Talents.Level(a, Talent.回避));
        foreach (var w in Society.Equipped(a).Where(i => i.Kind == Kind.Weapon).DistinctBy(i => i.BaseId))
            if (SkillDefinitions.Weapon(w.BaseId) is { } skill) text += $"   {Loc.Label(skill.Name)} Lv {skill.Level(a)}";
        return text;
    }

    static string CreatureWards(Actor a)
    {
        static string Summary(Func<string, int> ward) => string.Join("  ", ElementData.Names
            .Select(name => (name, rank: ward(name))).Where(e => e.rank != 0)
            .Select(e => Loc.Label(e.name) + Signed(e.rank)).DefaultIfEmpty(Loc.T("UI.CreatureProfiles.Summary.01")));
        string text = Loc.T("UI.CreatureProfiles.CreatureWards.01") +
            Loc.T("UI.CreatureProfiles.CreatureWards.02") + Summary(e => a.Innate.GetValueOrDefault(e)) +
            Loc.T("UI.CreatureProfiles.CreatureWards.03") + Summary(e => Sim.Resistance(a, -1, e));
        for (int i = 0; i < a.Hp.Length; i++)
        {
            if (AnatomyRules.Missing(a, i)) continue;
            var local = ElementData.Names.Where(e => Sim.Resistance(a, i, e) != Sim.Resistance(a, -1, e))
                .Select(e => Loc.Label(e) + Signed(Sim.Resistance(a, i, e))).ToArray();
            if (local.Length != 0) text += Loc.T("UI.CreatureProfiles.CreatureWards.04", Loc.Label(Sim.BodyPart(a, i)), string.Join("  ", local));
        }
        return text;
    }

    static string FullCreatureStats(Actor a)
    {
        var bare = a.WithoutEquipment();
        var equipment = Society.Equipped(a).Select(i => $"{Gear.SlotLabel(a, i)}    {i.Label}").DefaultIfEmpty(Loc.T("UI.CreatureProfiles.FullCreatureStats.01"));
        string text = $"{Sim.VitalStatus(a)}   MP {a.Mp}/{a.MaxMp}\n{FailureWarning(a)}{PartVitals(a)}\n" +
            (a.Tireless ? "" : Loc.T("Rest.Gauge", a.RestPercent) + "   ") +
            Loc.T("UI.CreatureProfiles.FullCreatureStats.02", a.Hunger, a.Poison, Sim.Statuses(a, false)) +
            Loc.T("UI.CreatureProfiles.FullCreatureStats.03", a.Level, CombatStats(a), CombatStats(bare)) +
            (bare.HasVitality ? Loc.T("UI.CreatureProfiles.FullCreatureStats.04", bare.MaxVitalHp) : "") + Loc.T("UI.CreatureProfiles.FullCreatureStats.05", bare.MaxMp) +
            Loc.T("UI.CreatureProfiles.FullCreatureStats.06", string.Join("\n", equipment));
        foreach (var w in a.Wounds) text += $"\n{Loc.Label(Sim.BodyPart(a, w.Slot))}    {w.Name}  −{w.Loss} HP";
        if (a.Mutations.Count > 0) text += Loc.T("UI.CreatureProfiles.FullCreatureStats.07") + string.Join(Loc.T("UI.CreatureProfiles.FullCreatureStats.08"), a.Mutations);
        return text;
    }

    string InteractionName(Actor a, string separator)
    {
        string name = a.DisplayName(g), role = JobName(a);
        return name == role || a.Role == Role.Beast && a.Name == a.Species ? name : name + separator + role;
    }

    string CreatureProfile(Actor a)
    {
        if (Perception.Hidden(g, a)) return Loc.T("UI.CreatureProfiles.CreatureProfile.01");
        int stage = CreatureLore.Stage(g, a);
        string species = a.SpeciesLabel;
        string faction = !a.Alive ? Loc.T("UI.CreatureProfiles.CreatureProfile.02") :
            a.Companion ? Loc.T("UI.CreatureProfiles.CreatureProfile.03") :
            a.Hostile ? Loc.T("UI.CreatureProfiles.CreatureProfile.04") :
            a.Role == Role.Beast ? "" : JobName(a);
        string text = $"{a.Glyph}   {species}";
        if (faction != "" && faction != species) text += "   " + faction;
        if (a.Age != "") text += Loc.T("UI.CreatureProfiles.CreatureProfile.05", a.Age);
        if (a.IsBoss) text += "\n" + Loc.T("Creature.BossRecord", a.DisplayName(g), Society.HistoryDate(a.BossYear));
        text += Loc.T("UI.CreatureProfiles.CreatureProfile.06", CreatureLore.Label(g, a));
        if (!g.AwaitingHeir && a.Alive && (a.Companion || Sim.CanSee(g, a)))
        {
            text += Loc.T("UI.CreatureProfiles.CreatureProfile.07", a.Affinity, (P.Z == a.Z ? Bearing(a.X, a.Y) : Game.LevelName(a.Z)));
            text += (a.Unconscious ? Loc.T("UI.CreatureProfiles.CreatureProfile.08") : a.Sleep > 0 ? Loc.T("UI.CreatureProfiles.CreatureProfile.09") : "") + "\n";
        }
        text += Personality.Summary(a);
        foreach (var line in DisplayRules.Lines(g, a)) text += "\n" + Grid.Cut(line.Text, 52);
        if (stage >= 3) text += "\n" + FullCreatureStats(a) + "\n";
        else
        {
            if (stage > 0) text += "\n" + Impression(a) + "\n";
            if (a.Alive)
                text += stage switch
                {
                    0 => Loc.T("UI.CreatureProfiles.CreatureProfile.10"),
                    1 => Loc.T("UI.CreatureProfiles.CreatureProfile.11"),
                    _ => Loc.T("UI.CreatureProfiles.CreatureProfile.12")
                };
            text += Loc.T("UI.CreatureProfiles.CreatureProfile.13");
        }
        if (stage >= 2)
        {
            text += $"\n{CreatureTraits(a)}\n";
            if (Faiths.Of(a) is { } god) text += Loc.T("Faith.Lives", Faiths.Name(g, god)) + "\n";
            if (a.Passives.Count > 0)
                text += Loc.T("UI.CreatureProfiles.CreatureProfile.14", Passives.Describe(a)) + string.Join("\n", Passives.Details(a)) + "\n";
            text += $"\n{CreatureWards(a)}\n";
        }
        if (stage == 3)
        {
            var practice = SkillDefinitions.All.Where(s => s.Kind != SkillKind.Spell)
                .Select(s => $"{s.Name} {s.Level(a)}");
            text += Loc.T("UI.CreatureProfiles.CreatureProfile.15") + string.Join("   ", practice);
            foreach (string name in a.Skills)
            {
                var school = a.Schools?.GetValueOrDefault(name)?.Basis ?? name;
                if (SkillDefinitions.All.Any(s => s.Kind == SkillKind.Spell && s.Id == school))
                    text += $"\n{name}  Lv {Talents.SpellLevel(a, name)}";
            }
            text += "\n";
        }
        if (a.Description != "" && (stage >= 2 || a.Role is Role.Resident or Role.Merchant or Role.Guard or Role.Recruit or Role.Captive))
            text += "\n" + a.Description;
        if (a.Background != "") text += "\n" + a.Background;
        text += Family.Profile(a, g) + Detention.Profile(a);
        if (a.Flight is { } flight) text += Loc.T("UI.CreatureProfiles.CreatureProfile.16", g.Site(flight.Destination)?.Name);
        return text;
    }
}
