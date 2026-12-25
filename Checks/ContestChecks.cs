namespace Resanagia;

internal static class ContestChecks
{
    static void Check(bool ok, string reason)
    {
        if (!ok) throw new InvalidOperationException("物理の対抗判定 / " + reason);
    }

    static Item Weapon(Game g, string id)
    {
        var def = ItemDefinitions.All[id];
        return def.Create(g, def.Materials[0]);
    }

    static (Game Game, Actor Player, Actor Target) Arena()
    {
        Game g = new();
        var p = g.Player;
        p.Id = g.Id(); p.X = p.Y = 32;
        var t = new Actor
        {
            Id = g.Id(),
            X = 33,
            Y = 32,
            Role = Role.Monster,
            Name = "ゴーレム",
            Hp = [500, 500, 500, 500, 500, 500],
            MaxHp = [500, 500, 500, 500, 500, 500]
        };
        g.Actors.Add(t);
        for (int x = 32; x <= 35; x++)
            g.Surface[Game.Index(x, 32, 0)] = new Tile { Terrain = Terrain.Floor };
        return (g, p, t);
    }

    static void Ratings()
    {
        var (g, p, t) = Arena();
        var sword = Weapon(g, "sword");
        var bow = Weapon(g, "bow");
        var ordinary = Sim.PhysicalContest(p, t, null);
        Check(ordinary is { Aim: 95, Dodge: 20, Chance: 75 } && ordinary.Hits(75) && !ordinary.Hits(76), "基準値と同点");
        Stats.Initialize(p, [14, 11, 13, 17, 9, 10]);
        Stats.Initialize(t, [10, 15, 12, 10, 10, 10]);
        Check(Sim.PhysicalContest(p, t, sword) is { Aim: 105, Dodge: 29, Chance: 76 } &&
            Sim.PhysicalContest(p, t, bow).Chance == 79 && Sim.PhysicalContest(t, p, null).Chance == 72,
            "近接の筋力・射撃の知力・双方の器用・守りの耐久");
        p.WeaponUses["sword"] = Society.UsesPerLevel;
        Check(Sim.PhysicalContest(p, t, sword, true).Chance == 67, "二刀目と武器の熟練");
        t.Sleep = 1;
        var maximum = Sim.PhysicalContest(p, t, bow);
        Check(maximum is { Chance: 100, Dodge: 0 }, "睡眠中の回避");
        t.Sleep = 0;
        p.Precision = -200;
        var minimum = Sim.PhysicalContest(p, t, bow);
        Check(minimum.Chance == 1 && g.State == 1, "下限と予測中の乱数保持");
        foreach (var c in new[] { minimum, ordinary, maximum })
            Check(Enumerable.Range(1, 100).Count(c.Hits) == c.Chance, "表示確率と判定の一致");
    }

    static void Practice()
    {
        var (g, p, t) = Arena();
        Stats.Gain(g, p, Stat.筋力, 99);
        Check(Sim.Attack(g, t) && Stats.Base(p, Stat.筋力) == 11 && Stats.Xp(p, Stat.筋力) == 2 &&
            Stats.Xp(p, Stat.器用) == 2 && Stats.Xp(t, Stat.耐久) == 4 &&
            Talents.Points(p, Talent.格闘) == 1 && Talents.Points(t, Talent.回避) == 1, "格闘の命中と能力成長");
        int first = t.Wounds.Single().Loss;
        for (int i = 1; i < 6; i++) Talents.Train(g, p, Talent.格闘);
        for (int i = 1; i < 18; i++) Talents.Train(g, t, Talent.回避);
        Check(Sim.AimScore(p, null) == 97 && Sim.Evasion(t) == 21, "成長後の格闘命中と回避");
        g.State = 1;
        Check(Sim.Attack(g, t) && t.Wounds.Last().Loss == first + 1, "同じ出目で格闘の威力を比較");
        p.Precision = -200;
        g.State = 1;
        Check(Sim.Attack(g, t) && t.Wounds.Count == 2 && Stats.Xp(t, Stat.器用) == 3 &&
            Stats.Xp(p, Stat.器用) == 6 && Stats.Xp(t, Stat.耐久) == 8, "回避と空振り");
        t.Paralysis = 1;
        g.State = 1;
        Check(Sim.Attack(g, t) && Talents.Points(t, Talent.回避) == 20 && Stats.Xp(t, Stat.器用) == 3, "麻痺中は回避を訓練しない");
    }

    static void Weapons()
    {
        var (g, p, t) = Arena();
        p.Precision = 100;
        p.Weapon = Weapon(g, "sword");
        Gear.Set(p, WearSlot.OffHand, Weapon(g, "mace"));
        Check(Sim.Attack(g, t) && Stats.Xp(p, Stat.筋力) == 6 && Stats.Xp(p, Stat.器用) == 4 &&
            Talents.Points(p, Talent.格闘) == 0 && Talents.Points(t, Talent.回避) == 2, "二刀の経験");
        Gear.Set(p, WearSlot.OffHand, null);
        p.Weapon = Weapon(g, "bow");
        t.X = 35;
        Check(!Sim.Shoot(g, t) && Stats.Xp(p, Stat.器用) == 4, "発射前の失敗は経験なし");
        var arrows = Arrows.Make(g, 0);
        p.Bag.Add(arrows); p.QuiverId = arrows.Id;
        Check(Sim.Shoot(g, t) && Stats.Xp(p, Stat.筋力) == 6 && Stats.Xp(p, Stat.器用) == 8 &&
            Stats.Xp(p, Stat.知力) == 2 && Stats.Xp(t, Stat.耐久) == 12, "弓の命中と成長");
    }

    public static void Run()
    {
        Ratings();
        Practice();
        Weapons();
    }
}
