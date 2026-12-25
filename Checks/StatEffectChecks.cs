namespace Resanagia;

internal static class StatEffectChecks
{
    static void Check(bool ok, string reason)
    {
        if (!ok) throw new InvalidOperationException("六能力と特殊効果 / " + reason);
    }

    static void Mutations()
    {
        foreach (var stat in Enum.GetValues<Stat>())
        {
            var choices = ElementData.Mutations.Values.Where(m => m.Kind == Change.Ability && m.Target == stat).ToArray();
            Check(choices.Any(m => m.Amount > 0) && choices.Any(m => m.Amount < 0), $"{stat} の正負の変異");
            foreach (var mutation in choices)
            {
                var g = new Game();
                var p = g.Player;
                // Leave only this mutation eligible to exercise the normal potion path.
                p.Mutations.AddRange(ElementData.Mutations.Keys.Where(name => name != mutation.Name));
                int initial = Stats.Value(p, stat), natural = Stats.Base(p, stat);
                int torso = p.MaxHp[1], mp = p.MaxMp;
                Sim.Drink(g, new Item { Effect = "変異" });
                Check(Stats.Value(p, stat) == initial + mutation.Amount && Stats.Base(p, stat) == natural &&
                    Stats.Xp(p, stat) == 0, $"{stat} の変異補正と成長の分離");
                int manaPerPoint = stat switch { Stat.魔力 => 2, Stat.知力 => 1, _ => 0 };
                Check(p.MaxMp == mp + manaPerPoint * mutation.Amount &&
                    p.MaxHp[1] == torso + (stat == Stat.耐久 ? mutation.Amount * 2 : 0), $"{stat} の最大 HP・MP");
                Check(p.Mutations.Last() == mutation.Name && mutation.Effect(p).StartsWith(stat.ToString()) &&
                    g.Messages.Any(line => line.Contains(mutation.Effect(p))), $"{stat} の変異表示");
                Sim.Mutate(g, p);
                Check(Stats.Value(p, stat) == initial + mutation.Amount, $"{stat} の二重変異");
            }
        }
    }

    public static void Run()
    {
        Mutations();
        var g = new Game();
        var p = g.Player;
        var initial = Enum.GetValues<Stat>().ToDictionary(stat => stat, stat => Stats.Value(p, stat));
        int torso = p.MaxHp[1], mp = p.MaxMp;
        var def = ItemDefinitions.All["helmet"];
        var helm = def.Create(g, def.Materials.First());
        p.Bag.Add(helm);
        helm.Affixes = [
            new(AffixKind.Stat, "筋力", -1), new(AffixKind.Stat, "耐久", 2),
            new(AffixKind.Stat, "器用", 1), new(AffixKind.Stat, "知力", -2),
            new(AffixKind.Stat, "魔力", 1), new(AffixKind.Stat, "魔力", 4, true),
            new(AffixKind.Stat, "魅力", 2), new(AffixKind.Bonus, "魔力", -2)
        ];
        string detail = Gear.Details(helm);
        Check(detail.Contains("★魔力+5") && detail.Contains("術威力-2") && detail.Contains("筋力-1"),
            "能力補正の合算と術威力の別表示");
        Check(Society.Equip(g, helm) && Society.Bonus(p, "魔力") == -2, "装備と術威力");
        Check(p.MaxHp[1] == torso + 4 && p.MaxMp == mp + 8, "装備の耐久・知力・魔力による上限");
        foreach (var (stat, start) in initial)
        {
            int expected = helm.Affixes.Where(e => e.Kind == AffixKind.Stat && e.Target == stat.ToString()).Sum(e => e.Value);
            Check(Stats.Value(p, stat) == start + expected && Stats.Base(p, stat) == start, $"{stat} の装備補正");
        }
        Check(Society.Unequip(g, helm) && initial.All(pair => Stats.Value(p, pair.Key) == pair.Value) &&
            p.MaxHp[1] == torso && p.MaxMp == mp, "装備解除後の能力値と上限");
    }
}
