namespace Resanagia;

internal static class BridgeChecks
{
    const int X = Game.W / 2 + 110, Y = Game.H / 2;

    public static void Check(bool ok, string text)
    {
        if (!ok) throw new InvalidOperationException("橋 / " + text);
    }

    static Game Crossing(int seed)
    {
        var g = new Game { Seed = seed, Year = 501 };
        g.Roads.Add(new Highway(X - 80, Y, X + 80, Y));
        g.Sites.Add(new Site { Id = g.Id(), X = X - 80, Y = Y, Kind = SiteKind.Village });
        var p = g.Player;
        p.Id = g.Id();
        (p.X, p.Y) = (X - 11, Y);
        return g;
    }

    public static void Run()
    {
        HashSet<string> materials = [];
        for (int seed = 1; seed <= 12; seed++)
        {
            var world = Crossing(seed);
            var material = world.At(X, Y).BridgeMaterial!;
            materials.Add(MaterialDefinitions.All[material].Group);
            for (int y = Y - 1; y <= Y + 1; ++y)
                for (int x = X - 5; x <= X + 5; ++x)
                    Check(world.At(x, y) is { Terrain: Terrain.Bridge, Aquatic: false, UnderBridge: Terrain.Water } deck &&
                        deck.BridgeMaterial == material && world.At(x, y, -deck.Depth).Aquatic &&
                        !world.Inside(x, y, -deck.Depth - 1), "３マス幅・材質・橋下の水深");
            world.CommitTerrain();
            Check(world.At(X, Y).BridgeMaterial == material && world.At(X, Y + 2).Aquatic &&
                world.Surface.Count == 0 && world.State == 1, "地形キャッシュと乱数の独立");
        }
        Check(materials.SetEquals(["wood", "stone"]), "木橋・石橋の変化");
        int edge = 512 * 98 - 1;
        Game boundary = new() { Seed = 19 };
        boundary.Roads.Add(new Highway(X - 500, edge, X + 500, edge));
        int mid = Enumerable.Range(X - 500, 1001).First(x => boundary.At(x, edge).Depth == 5);
        Check(boundary.At(mid, edge + 1).BridgeMaterial != null, "地形索引の境界をまたぐ端の橋床");
        Game vertical = new() { Seed = 27 };
        vertical.Roads.Add(new Highway(X, Y - 48, X, Y + 48));
        Check(Enumerable.Range(X - 1, 3).All(x => vertical.At(x, Y).Terrain == Terrain.Bridge), "南北の街道の幅");

        var g = Crossing(82);
        var p = g.Player;
        var ally = new Actor { Id = g.Id(), X = X - 12, Y = Y, Companion = true, Role = Role.Recruit };
        g.Actors.Add(ally);
        for (int n = 0; n < 23; n++)
        {
            Check(Sim.Move(g, 1, 0), "陸から陸まで歩いて渡る");
            Sim.Tick(g);
            Check(p.Z == 0 && ally.Z == 0 && !g.At(ally.X, ally.Y).Aquatic, "筏なしで仲間と渡る");
        }
        Check(ally.X > X + 9, "対岸で合流");
        g.Actors.Clear();
        (p.X, p.Y, p.Z) = (X, Y, -1);
        Check(!Sim.Climb(g, 1) && Sim.Move(g, 0, 1) && Sim.Move(g, 0, 1) && Sim.Climb(g, 1) && p.Z == 0,
            "橋の下を泳いで脇から浮上");

        (p.X, p.Y) = (X, Y);
        void Place(string id, string part, int x = X, int y = Y + 1)
        {
            var recipe = Construction.Plans[id];
            p.Blueprints.Add(recipe.Lesson);
            foreach (var cost in recipe.Extras.Prepend(new PartCost(Workshop.Parts[part], recipe.Units)))
                for (int j = 0; j < cost.Amount; ++j) p.Bag.Add(cost.Part.Create(g));
            Check(Construction.Build(g, id, part, x, y), id + " の設置 " + g.Messages.LastOrDefault());
        }
        var surface = g.At(X, Y + 1);
        string? original = surface.BridgeMaterial;
        Place("pillar", "iron");
        var pillar = Construction.At(g, X, Y + 1, 0)!;
        Check(pillar.Plan.Kind == BuildingKind.Pillar && pillar.Glyph == 'O' && surface.Walkable &&
            Construction.Dismantle(g, pillar) && surface.Terrain == Terrain.Bridge &&
            surface.BridgeMaterial == original, "自作支柱を歩いて通れ、撤去後も橋が残る");
        Place("wall", "slate");
        Place("sconce", "cedar");
        Check(!surface.Walkable && g.Sconces.Count == 1 && g.At(X, Y + 1, -1).Aquatic, "壁と壁灯を橋上に置く");
        Check(Bridges.Break(g, X, Y + 1) && g.Sconces.Count == 0 && g.Furnishings.Count == 0 &&
            !Bridges.Break(g, X, Y + 1), "橋と壁と灯りの同時破壊");
        g.CommitTerrain();
        Check(g.At(X, Y + 1) is { Aquatic: true, BridgeMaterial: null, Depth: 5 } &&
            g.At(X, Y).BridgeMaterial == original, "壊したマスだけ元の水面に戻る");

        Place("bridge", "cedar");
        Place("rack", "slate");
        var definition = ItemDefinitions.All["armor"];
        var armor = definition.Create(g, definition.Materials[0]);
        p.Bag.Add(armor);
        Check(Construction.Hang(g, Construction.At(g, X, Y + 1, 0)!, armor), "橋上の防具立て");
        Check(Bridges.Break(g, X + 1, Y), "別の橋床の破壊");
        string path = Path.Combine(Path.GetTempPath(), $"bridge-{Guid.NewGuid():N}.lor");
        try
        {
            var store = new Store(path);
            store.Save(g);
            g = store.Load();
            p = g.Player;
            Check(g.At(X + 1, Y).Aquatic && g.At(X, Y + 1) is { Terrain: Terrain.Floor, BridgeMaterial: "cedar" } &&
                g.At(X, Y + 1, -1).Aquatic && g.At(X, Y).BridgeMaterial == original, "自然橋・破壊跡・再建・建築物を復元");
            Check(Bridges.Break(g, X, Y + 1) && Construction.At(g, X, Y + 1, 0) == null &&
                g.Ground.Single(i => i.Id == armor.Id) is { X: X, Y: Y + 1, Z: 0 }, "防具立ては壊れ、中の防具は残る");
            Place("bridge", "slate");
            Check(g.At(X, Y + 1).BridgeMaterial == "slate", "回収のための再架橋");
        }
        finally { File.Delete(path); File.Delete(path + ".tmp"); }

        (p.X, p.Y, p.Z) = (X + 20, Y, 0);
        var flood = g.Pin(p.X, Y + 1);
        flood.Flood = new(Terrain.Ground, p.Id);
        flood.Terrain = Terrain.Water;
        flood.Depth = 1;
        Place("bridge", "cedar", p.X);
        Place("wall", "cedar", p.X);
        Check(!g.Inside(p.X, Y + 1, -1) &&
            Construction.Dismantle(g, Construction.At(g, p.X, Y + 1, 0)!) && flood.Terrain == Terrain.Bridge &&
            Bridges.Break(g, p.X, Y + 1) && flood.Aquatic && flood.Flood.Bed == Terrain.Ground,
            "流れ込んだ水の下に架空の水柱を作らず、壁と橋を順に取り外せる");

        (p.X, p.Y, p.Z) = (X + 30, Y, -1);
        g.Levels[Game.Index(p.X, Y, -1)] = new() { Terrain = Terrain.Floor, Mine = true };
        g.Levels[Game.Index(p.X, Y + 1, -1)] = new() { Terrain = Terrain.Chasm, Mine = true };
        g.Levels[Game.Index(p.X, Y + 1, -2)] = new() { Terrain = Terrain.Floor, Mine = true };
        Place("bridge", "cedar", p.X);
        Check(g.DropDepth(p.X, Y + 1, -1) == 0 && Bridges.Break(g, p.X, Y + 1, -1) &&
            g.DropDepth(p.X, Y + 1, -1) == 1, "坑道の吹き抜けの架橋と再開口");

        var tower = new Site { Id = g.Id(), X = p.X, Y = p.Y, Kind = SiteKind.Tower, MaxZ = 2 };
        g.Sites.Add(tower);
        p.Z = 1;
        g.Levels[Game.Index(p.X, Y, 1)] = new() { SiteId = tower.Id, Terrain = Terrain.Floor };
        var floor = g.Levels[Game.Index(p.X, Y + 1, 1)] = new() { SiteId = tower.Id, Terrain = Terrain.Floor, Pillar = "cedar" };
        Check(Construction.Obstruction(g, Construction.Plans["pillar"], p.X, Y + 1) != "", "既存の柱を保護");
        floor.Pillar = null;
        Check(Construction.Obstruction(g, Construction.Plans["wall"], p.X, Y + 1) != "", "塔の通常床は補強のみ可能");
        Place("pillar", "cedar", p.X);
        Check(Stability.Distance(g, p.X, Y + 1, 1) == 0 && floor.Walkable, "塔の床を補強");

        (p.X, p.Y, p.Z) = (X, Y, 0);
        int hp = p.Hp.Sum();
        Check(Bridges.Break(g, X, Y) && p.Hp.Sum() < hp && p.Distance(X, Y) > 0, "足元の橋の破壊による負傷と押し出し");
    }
}

internal sealed partial class Adventure
{
    internal void CheckBridge(string folder, bool preview)
    {
        g = store.Load(); active = true; page = Page.Play;
        int x = Game.W / 2 + 110, y = Game.H / 2;
        (P.X, P.Y, P.Z) = (x, y + 1, 0);
        P.Blueprints.Add(Construction.Plans["bridge"].Lesson);
        P.Bag.Add(Workshop.Parts["slate"].Create(g));
        void Select(string name)
        {
            int index = rows.FindIndex(r => r.Name.Contains(name));
            BridgeChecks.Check(page == Page.List && index >= 0, title + " に " + name + " がない");
            Key(Keys.Home);
            for (int i = 0; i < index; ++i) Key(Keys.Down);
            Key(Keys.Enter);
        }
        Key(Keys.X); Key(Keys.Enter);
        BridgeChecks.Check(rows.Any(r => r.Text.Contains("橋の下")), "橋の材質と水深を調べる");
        Key(Keys.Escape); Key(Keys.Escape);
        if (preview)
        {
            var grid = new Grid();
            Draw(grid);
            using var display = new Display(10);
            display.Render(grid);
            display.Image.Save(Path.Combine(folder, "Bridge.png"), System.Drawing.Imaging.ImageFormat.Png);
        }
        Key(Keys.B); Key(Keys.Down); Select("粘板岩の橋");
        BridgeChecks.Check(g.At(x, y + 2).BridgeMaterial == "slate" && P.LastPlan == "bridge", "建築メニューで橋を延ばす");
        Key(Keys.D2); Select("石橋（粘板岩）  南 1歩"); Select("実行する");
        BridgeChecks.Check(g.At(x, y + 2).Aquatic && Here.Terrain == Terrain.Bridge, "橋の解体を確認して実行");
    }
}
