namespace Resanagia;

internal static class StoreyChecks
{
    const int X = 50009, Y = 50009;
    internal static void Check(bool ok, string message)
    {
        if (!ok) throw new InvalidOperationException("床と階段 / " + message);
    }

    static Game Yard()
    {
        var g = new Game { Seed = 144, Year = 501 };
        g.Sites.Add(new() { Id = g.Id(), X = X + 100, Y = Y, Kind = SiteKind.Village });
        var p = g.Player;
        p.Id = g.Id();
        p.Species = "人間";
        (p.X, p.Y) = (X, Y);
        for (int y = Y - 9; y <= Y + 9; y++)
            for (int x = X - 9; x <= X + 15; x++)
                g.Surface[Game.Index(x, y, 0)] = new Tile { Terrain = Terrain.Ground };
        return g;
    }

    internal static void Supply(Game g, string id, int n)
    {
        for (int j = 0; j < n; j++) g.Player.Bag.Add(Workshop.Parts[id].Create(g));
    }

    public static void Run()
    {
        var g = Yard();
        var p = g.Player;
        p.Bag.Add(ItemDefinitions.Supply(g, Mining.Shovel));
        Supply(g, "cedar", 4);
        Check(Mining.Dig(g, X, Y, -1) && g.At(X, Y).Open && !g.At(X, Y, -1).Up && !Sim.Climb(g, -1),
            "掘っただけでは上下移動できない");
        Check(Construction.Build(g, "floor", "cedar", X, Y) && g.At(X, Y).Walkable &&
            g.DropDepth(X, Y, 0) == 0 && !g.At(X, Y, -1).Up && Sim.Move(g, X - p.X, Y - p.Y), "穴を塞いで歩く");
        Check(!Storeys.Remove(g, X, Y, 0) && Sim.Move(g, 1, 0) &&
            Storeys.Remove(g, X, Y, 0) && g.At(X, Y).Open, "足元を保護して隣から床を外す");
        Check(Construction.Build(g, "stairs", "cedar", X, Y) && Sim.Move(g, -1, 0) &&
            Sim.Climb(g, -1) && Sim.Climb(g, 1) && Storeys.Remove(g, X, Y, 0) &&
            g.At(X, Y).FloorMaterial == "cedar" && !g.At(X, Y, -1).Up && !g.At(X, Y).Down,
            "階段を両側から利用し、撤去後に踊り場が残る");
        Check(Sim.Move(g, 1, 0) && Storeys.Remove(g, X, Y, 0) && Sim.Move(g, -1, 0) && p.Z == -1,
            "再び開いた穴に落下する");
        Supply(g, "iron", 2);
        Check(Construction.Build(g, "stairs", "iron", X, Y) && Sim.Climb(g, 1), "落ちた先からも階段を架ける");

        g = Yard();
        p = g.Player;
        Supply(g, "cedar", 20);
        Check(Construction.Build(g, "stairs", "cedar", X, Y) && Sim.Climb(g, 1) &&
            g.At(X, Y, 1).StairBelow == "cedar", "初期工法で２階へ");
        Check(!g.Inside(X + 1, Y, 1) && !g.At(X + 1, Y, 1).Walkable, "空中の仮地形");
        for (int n = 1; n <= 6; ++n)
            Check(Construction.Build(g, "floor", "cedar", X + n, Y) && Sim.Move(g, 1, 0), "階段を支えに６歩まで床を延長");
        int inventory = p.Bag.Count;
        Check(!Construction.Build(g, "floor", "cedar", X + 7, Y) && !g.Inside(X + 7, Y, 1) &&
            p.Bag.Count == inventory && g.At(X + 8, Y, 1).Terrain == Terrain.Rock, "支えのない７歩先には施工せず、材料を保持");
        p.Blueprints.Add(Construction.Plans["wall"].Lesson);
        Check(Construction.Build(g, "wall", "cedar", X + 5, Y) && !g.At(X + 5, Y, 1).Walkable &&
            !Storeys.Remove(g, X + 5, Y, 1) && Construction.Dismantle(g, Construction.At(g, X + 5, Y, 1)!) &&
            g.At(X + 5, Y, 1).FloorMaterial == "cedar", "床の上に壁を建て、壁だけを外す");
        for (int n = 0; n < 6; ++n) Check(Sim.Move(g, -1, 0), "２階を歩く");
        Supply(g, "slate", 2);
        Check(Construction.Build(g, "stairs", "slate", X, Y) && g.At(X, Y, 1) is
        { Up: true, Down: true, StairAbove: "slate", StairBelow: "cedar" } && Sim.Climb(g, 1), "３階への継ぎ足し");
        var file = new Store(Path.Combine(Path.GetTempPath(), $"storeys-{Guid.NewGuid():N}.lor"));
        try
        {
            file.Save(g);
            g = file.Load(); p = g.Player;
            Check(p.Z == 2 && g.BuiltHeight[Game.Index(X, Y, 0)] == 2 && Sim.Climb(g, -1) && Sim.Climb(g, -1),
                "保存再開後に３階から地表へ戻る");
            Check(Storeys.Remove(g, X, Y, 0) && g.DropDepth(X, Y, 2) == 2 &&
                g.BuiltHeight.Values.All(z => z == 0) && !g.At(X, Y).Up && !g.At(X, Y, 1).BuiltLevel &&
                g.At(X + 6, Y, 1).Open && p.Hp[1] < p.MaxHp[1], "最後の階段を外すと２階と３階が連鎖崩落");
        }
        finally { File.Delete(file.FilePath); File.Delete(file.FilePath + ".tmp"); }

        g = Yard();
        p = g.Player;
        var river = g.At(X, Y);
        river.Terrain = Terrain.Water; river.Depth = 3;
        Bridges.Cover(river, "granite");
        Supply(g, "cedar", 2);
        Check(Construction.Build(g, "stairs", "cedar", X, Y) && Sim.Climb(g, 1) && Sim.Climb(g, -1) &&
            Sim.Move(g, 1, 0) && Bridges.Break(g, X, Y) && river.Aquatic && !river.Up &&
            g.At(X, Y, 1).Open && !g.At(X, Y, 1).Down, "橋の破壊が階段と上階にも伝わる");
        g = Yard();
        p = g.Player;
        Supply(g, "iron", 2);
        Check(Construction.Build(g, "stairs", "iron", X, Y), "浸水に備えた建物");
        var wet = g.At(X, Y, 1);
        wet.Flood = new(Terrain.Stairs, p.Id);
        wet.Terrain = Terrain.Water;
        Check(Storeys.Remove(g, X, Y, 0) && wet.Flood?.Bed == Terrain.Chasm && !wet.BuiltLevel,
            "水没した踊り場からも支えを外すと開口する");
        Sim.Tick(g);
        Check(g.At(X, Y).Flood != null, "崩落した踊り場から地上に水が落ちる");
        p.Z = Game.MaxZ;
        g.Levels[Game.Index(p.X, p.Y, p.Z)] = new Tile { Terrain = Terrain.Floor, FloorMaterial = "slate" };
        Check(Construction.Obstruction(g, Construction.Plans["stairs"], p.X, p.Y) != "", "高さ上限");
    }
}

internal sealed partial class Adventure
{
    internal void CheckStoreys(string folder, bool preview)
    {
        g = store.Load(); active = true; page = Page.Play;
        const int x = 49910, y = 50000;
        (P.X, P.Y, P.Z) = (x, y, 0);
        // Keep both landings clear while the player builds and returns by the same stairs.
        g.WildWorld = false;
        g.Actors.RemoveAll(a => a.Distance(x, y) < 40);
        ConstructionChecks.Clearing(g, x, y);
        StoreyChecks.Supply(g, "cedar", 4);

        void Choose(string name)
        {
            int i = rows.FindIndex(r => r.Name.Contains(name));
            StoreyChecks.Check(page == Page.List && i >= 0 && rows[i].Choose != null, name + " を選択");
            Key(Keys.Home);
            for (int n = 0; n < i; ++n) Key(Keys.Down);
            Key(Keys.Enter);
        }
        Key(Keys.B); Key(Keys.NumPad5); Choose("杉の階段");
        Key(Keys.PageUp);
        StoreyChecks.Check(P.Z == 1 && Here.Down && Bounds3D.Max == 1, "B で自作した階段を上る");
        Key(Keys.B); Key(Keys.Right); Choose("杉の床");
        Key(Keys.Right);
        StoreyChecks.Check(P.X == x + 1 && Here.FloorMaterial == "cedar", "２階の空きマスに床を張って移動");
        Key(Keys.V);
        StoreyChecks.Check(page == Page.Floors && Stairs(1).Any(s => s.X == x && s.Dz == -1), "自作の建物の階層図");
        Key(Keys.Escape);
        Key(Keys.Left);
        Key(Keys.B); Key(Keys.Right); Choose("設置済"); Choose("実行する");
        StoreyChecks.Check(g.At(x + 1, y, 1).Open, "２階の床を外す");
        Key(Keys.PageDown);
        StoreyChecks.Check(P.Distance(x, y, 0) == 0 && Here.Up, "自作階段の下の踊り場に戻る");
        if (!preview) return;

        // Furnish a small upper room using the same placement rules.
        Key(Keys.PageUp);
        StoreyChecks.Check(P.Z == 1, "作例用の２階へ戻る " + g.Messages.LastOrDefault());
        var room = from row in Enumerable.Range(-3, 7)
                   from col in Enumerable.Range(-4, 9)
                   orderby Math.Abs(row) + Math.Abs(col)
                   select (row, col);
        foreach (var (row, col) in room)
        {
            if (col == 0 && row == 0) continue;
            int xx = x + col, yy = y + row;
            (P.X, P.Y) = (xx - Math.Sign(col), yy - Math.Sign(row));
            StoreyChecks.Check(Here.Walkable, "施工中の足場");
            StoreyChecks.Supply(g, "cedar", 1);
            StoreyChecks.Check(Construction.Build(g, "floor", "cedar", xx, yy),
                $"上階の床 ({col}, {row}) {g.Messages.LastOrDefault()}");
            string? fixture = (col, row) switch
            {
                (0, 3) => "door",
                (2, -1) => "bed",
                (-2, -1) => "rack",
                (-2, 1) or (2, 1) => "pillar",
                _ when Math.Abs(row) == 3 || Math.Abs(col) == 4 => "wall",
                _ => null
            };
            if (fixture == null) continue;
            var plan = Construction.Plans[fixture];
            P.Blueprints.Add(plan.Lesson);
            StoreyChecks.Supply(g, "cedar", plan.Units);
            foreach (var extra in plan.Extras) StoreyChecks.Supply(g, extra.Part.Id, extra.Amount);
            StoreyChecks.Check(Construction.Build(g, fixture, "cedar", xx, yy), fixture);
        }
        (P.X, P.Y) = (x, y + 1);
        Key(Keys.X); Key(Keys.Up);
        var grid = new Grid();
        Draw(grid);
        using var display = new Display(10);
        display.Render(grid);
        display.Image.Save(Path.Combine(folder, "Storeys.png"), System.Drawing.Imaging.ImageFormat.Png);
    }
}
