namespace Resanagia;

internal static class ManaChecks
{
    internal static void Check(bool ok, string message)
    {
        if (!ok) throw new InvalidOperationException("詠唱の代償 / " + message);
    }

    static Game Scene()
    {
        var g = new Game { Year = 100, Seed = 117, State = 1, WildWorld = false };
        var p = g.Player;
        (p.Id, p.X, p.Y) = (g.Id(), 50, 50);
        for (int x = 48; x <= 60; x++)
            for (int y = 48; y <= 52; y++)
                g.Surface[Game.Index(x, y, 0)] = new() { Terrain = Terrain.Floor };
        g.ChartSurroundings();
        return g;
    }

    public static void Run()
    {
        var g = Scene();
        var p = g.Player;
        p.Skills.AddRange(["鑑定", "守護", "灯明"]);
        p.UntriedSpells["鑑定"] = 1;
        p.Mp = 1;
        var item = ItemDefinitions.Supply(g, "rations");
        item.Identified = false;
        Check(!Society.Identify(g, item, true) && !Society.Cast(g, "鑑定") && p.Mp == 1 && p.VitalLoss == 0 &&
            SpellKnowledge.Unknown(p, "鑑定"), "無効な詠唱は知識も代償も生まない");
        p.Bag.Add(item);
        int cost = Talents.Cost(p, "鑑定");
        Check(Society.Identify(g, item, true) && item.Identified && !SpellKnowledge.Unknown(p, "鑑定") &&
            p.Mp == 0 && p.VitalLoss == 5 * (cost - 1), "鑑定は現在の消費量で不足分を計算");
        p.Mp = 4;
        int before = p.VitalLoss;
        Check(Society.Cast(g, "守護") && p.Protection > 0 && p.Mp == 0 && p.VitalLoss == before, "必要量ぴったり");
        p.VitalLoss = p.MaxVitalHp - 3;
        Check(Society.Cast(g, "灯明") && p.Torch > 0 && p.Unconscious && p.Alive && p.VitalHp == -7 &&
            p.Wounds.Count == 0 && p.Hp.SequenceEqual(p.MaxHp) && !Society.Cast(g, "灯明") && p.VitalHp == -7,
            "防護中も全体HPだけが減り、発動後に意識を失う");
        Attacks();
        Formulas();
        Adventure.CheckManaTravel(Scene());
    }

    static void Attacks()
    {
        var g = Scene();
        var p = g.Player;
        p.Mp = 1;
        p.Skills.AddRange(["火矢", "腐炎"]);
        p.SpellRanks["火矢"] = 1;
        p.UntriedSpells["火矢"] = 1;
        p.UntriedSpells["腐炎"] = 2;
        var foe = new Actor { Id = g.Id(), X = 53, Y = 50, Role = Role.Monster, Hostile = true };
        g.Actors.Add(foe);
        g.At(52, 50).Terrain = Terrain.Wall;
        Check(!Sim.Cast(g, foe) && !Spellcraft.Cast(g, foe, "腐炎") && p.VitalLoss == 0 &&
            p.UntriedSpells.Count == 2 && p.Mp == 1, "遮蔽中の標的");
        g.At(52, 50).Terrain = Terrain.Floor;
        g.State = 10;
        Check(Sim.Cast(g, foe) && p.Mp == 0 && p.VitalLoss == 15 && foe.Hp.SequenceEqual(foe.MaxHp) &&
            !SpellKnowledge.Unknown(p, "火矢") && p.SpellUses["火矢"] == 1, "外れた火矢も一度分を支払う");
        g.State = 1;
        Check(Society.Cast(g, "腐炎") && p.Mp == 0 && p.VitalLoss == 35 && foe.Hp[1] < foe.MaxHp[1] &&
            !SpellKnowledge.Unknown(p, "腐炎") && p.SpellUses["腐炎"] == 1, "攻撃呪文の自動選択で二重消費しない");
    }

    static void Formulas()
    {
        var g = Scene();
        var p = g.Player;
        var f = new Formula("mana-test", "星影の光", 13, 0, "", "", [new(Essence.Light, 6, 100)], "", true, false, 7, 0, 0);
        g.Formulas.Add(f);
        p.Skills.AddRange([f.Name, Wands.ChargeSpell]);
        p.UntriedSpells[f.Name] = 1;
        p.UntriedSpells[Wands.ChargeSpell] = 2;
        p.Mp = 0;
        var scroll = Spellcraft.Make(g, f.Name, Kind.Scroll, 1);
        var wand = Wands.Make(g, new Random(7), 10);
        p.Bag.AddRange([scroll, wand]);
        int charges = wand.Charges;
        Check(!Wands.Recharge(g, p, wand) && Society.Use(g, scroll) && Society.Use(g, wand) &&
            !p.Bag.Contains(scroll) && wand.Charges == charges - 1 && p.VitalLoss == 0 && p.UntriedSpells.Count == 2,
            "巻物・杖・無効な充填では詠唱の知識と代償が発生しない");
        Check(Wands.Recharge(g, p, wand) && wand.Charges == charges && p.VitalLoss == 20 && p.Mp == 0 &&
            !SpellKnowledge.Unknown(p, Wands.ChargeSpell), "杖の補充呪文");
        var npc = new Actor { Id = g.Id(), X = 52, Y = 50, Mp = 0, Skills = [f.Name] };
        g.Actors.Add(npc);
        Check(!Arcana.Cast(g, npc, npc, f) && npc.VitalLoss == 0 && SpellKnowledge.Unknown(p, f.Name),
            "NPC は全体HPで補えない");
        int light = p.Torch;
        p.Mp = 2;
        Check(Arcana.CastAt(g, p, f, p.X, p.Y) && !SpellKnowledge.Unknown(p, f.Name) &&
            p.Torch > light && p.VitalLoss == 45 && p.Mp == 0, "生成呪文は固有名と固有コストを使用");
    }
}

internal sealed partial class Adventure
{
    internal static void CheckManaTravel(Game world)
    {
        var a = new Adventure(new Store(Path.Combine(Path.GetTempPath(), $"mana-{Guid.NewGuid():N}.lor")))
        { g = world, page = Page.Play };
        var p = world.Player;
        p.UntriedSpells["渡りの術"] = 1;
        p.Mp = 1;
        p.VitalLoss = p.MaxVitalHp - 5;
        a.OfferPassage(53, 50);
        ManaChecks.Check(a.page == Page.List && a.rows[0].Text.Contains("全体HP 25"), "渡りの術の負担表示");
        a.Key(Keys.Escape);
        ManaChecks.Check(p.Mp == 1 && p.VitalHp == 5 && world.Turn == 0 && SpellKnowledge.Unknown(p, "渡りの術"),
            "渡りの術の取消");
        a.OfferPassage(53, 50);
        a.Key(Keys.Down);
        a.Key(Keys.Enter);
        ManaChecks.Check(p.X == 53 && p.Y == 50 && p.Mp == 0 && p.Unconscious && p.VitalHp == -20 &&
            !SpellKnowledge.Unknown(p, "渡りの術"), "渡りの術は移動後に気絶");
    }
}
