namespace Resanagia;

internal static class ProgressionChecks
{
    static void Require(bool success, string message)
    {
        if (!success) throw new InvalidOperationException("成長 / " + message);
    }

    static void Resources()
    {
        var g = new Game();
        var p = g.Player;
        p.Hp[1] -= 8;
        p.Wounds.Add(new Wound { Slot = 1, Loss = 8, Name = "凍傷" });
        Stats.Gain(g, p, Stat.耐久, 99);
        Require(p.MaxHp[1] == 40 && Stats.Base(p, Stat.耐久) == 10, "閾値直前");
        Stats.Gain(g, p, Stat.耐久, 102);
        Require(Stats.Xp(p, Stat.耐久) == 1 && p.MaxHp[1] == 44 && p.Hp[1] == 36 && p.MaxHp[0] == 27,
            "複数段階の成長と傷の保持");
        p.Mp = 4;
        Stats.Gain(g, p, Stat.魔力, 100);
        Stats.Gain(g, p, Stat.知力, 100);
        Require(p.MaxMp == 23 && p.Mp == 4, "最大 MP の増加と現在値");
        var armor = new Item
        {
            Id = g.Id(),
            Kind = Kind.Armor,
            Identified = true,
            BaseId = "helmet",
            Affixes = [new(AffixKind.Stat, "耐久", 5), new(AffixKind.Stat, "魔力", 6)]
        };
        p.Bag.Add(armor);
        Require(Society.Equip(g, armor) && p.Hp[1] == 46 && p.MaxMp == 35 && p.Mp == 4, "装備時の補正");
        p.Wounds[0].Loss = 52;
        p.Hp[1] = 2;
        Require(Society.Unequip(g, armor) && p.Hp[1] == 1 && p.Alive && Society.Equip(g, armor) &&
            p.Hp[1] == 2 && p.Wounds[0].Loss == 52 && p.Mp == 4, "着脱で致死、回復、傷の消失が起きない");
        Stats.Refresh(p);
        Require(p.MaxMp == 35 && p.MaxHp[1] == 54 && p.Hp[1] == 2, "再計算で補正が重複しない");
    }

    static void Spells()
    {
        var g = new Game { State = 10 };
        var p = g.Player;
        p.X = p.Y = 32; p.Id = g.Id();
        for (int x = 32; x <= 36; x++) g.Surface[Game.Index(x, 32, 0)] = new Tile { Terrain = Terrain.Floor };
        var t = new Actor { Id = g.Id(), Role = Role.Monster, X = 34, Y = 32, Z = -1 };
        g.Actors.Add(t);
        p.SpellRanks["火矢"] = 2;
        p.Skills.Add("火矢");
        Require(!Sim.Cast(g, t) && p.Mp == 20 && p.SpellUses.Count == 0, "標的が範囲外");
        t.Z = 0;
        // The next accuracy roll is 90 (0-based), above the beginner's 88% threshold.
        Require(Sim.Cast(g, t) && p.Mp == 16 && p.SpellUses["火矢"] == 1 && t.Hp.SequenceEqual(t.MaxHp) &&
            Stats.Xp(p, Stat.魔力) == 5 && Stats.Xp(p, Stat.知力) == 3, "外れた術も経験と消費は一度");
        for (int i = 1; i < 18; i++) Talents.TrainSpell(g, p, "火矢");
        g.State = 10;
        Require(Sim.Cast(g, t) && t.MaxHp.Sum() - t.Hp.Sum() == 12 &&
            Talents.SpellLevel(p, "火矢") == 4 && Talents.SpellLevel(p, "治癒") == 1, "同じ出目で上達した術だけ命中・威力が上がる");
        var book = Spellcraft.Make(g, "火矢", Kind.Book, 5);
        p.Bag.Add(book);
        Require(Society.Use(g, book) && Society.SpellPower(p) == 6 && p.SpellUses["火矢"] == 19 &&
            !p.SpellStocks.ContainsKey("火矢") && book.ReadCount == 1, "上位の魔法書でも固有術の無制限と熟練度を維持");
        var scroll = Spellcraft.Make(g, "灯明", Kind.Scroll, 1);
        p.Bag.Add(scroll);
        int mp = p.Mp;
        Require(Society.Use(g, scroll) && !p.Bag.Contains(scroll) && p.Mp == mp &&
            p.SpellUses["灯明"] == 1 && !p.Skills.Contains("灯明") && p.Torch == 135, "巻物と習得の区別");
        p.Skills.Add("治癒");
        p.Hp[1] = 5;
        p.SpellUses["治癒"] = 12;
        Require(Society.Cast(g, "治癒") && p.Hp[1] == 17 && p.SpellUses["治癒"] == 13, "回復量と技能の成長");
        p.Mp = 0;
        p.HasVitality = false;
        Require(!Society.Cast(g, "治癒") && p.SpellUses["治癒"] == 13 && p.Hp[1] == 17, "支払えない詠唱で経験は入らない");
        p.HasVitality = true;
        Require(Society.Cast(g, "治癒") && p.SpellUses["治癒"] == 14 && p.Hp[1] > 17 && p.Mp == 0 && p.VitalLoss == 20,
            "全体HPで不足分を補った治癒でも経験は一度");
    }

    static void Actions()
    {
        var g = new Game();
        var p = g.Player;
        var npc = new Actor { Role = Role.Resident };
        int chance = Detention.SubdueChance(g, npc);
        for (int j = 0; j < 12; j++) Require(Society.Talk(g, npc), "会話で練習");
        Require(Talents.Level(p, Talent.交渉) == 3 && Stats.Xp(p, Stat.魅力) == 48 && Talents.Discount(p) == 2,
            "交渉による値引き");
        foreach (var skill in Enum.GetValues<Talent>())
            for (int j = 0; j < 620; j++) Talents.Train(g, p, skill);
        Require(Enum.GetValues<Talent>().All(s => Talents.Level(p, s) == 99) && Talents.Breath(p) > Sim.MaxAir &&
            Talents.Harvest(p) > 0 && Talents.Cushion(p) == 70 && Talents.Taming(p) > 0 &&
            Detention.SubdueChance(g, npc) > chance, "行動技能の効果と上限");
        var oil = ItemDefinitions.Supply(g, "stormOil");
        var bundle = Arrows.Make(g, 0);
        p.Bag.AddRange([oil, bundle]);
        Require(Arrows.Coat(g, bundle, oil) && bundle.CoatPower == oil.Power + 49 &&
            Stats.Xp(p, Stat.器用) == 6, "調合の技能と経験");
    }

    public static void Run()
    {
        Resources();
        Spells();
        Actions();
    }
}
