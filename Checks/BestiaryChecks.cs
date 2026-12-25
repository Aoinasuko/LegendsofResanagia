namespace Resanagia;

internal static class BestiaryChecks
{
    static void Check(bool value, string detail)
    {
        if (!value) throw new InvalidOperationException("固定生物 / " + detail);
    }

    public static void Run()
    {
        var monsters = CreatureDefinitions.Monsters;
        var wildlife = CreatureDefinitions.Wildlife.SelectMany(b => b).DistinctBy(t => t.Name).ToArray();
        Check(monsters.Length >= 250 && wildlife.Length >= 120, "種数");
        Check(monsters.Select(t => t.Name).Distinct().Count() == monsters.Length, "種名の重複");
        Check(monsters.All(t => t.Passives.Length > 0), "各種の生得能力");
        Check(monsters.SelectMany(t => t.Passives).Distinct().Count() >= 200, "生得能力の割り当て");
        Check(monsters.Select(t => string.Join(" ", t.InitialStats)).Distinct().Count() == monsters.Length, "各種の六大能力の組み合わせ");
        Check(CreatureDefinitions.Tiers.Length == 5 && CreatureDefinitions.Tiers.All(t => t.Length >= 20) &&
            CreatureDefinitions.Tiers.SelectMany(t => t).ToHashSet().SetEquals(monsters), "すべての通常敵が抽選対象");
        foreach (var (name, glyph) in new (string, char)[] { ("人間の狩人", '@'), ("妖精の戦士", 'F'),
            ("エルフの魔法使い", '@'), ("火のスピリット", 'l'), ("ゴブリンの魔術師", 'g'),
            ("オークの狂戦士", 'o'), ("グリーンマンティス", 'a'), ("胞子茸", 'P'), ("キリン", 'Q') })
            Check(monsters.Any(c => c.Name == name && c.Glyph == glyph), name + " の記号");
        var g = new Game { Seed = 212, State = 123 };
        var speeds = XmlData.Root("Speeds.xml", "Speeds").Elements("Species")
            .ToDictionary(s => s.Required("name"), s => (Min: s.Number("min", 1, 300), Max: s.Number("max", 1, 300)));
        foreach (var s in monsters.Concat(wildlife))
        {
            var a = Sim.Create(g, s, 5, 5);
            Check(a.Passives.SetEquals(s.Passives) && a.ColdBlooded == s.ColdBlooded && a.Attributes.SequenceEqual(s.InitialStats),
                s.Name + " の生得能力、体温と六大能力");
            Check(a.Hp.All(h => h > 0) && a.Hp.SequenceEqual(a.MaxHp) && a.Mp == a.MaxMp, s.Name + " の初期状態");
            Check(speeds.TryGetValue(s.Name, out var span) && a.Speed >= span.Min && a.Speed <= span.Max, s.Name + " の速度");
            Check(s.FixedSex is { } sex ? a.Sex == sex : a.Sex is Sex.Female or Sex.Male, s.Name + " の性別");
        }
        Check(g.Actors.Min(a => a.Speed) < 40 && g.Actors.Max(a => a.Speed) > 180, "速度の幅");
        Check(g.Actors.Single(a => a.Species == "雌鶏").Sex == Sex.Female &&
            g.Actors.Single(a => a.Species == "雄鶏").Sex == Sex.Male &&
            g.Actors.Single(a => a.Species == "スライム").Sex == Sex.Unknown, "固定の性別");
        var hunter = monsters.Single(m => m.Name == "人間の狩人");
        var sexes = Enumerable.Range(0, 48).Select(i => Sim.Create(g, hunter, 7, 8).Sex).ToHashSet();
        Check(sexes.SetEquals([Sex.Female, Sex.Male]), "種族内で性別を抽選");
        Check(!Cooking.HasFlesh(g.Actors.Single(a => a.Species == "火のスピリット")) &&
            Cooking.HasFlesh(g.Actors.First(a => a.Species == hunter.Name)), "肉の有無");
        Check(CreatureDefinitions.RaceOf("エルフの魔法使い") == "エルフ" &&
            CreatureDefinitions.RaceOf("妖精の戦士") == "フェアリー", "職業ごとの基本種族");
    }
}
