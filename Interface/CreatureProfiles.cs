namespace Resanagia;

internal sealed partial class Adventure
{
    static string CombatStats(Actor a) =>
        $"攻撃 {a.Attack + Society.Attack(a)}   防御 {a.Defense + Society.Defense(a)}   速度 {Sim.Speed(a)}\n" +
        AttributesOf(s => Stats.Value(a, s)) +
        $"\n基礎命中 {Sim.Accuracy(a)}   回避 {Sim.Evasion(a)}";

    static string Impression(Actor a)
    {
        string strength = (a.Attack + Society.Attack(a)) switch { < 7 => "非力", < 14 => "標準的", _ => "強力" };
        string speed = Sim.Speed(a) switch { < 90 => "遅め", <= 110 => "並み", _ => "素早い" };
        return $"打撃は{strength}。動きは{speed}。";
    }

    static string CreatureTraits(Actor a)
    {
        string diet = a.Diet switch
        {
            Diet.Herbivore => "草食",
            Diet.Carnivore => "肉食",
            Diet.Omnivore => "雑食",
            _ => "食事不要"
        };
        List<string> traits = [diet];
        if (a.Marine) traits.Add("水棲");
        if (a.Territorial) traits.Add("縄張りを守る");
        if (a.Nocturnal) traits.Add("夜行性");
        if (a.Flies || a.WingFlight) traits.Add(!Sim.CanFly(a) ? "飛行不能" : a.WingFlight ? "翼で飛ぶ" : "飛行");
        if (!a.HasVitality) traits.Add("気絶しない");
        if (a.HeadOnly) traits.Add("頭の破壊でのみ死亡");
        string moves = a.Skills.Count == 0 ? "なし" : string.Join("・", a.Skills.Select(SharedEffects.SkillName));
        string text = $"性質    {string.Join("・", traits)}\n賢さ    {a.Wits}    適温 {a.MinTemp}～{a.MaxTemp}℃\n" +
            $"技・呪文    {moves}\n" +
            $"技能    格闘 Lv {Talents.Level(a, Talent.格闘)}   回避 Lv {Talents.Level(a, Talent.回避)}";
        foreach (var w in Society.Equipped(a).Where(i => i.Kind == Kind.Weapon).DistinctBy(i => i.BaseId))
            if (SkillDefinitions.Weapon(w.BaseId) is { } skill) text += $"   {skill.Name} Lv {skill.Level(a)}";
        return text;
    }

    static string CreatureWards(Actor a)
    {
        static string Summary(Func<string, int> ward) => string.Join("  ", ElementData.Names
            .Select(name => (name, rank: ward(name))).Where(e => e.rank != 0)
            .Select(e => e.name + Signed(e.rank)).DefaultIfEmpty("なし"));
        string text = "耐性と弱点  （1段階で5％）\n" +
            "体質    " + Summary(e => a.Innate.GetValueOrDefault(e)) +
            "\n全身    " + Summary(e => Sim.Resistance(a, -1, e));
        for (int i = 0; i < a.Hp.Length; i++)
        {
            if (AnatomyRules.Missing(a, i)) continue;
            var local = ElementData.Names.Where(e => Sim.Resistance(a, i, e) != Sim.Resistance(a, -1, e))
                .Select(e => e + Signed(Sim.Resistance(a, i, e))).ToArray();
            if (local.Length != 0) text += $"\n{Sim.BodyPart(a, i)}の合計    {string.Join("  ", local)}";
        }
        return text;
    }

    static string FullCreatureStats(Actor a)
    {
        var bare = a.WithoutEquipment();
        var equipment = Society.Equipped(a).Select(i => $"{Gear.SlotLabel(a, i)}    {i.Label}").DefaultIfEmpty("なし");
        string text = $"{Sim.VitalStatus(a)}   MP {a.Mp}/{a.MaxMp}\n{FailureWarning(a)}{PartVitals(a)}\n" +
            $"満腹 {a.Hunger}%   毒 {a.Poison}   {Sim.Statuses(a, false)}\n\n" +
            $"現在の能力    Lv {a.Level}\n{CombatStats(a)}\n\n未装備時の能力\n{CombatStats(bare)}\n" +
            (bare.HasVitality ? $"全体HP上限 {bare.MaxVitalHp}   " : "") + $"最大MP {bare.MaxMp}\n" +
            $"\n装備\n{string.Join("\n", equipment)}";
        foreach (var w in a.Wounds) text += $"\n{Sim.BodyPart(a, w.Slot)}    {w.Name}  −{w.Loss} HP";
        if (a.Mutations.Count > 0) text += "\n変異    " + string.Join("・", a.Mutations);
        return text;
    }

    string CreatureProfile(Actor a)
    {
        if (Perception.Hidden(g, a)) return "何か\n透明な相手の正体は分からない。";
        int stage = CreatureLore.Stage(g, a);
        string faction = !a.Alive ? "死亡" : a.Companion ? "同行中" : a.Hostile ? "敵対" : JobName(a);
        string text = $"{a.Glyph}   {a.Species}   {faction}" + (a.Age == "" ? "" : $"   {a.Age}歳") +
            $"\n生物の知識    {CreatureLore.Label(g, a)}\n";
        if (!g.AwaitingHeir && a.Alive && (a.Companion || Sim.CanSee(g, a)))
        {
            text += $"友好 {a.Affinity}   {(P.Z == a.Z ? Bearing(a.X, a.Y) : Game.LevelName(a.Z))}";
            text += (a.Unconscious ? "   意識不明" : a.Sleep > 0 ? "   睡眠中" : "") + "\n";
        }
        text += Personality.Summary(a);
        if (stage >= 3) text += "\n" + FullCreatureStats(a) + "\n";
        else
        {
            if (stage > 0) text += "\n" + Impression(a) + "\n";
            if (a.Alive)
                text += stage switch
                {
                    0 => "交戦すると相手の強さが見えてくる。\n",
                    1 => "次の交戦で耐性や技が分かる。\n",
                    _ => "次の交戦で残りHPや能力値が分かる。\n"
                };
            text += "酒場の情報屋に調査を頼める。\n";
        }
        if (stage >= 2)
        {
            text += $"\n{CreatureTraits(a)}\n";
            if (a.Passives.Count > 0)
                text += $"先天能力    {Passives.Describe(a)}\n" + string.Join("\n", Passives.Details(a)) + "\n";
            text += $"\n{CreatureWards(a)}\n";
        }
        if (stage == 3)
        {
            var practice = SkillDefinitions.All.Where(s => s.Kind != SkillKind.Spell)
                .Select(s => $"{s.Name} {s.Level(a)}");
            text += "\n技能レベル\n" + string.Join("   ", practice);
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
        if (a.Flight is { } flight) text += $"\n【避難中】{g.Site(flight.Destination)?.Name}へ向かっている。";
        return text;
    }
}
