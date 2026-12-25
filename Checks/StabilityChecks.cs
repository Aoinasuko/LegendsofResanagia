namespace Resanagia;

internal static class StabilityChecks
{
    internal const int X = 50009, Y = 50009;

    internal static void Check(bool valid, string message)
    {
        if (!valid) throw new InvalidOperationException("支柱・崩落 / " + message);
    }

    // The unexcavated boundary is exactly seven steps from the centre.
    internal static Game Gallery(int depth = 1)
    {
        var g = new Game { Year = 501, Seed = 144 };
        var p = g.Player;
        p.Species = "人間";
        p.Id = g.Id();
        p.Name = "セリア";
        (p.X, p.Y, p.Z) = (X - 1, Y, -depth);
        g.Sites.Add(new() { Id = g.Id(), X = X + 100, Y = Y, Kind = SiteKind.Village });
        Flora.Generate(g);
        for (int y = Y - 8; y <= Y + 8; y++)
            for (int x = X - 8; x <= X + 8; x++)
            {
                g.Surface[Game.Index(x, y, 0)] = new() { Terrain = Terrain.Ground };
                g.MineDepth[Game.Index(x, y, 0)] = -depth;
                for (int z = -depth; z < 0; z++)
                    g.Levels[Game.Index(x, y, z)] = new()
                    {
                        Terrain = Math.Max(Math.Abs(x - X), Math.Abs(y - Y)) < 7 ? Terrain.Floor : Terrain.Rock,
                        Mine = true,
                        Height = 4 * z
                    };
            }
        p.Bag.Add(ItemDefinitions.Supply(g, Mining.Pick));
        return g;
    }

    public static void Run()
    {
        var g = Gallery();
        var t = g.At(X, Y, -1);
        var diagonal = g.At(X - 6, Y + 6, -1);
        diagonal.Pillar = "granite";
        Check(Stability.Distance(g, X, Y, -1) == 6 && diagonal.Walkable, "斜め６歩に柱");
        Stability.Changed(g, X, Y, -1);
        Check(!g.At(X, Y).Open, "６歩で支持");
        diagonal.Pillar = null;
        t.Terrain = Terrain.Rock;
        Check(Mining.Dig(g, X, Y, -1) && Stability.Distance(g, X, Y, -1) == 7 &&
            g.At(X, Y).Open && !g.At(X + 1, Y).Open && g.DropDepth(X, Y, 0) == 1,
            "最後の岩を掘ると７歩の中央だけが崩れる");
        Check(g.At(X + 30, Y, -1).Terrain == Terrain.Rock, "未生成の岩は不変");

        g = Gallery();
        var p = g.Player;
        t = g.At(X, Y, -1);
        t.Pillar = "granite";
        p.Bag.Clear();
        Check(!Fieldwork.Dig(g, 1, 0) && t.Pillar != null, "道具がない状態で撤去不可");
        p.Bag.Add(ItemDefinitions.Supply(g, Mining.Pick));
        var plan = Construction.Plans["pillar"];
        p.Blueprints.Add(plan.Lesson);
        for (int n = 0; n < plan.Units; n++) p.Bag.Add(Workshop.Parts["iron"].Create(g));
        Check(Construction.Build(g, plan.Id, "iron", X, Y - 1), "補強の支柱を建てる");
        Check(Fieldwork.Dig(g, 1, 0) && t.Pillar == null && g.Turn > 0 &&
            !g.At(X, Y).Open && Sim.Move(g, 1, -1), "柱の撤去・プレイヤーの柱で支え、通り抜けられる");
        Check(Construction.Dismantle(g, Construction.At(g, X, Y - 1, -1)!) &&
            g.At(X, Y).Open, "最後の自作柱の解体");

        g = Gallery(3);
        long center = Game.Index(X, Y, -2);
        g.Levels.Remove(center);
        g.MineDepth.Remove(Game.Index(X, Y, 0));
        Stability.Changed(g, X, Y, -3);
        Check(g.At(X, Y, -2) is { Open: true, Mine: true } && g.MineDepth[Game.Index(X, Y, 0)] == -2 &&
            g.At(X + 200, Y, -2).Terrain == Terrain.Rock, "未露出の天井を個別に掘り抜く");

        g = Gallery(2);
        p = g.Player;
        (p.X, p.Y, p.Z) = (X, Y, -2);
        g.At(X, Y, -2).Up = true;
        g.At(X, Y, -2).Terrain = Terrain.Stairs;
        g.At(X, Y, -1).Down = true;
        g.At(X, Y, -1).Terrain = Terrain.Stairs;
        g.At(X, Y, -1).Pillar = "granite";
        g.At(X, Y).Pillar = "oak";
        g.Levels[Game.Index(X, Y, 1)] = new() { Terrain = Terrain.Floor, Height = 4 };
        var traveller = new Actor { Id = g.Id(), Name = "エイラ", Role = Role.Recruit, X = X, Y = Y, Z = 1 };
        g.Actors.Add(traveller);
        var rack = new Furnishing { X = X, Y = Y, Z = 1, PlanId = "rack", MaterialId = "cedar", Original = Terrain.Floor };
        g.Furnishings[Game.Index(X, Y, 1)] = rack;
        var armor = ItemDefinitions.All["armor"];
        var item = armor.Create(g, armor.Materials[0]);
        rack.Suits[WearSlot.Body] = item;
        Stability.Changed(g, X, Y, -2);
        Check(g.DropDepth(X, Y, 1) == 3 && !g.At(X, Y, -2).Up && g.At(X, Y, -2).Terrain == Terrain.Floor &&
            g.Messages.Any(m => m.Contains("連鎖崩落")), "支柱を失って３階分が連鎖し、階段も切れる");
        Check(g.Furnishings.Count == 0 && g.Ground.Single(i => i.Id == item.Id).Z == -2 &&
            g.At(X, Y).Pillar == null, "設備の破壊、収納品の落下");
        Check(p.Distance(X, Y, -2) == 1 && traveller.Distance(X, Y, -2) == 1 && traveller.Distance(p) != 0 &&
            p.Hp[1] < traveller.Hp[1] && traveller.Hp[1] < traveller.MaxHp[1], "落下者と下の人は別の空きマスへ、木材より石の傷が大きい");
        g.At(X + 3, Y, -2).Pillar = "marble";
        var store = new Store(Path.Combine(Path.GetTempPath(), $"collapse-{Guid.NewGuid():N}.lor"));
        try
        {
            store.Save(g);
            var copy = store.Load();
            Check(copy.DropDepth(X, Y, 1) == 3 && copy.Player.Hp.SequenceEqual(p.Hp) &&
                copy.At(X + 3, Y, -2).Pillar == "marble", "吹き抜け・負傷・柱の保存と復元");
        }
        finally { File.Delete(store.FilePath); File.Delete(store.FilePath + ".tmp"); }
    }
}

internal sealed partial class Adventure
{
    internal void CheckStability(string folder, bool preview)
    {
        g = store.Load(); active = true; page = Page.Play;
        StabilityChecks.Check(g.Cells(g.Sites[0], 0).Any(c => c.Tile is { Pillar: "oak", Facility: Facility.Tavern } &&
            Heritage.At(g, c.X, c.Y, 0) == null), "酒場の樫柱と家具の配置");
        var dungeon = g.Sites.First(s => s.Kind == SiteKind.Dungeon);
        var tower = g.Sites.First(s => s.Kind == SiteKind.Tower);
        foreach (var s in new[] { dungeon, tower })
            for (int z = s.MinZ; z <= s.MaxZ; ++z)
                StabilityChecks.Check(g.Cells(s, z).Any(c => c.Tile is { Pillar: not null, Walkable: true, Up: false, Down: false }),
                    "洞窟と塔に通れる柱がある");
        var pillar = g.Cells(dungeon, -1).First(c => c.Tile.Pillar != null && g.Occupant(c.X, c.Y, -1) == null);
        (P.X, P.Y, P.Z) = (pillar.X, pillar.Y, -1);
        Key(Keys.X);
        StabilityChecks.Check(InspectText().Contains("洞窟の柱") && TileStyle(Here, 1).Ch == 'O', "洞窟の柱の記号と調査");
        Key(Keys.Escape);

        const int x = StabilityChecks.X, y = StabilityChecks.Y;
        g = StabilityChecks.Gallery(2);
        g.Name = "カナリス";
        P.Torch = 40;
        var ladder = g.At(x - 1, y - 1, -2);
        var landing = g.At(x - 1, y - 1, -1);
        ladder.Terrain = landing.Terrain = Terrain.Stairs;
        ladder.Up = landing.Down = true;
        P.X = x; P.Y = y;
        g.At(x, y, -1).Pillar = "marble";
        g.At(x + 1, y, -2).Pillar = "granite";
        g.At(x + 7, y - 3, -1).Terrain = Terrain.Floor;
        g.At(x + 7, y - 3, -1).Pillar = "slate";
        Key(Keys.D); Key(Keys.NumPad6);
        StabilityChecks.Check(page == Page.List && cursor == 0 && rows[0].Text.Contains("崩落"), "崩落の警告");
        Key(Keys.Down); Key(Keys.Enter);
        StabilityChecks.Check(g.DropDepth(x, y, 0) == 2 && P.Distance(x, y) == 1 &&
            g.At(x + 1, y, -2).Pillar == null, "Dとテンキーで連鎖崩落");
        StabilityChecks.Check(Sim.Climb(g, 1), "押し出された先の階段で上階へ");
        if (!preview) return;

        Key(Keys.X);
        lookX = x; lookY = y;
        var grid = new Grid();
        Draw(grid);
        using var display = new Display(10);
        display.Render(grid);
        display.Image.Save(Path.Combine(folder, "Collapse.png"), System.Drawing.Imaging.ImageFormat.Png);
    }
}
