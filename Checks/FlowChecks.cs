namespace Resanagia;

internal static class FlowChecks
{
    const int X = 50_000, Y = 50_000;

    static void Check(bool pass, string detail)
    {
        if (!pass) throw new InvalidOperationException("液体の流れ " + detail);
    }

    static Game District()
    {
        var g = new Game { Seed = 414, Year = 501 };
        g.Player.Id = g.Id();
        (g.Player.X, g.Player.Y) = (X, Y);
        g.Sites.Add(new Site { Id = g.Id(), Name = "村", Kind = SiteKind.Village, X = X + 120, Y = Y });
        for (int y = Y - 3; y <= Y + 3; y++)
            for (int x = X - 3; x <= X + 35; x++)
                g.Surface[Game.Index(x, y, 0)] = new Tile { Terrain = Terrain.Ground };
        return g;
    }

    static Tile Below(Game g, int dx, int z, Terrain kind, bool mine = false) =>
        g.Levels[Game.Index(X + dx, Y, z)] = new() { Terrain = kind, Mine = mine, Height = 4 * z };

    static Game Reload(Game g)
    {
        var file = new Store(Path.Combine(Path.GetTempPath(), $"lor-flow-{Guid.NewGuid():N}.lor"));
        try { file.Save(g); return file.Load(); }
        finally { File.Delete(file.FilePath); File.Delete(file.FilePath + ".tmp"); }
    }

    static void Shaft()
    {
        var g = District();
        var p = g.Player;
        g.At(X, Y).Terrain = Terrain.Water;
        g.At(X, Y).Depth = 1;
        Below(g, 0, -1, Terrain.Chasm);
        Below(g, 0, -2, Terrain.Chasm);
        Below(g, 0, -3, Terrain.Floor);
        Below(g, 1, -3, Terrain.Floor);
        Below(g, 0, -4, Terrain.Floor);
        Sim.FlowChanged(g, X, Y, -1, p);
        Sim.FlowChanged(g, X, Y, -1, p);
        Check(g.FlowFront.Count == 1 && Sim.FlowHint(g, X, Y, 0).Contains("下の階"), "重複しない水源");
        p.Boat = true;
        p.Sleep = 1;
        Sim.Tick(g);
        Check(p.Z == -1 && !p.Boat && p.Sleep == 0 && p.Air == Sim.MaxAir - 1 &&
            g.At(X, Y, -1).Aquatic && g.At(X, Y, -2).Open, "毎ターン１層落下・呼吸");
        g = Reload(g);
        p = g.Player;
        Check(g.FlowFront.Count == 1 && g.At(X, Y, -1).Flood?.Owner == p.Id, "流入中の保存");
        Sim.Tick(g);
        Sim.Tick(g);
        Check(p.Z == -3 && g.FlowFront.Count == 0 && g.At(X, Y, -3).Aquatic && !g.At(X, Y, -4).Aquatic,
            "再開後も下へ流れ、無傷の床で止まる");
        int hp = p.Hp[1];
        p.Air = 1;
        Sim.Tick(g);
        Check(p.Hp[1] == hp - 5 && Sim.Move(g, 1, 0), "流れに巻き込まれた後に溺れ、横へ脱出できる");
        Sim.Tick(g);
        Check(p.Air == Sim.MaxAir && Sim.Move(g, -1, 0) && Sim.Climb(g, 1) && Sim.Climb(g, 1) &&
            Sim.Climb(g, 1) && p.Z == 0, "浸水した竪穴を泳いで浮上");
    }

    static void Mine()
    {
        var g = District();
        var p = g.Player;
        p.Bag.Add(ItemDefinitions.Supply(g, Mining.Shovel));
        var river = g.At(X + 1, Y);
        river.Terrain = Terrain.Water;
        river.Depth = 3;
        Check(Mining.Dig(g, X, Y, -1) && p.Distance(X - 1, Y, 0) == 0 &&
            g.At(X, Y).Open && g.FlowFront.Count > 0, "水辺の掘削で退避して流入を検知");
        Sim.Tick(g);
        Check(g.At(X, Y).Flood?.Bed == Terrain.Chasm && g.At(X, Y, -1) is { Aquatic: true, Mine: true, Up: false } &&
            g.At(X, Y, -2).Terrain == Terrain.Rock, "掘った穴と隣接する坑道が浸水、未掘削の地層に侵入しない");
        Check(Sim.Move(g, 1, 0) && p.Z == -1 && Sim.Climb(g, 1), "浸水した穴に踏み込むと沈み、泳いで戻れる");
        var pillar = Below(g, -1, -1, Terrain.Floor, true);
        pillar.Pillar = "granite";
        var wall = Below(g, -2, -1, Terrain.Wall, true);
        Sim.FlowChanged(g, X - 1, Y, -1, p);
        Sim.Tick(g);
        Check(pillar.Aquatic && pillar.Pillar == "granite" && Stability.Distance(g, X - 1, Y, -1) == 0 &&
            wall.Terrain == Terrain.Wall && g.FlowFront.Count == 0, "柱は浸水しても支えを維持し壁は水を遮る");
        wall.Terrain = Terrain.Floor;
        var key = Game.Index(X - 2, Y, -1);
        var support = g.Furnishings[key] = new()
        {
            PlanId = "pillar",
            MaterialId = "cedar",
            X = X - 2,
            Y = Y,
            Z = -1,
            Original = Terrain.Floor
        };
        Sim.FlowChanged(g, X - 2, Y, -1, p);
        Sim.Tick(g);
        (p.X, p.Z) = (X - 1, -1);
        Check(wall.Aquatic && Stability.Distance(g, X - 2, Y, -1) == 0 && Construction.Dismantle(g, support) &&
            wall.Aquatic && !g.Furnishings.ContainsKey(key), "水没した建築物の撤去で水が消えない");
    }

    static void Lava()
    {
        var g = District();
        g.Player.X += 31;
        Below(g, 0, -1, Terrain.Lava);
        var edge = Below(g, 1, -1, Terrain.Stairs, true);
        edge.Down = true;
        Below(g, 1, -2, Terrain.Stairs, true).Up = true;
        var a = new Actor { Id = g.Id(), Role = Role.Captive, X = X, Y = Y, Z = -1 };
        g.Actors.Add(a);
        Sim.FlowChanged(g, X + 1, Y, -1);
        Sim.Tick(g);
        Check(a.X == X + 1 && a.Z == -1 && edge.Terrain == Terrain.Lava && a.Hp[1] < a.MaxHp[1],
            "画面外で横から流れ込む溶岩と生物");
        int hp = a.Hp[1];
        Sim.Tick(g);
        Check(a.Z == -2 && g.At(X + 1, Y, -2).Terrain == Terrain.Lava && a.Hp[1] < hp,
            "溶岩に流され、下の階でも熱傷を負う");
    }

    static void Collapse()
    {
        const int x = StabilityChecks.X, y = StabilityChecks.Y;
        var g = StabilityChecks.Gallery(2);
        var p = g.Player;
        (p.X, p.Y, p.Z) = (x, y, 0);
        g.At(x, y).Terrain = Terrain.Oasis;
        Stability.Changed(g, x, y, -2);
        Check(g.At(x, y, -1).Open && g.FlowFront.Count > 0, "崩落でくぼ地の底が抜ける");
        Sim.Tick(g);
        Sim.Tick(g);
        Check(p.Z == -2 && g.At(x, y, -2).Aquatic && Sim.Climb(g, 1) && Sim.Climb(g, 1) && p.Z == 0,
            "崩れた天井を通って押し流され、浅い水面にも浮上できる");
    }

    static void Opening()
    {
        var g = District();
        var p = g.Player;
        p.Z = -1;
        Below(g, 0, -1, Terrain.Water);
        Below(g, 1, -1, Terrain.Chasm);
        Below(g, 1, -2, Terrain.Floor);
        p.Mp = 0;
        var tonic = new Formula("mp", "青い薬", 1, 0, "", "",
            [new(Essence.Mana, 4, 100, Delivery.飛沫, Trigger.滞在)], "", false, false, 0, 3, 0, Shape.液溜まり, 5);
        Discipline.Place(g, tonic, 0, p, p.X, p.Y, p.Z);
        Sim.OpeningGenerated(g, X + 1, Y, -1);
        Sim.Tick(g);
        Check(p.X == X + 1 && p.Z == -1 && g.At(p.X, p.Y, p.Z).Flood?.Bed == Terrain.Chasm,
            "生成した穴の縁から水が流れる");
        Sim.Tick(g);
        Check(p.Z == -2 && g.FlowFront.Count == 0, "縁を越えた水と一緒に落下");
        Check(g.Fields.Single() is { X: X + 1, Z: -2, End: 5 } && p.Mp == 4,
            "水流と一緒に移動する薬液は残り時間と連続滞在を保持する");
    }

    static void Potions()
    {
        var g = District();
        g.At(X + 1, Y).Terrain = Terrain.Cliff;
        Below(g, 1, -1, Terrain.Chasm);
        Below(g, 1, -2, Terrain.Floor);
        var victim = new Actor { Id = g.Id(), X = X + 1, Y = Y, Z = -2, Role = Role.Monster };
        g.Actors.Add(victim);
        var f = new Formula("venom", "毒の滴", 401, 0, "", "", [new(Essence.Poison, 5, 100)],
            "", false, true, 0, 3, 0, Shape.液溜まり, 6);
        var vial = new Item { Id = g.Id(), Kind = Kind.Potion, Name = f.Name, Formula = f, Identified = true };
        g.Player.Bag.Add(vial);
        Check(Discipline.Throw(g, vial, X + 1, Y) && victim.Poison > 0 &&
            g.Fields.Single() is { Z: -2, End: 6 } && g.At(X + 1, Y, -1).Open, "投げた薬だけが穴を落ちて着地点に残る");
        Discipline.Place(g, f with { Id = "mist", Spell = true, Form = Shape.霧 }, 0, g.Player, X + 1, Y, 0);
        Check(g.Fields[^1].Z == 0, "魔法の霧は液体として落ちない");
    }

    public static void Run()
    {
        Shaft();
        Mine();
        Lava();
        Collapse();
        Opening();
        Potions();
    }
}
