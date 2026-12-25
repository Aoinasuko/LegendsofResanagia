namespace Resanagia;

internal static class MiningChecks
{
    const int X = 50009, Y = 50009;
    internal static void Check(bool ok, string message)
    {
        if (!ok) throw new InvalidOperationException("採掘 / " + message);
    }

    public static void Run()
    {
        Geology();
        DeepestLayer();
        var g = new Game { Seed = 144, Year = 501 };
        g.Sites.Add(new() { Id = g.Id(), X = X + 100, Y = Y, Kind = SiteKind.Village });
        var p = g.Player;
        p.Species = "人間"; p.Id = g.Id();
        (p.X, p.Y) = (X, Y);
        Flora.Generate(g);
        for (int dy = -2; dy <= 2; dy++)
            for (int dx = -2; dx <= 2; dx++)
                g.Surface[Game.Index(X + dx, Y + dy, 0)] = new Tile { Terrain = Terrain.Ground };
        g.Regrows[Game.Index(X, Y, 0)] = Farming.Day;
        var tree = g.At(X - 1, Y);
        tree.Terrain = Terrain.Tree;
        Check(!Mining.Dig(g, X - 1, Y, 0) && !Mining.Dig(g, X, Y, -1), "道具がない");
        var axe = ItemDefinitions.Supply(g, Mining.Axe);
        p.Bag.Add(axe);
        axe.ShopId = 42;
        Check(!Mining.Dig(g, X - 1, Y, 0), "未払いの道具");
        axe.ShopId = 0; axe.Identified = false;
        Check(!Mining.Dig(g, X - 1, Y, 0), "未鑑定の道具");
        axe.Identified = true;
        for (int i = 1; i < Inventory.Limit; i++) p.Bag.Add(ItemDefinitions.Supply(g, "box"));
        int before = g.NextId;
        Check(!Mining.Dig(g, X - 1, Y, 0) && tree.Terrain == Terrain.Tree && before == g.NextId, "空きがない");
        p.Bag.RemoveAll(i => i != axe);
        p.Bag.Add(ItemDefinitions.Supply(g, Mining.Pick));
        p.Bag.Add(ItemDefinitions.Supply(g, Mining.Shovel));
        tree.SiteId = g.Sites[0].Id;
        Check(!Mining.Dig(g, X - 1, Y, 0), "集落を守る");
        tree.SiteId = 0;
        var cut = Mining.Inspect(g, X - 1, Y, 0);
        Check(Mining.Dig(g, X - 1, Y, 0) && !Mining.Dig(g, X - 1, Y, 0) &&
            Smithing.Supply(p, cut.Deposit!.Part).Count() == cut.Count &&
            SkillDefinitions.Action(Talent.伐採).Practiced(p), "木材を一度だけ回収して成長");
        var seed = Flora.Seed(g, g.Plants.Single(s => s.Id == "healleaf"));
        p.Bag.Add(seed);
        Check(Farming.Sow(g, seed, X - 1, Y), "伐採直後の耕作");
        p.X--;
        Check(!Mining.Dig(g, X - 1, Y, -1), "作物の保護");
        p.X++;
        var rock = g.At(X + 1, Y);
        rock.Terrain = Terrain.Rock;
        Check(Mining.Dig(g, X + 1, Y, 0) && Farming.Clear(g, X + 1, Y), "地表の岩を除去");
        g.Furnishings[Game.Index(X, Y, 0)] = new() { X = X, Y = Y };
        Check(!Mining.Dig(g, X, Y, -1), "家具を保護");
        g.Furnishings.Clear();
        g.At(X, Y + 1).Terrain = Terrain.Water;
        g.At(X, Y + 1).Depth = 4;
        g.Levels[Game.Index(X, Y - 1, -1)] = new Tile { Terrain = Terrain.Wall };
        Check(!Mining.Dig(g, X, Y, -2) && Mining.Dig(g, X, Y, -1) && !Mining.Dig(g, X, Y, -1) &&
            p.Z == 0 && p.Distance(X, Y) == 1, "足元を掘って穴の隣に退避");
        PlaceStairs(g, X, Y);
        Check(Sim.Climb(g, -1) &&
            g.At(X, Y + 1, -1).Aquatic && g.At(X, Y - 1, -1).Terrain == Terrain.Wall &&
            !Mining.Dig(g, X, Y + 1, -1) && !Mining.Dig(g, X, Y - 1, -1), "竪穴・水域と既存の壁の保護");
        Check(Mining.Protected(g, X, Y, 0, 0) && !Mining.Protected(g, X + 10, Y, 0, 0), "坑道上の建設を保護");
        Check(!Mining.Dig(g, X, Y, -2) && Mining.Inspect(g, X, Y, -2).Error.Contains("階段") &&
            g.At(X, Y, -1).Up, "階段を壊さず横穴の掘り方を案内");
        Check(Mining.Dig(g, X + 1, Y, -1) && !Mining.Dig(g, X + 1, Y, -1) &&
            Sim.Move(g, 1, 0) && SkillDefinitions.Action(Talent.採掘).Practiced(p), "横穴の通行・成長");
        Check(Mining.Dig(g, X + 1, Y, -2) && p.Distance(X, Y, -1) == 0, "横穴から下へ掘り、階段に退避");
        PlaceStairs(g, X + 1, Y);
        Check(Sim.Climb(g, -1) && !Mining.Dig(g, X + 1, Y, Game.MinZ - 1), "階段の乗り継ぎ・深度の制限");
        var store = new Store(Path.Combine(Path.GetTempPath(), $"resanagia-mine-{Guid.NewGuid():N}.lor"));
        try
        {
            store.Save(g);
            var copy = store.Load();
            Check(copy.Player.Z == -2 && copy.MineDepth[Game.Index(X + 1, Y, 0)] == -2 &&
                copy.At(X + 1, Y, -1).StairBelow == "cedar" && copy.At(X, Y, -1).StairAbove == "cedar" &&
                Sim.Climb(copy, 1) && Sim.Move(copy, -1, 0) && Sim.Climb(copy, 1) &&
                copy.Player.Z == 0 && copy.Plots.Count == 1, "坑道と伐採地の保存・地表への帰還");
        }
        finally { File.Delete(store.FilePath); File.Delete(store.FilePath + ".tmp"); }
    }

    static void PlaceStairs(Game g, int x, int y)
    {
        var p = g.Player;
        var head = g.At(x, y, p.Z);
        var foot = g.At(x, y, p.Z - 1);
        Check(head is { Terrain: Terrain.Chasm, Mine: true, Down: false } &&
            foot is { Terrain: Terrain.Floor, Mine: true, Up: false }, "掘削だけでは上下に階段はできない");
        var cedar = Workshop.Parts["cedar"];
        p.Bag.AddRange([cedar.Create(g), cedar.Create(g)]);
        int stock = Construction.Stock(p, cedar).Count();
        Check(Construction.Build(g, "stairs", "cedar", x, y) && Construction.Stock(p, cedar).Count() == stock - 2 &&
            head.Down && foot.Up && Sim.Move(g, x - p.X, y - p.Y), "穴の隣から杉２個で階段を造り、上に立つ");
    }

    static void DeepestLayer()
    {
        const int z = Game.MinZ;
        var g = new Game { Seed = 731 };
        var p = g.Player;
        p.Species = "ドワーフ";
        p.Bag.Add(ItemDefinitions.Supply(g, Mining.Pick));
        int x = Enumerable.Range(X, 100).First(i => Mining.Magma(g, i, Y, z) && !Mining.Magma(g, i + 1, Y, z));
        for (int dx = 0; dx < 2; dx++)
        {
            g.Surface[Game.Index(x + dx, Y, 0)] = new() { Terrain = Terrain.Ground };
            g.Levels[Game.Index(x + dx, Y, z + 1)] = new() { Terrain = Terrain.Floor, Mine = true };
        }
        (p.X, p.Y, p.Z) = (x, Y, z + 1);
        Check(!Mining.Dig(g, x, Y, z) && !g.At(x, Y, p.Z).Down, "真下が溶岩なら掘らない");
        p.X++;
        Check(Mining.Dig(g, p.X, Y, z) && p.X == x, "最深層の穴を掘って退避");
        PlaceStairs(g, x + 1, Y);
        Check(Sim.Climb(g, -1) && g.At(x, Y, z).Terrain == Terrain.Lava &&
            !Mining.Dig(g, x, Y, z) && !Mining.Dig(g, p.X, Y, z - 1) && Sim.Climb(g, 1),
            "溶岩を避けて地下100階に下り、さらに深く掘れないことを確認");
    }

    static void Geology()
    {
        var bad = XmlData.Root("Geology.xml", "Geology");
        bad.Add(bad.Elements("Layer").First());
        try { Mining.Read(bad); Check(false, "地層の重複を見逃した"); }
        catch (InvalidDataException) { }
        finally { Mining.Load(); }
        var g = new Game { Seed = 1264 };
        uint state = g.State;
        HashSet<Deposit> found = [];
        for (int x = X; x < X + 160; ++x)
        {
            var top = g.Surface[Game.Index(x, Y, 0)] = x % 2 == 0
                ? new Tile { Height = 13, Biome = Biome.Mountain } : new Tile { Height = 2, Biome = Biome.Grass };
            for (int z = Game.MinZ; z <= 0; z++)
            {
                var d = Mining.Stone(g, x, Y, z);
                Check(d.Fits(top, z) && Mining.Stone(g, x, Y, z) == d, "鉱脈の地域・高さ・再現性");
                if (!Mining.Magma(g, x, Y, z)) found.Add(d);
            }
        }
        Check(state == g.State && Mining.Minerals.All(found.Contains), "全鉱種の出現と乱数の独立");
        var p = g.Player;
        var anvil = Workshop.Benches["anvil"].Create(g);
        foreach (var d in Mining.Minerals)
        {
            p.Bag.Clear();
            var piece = d.Gather(g);
            p.Bag.Add(piece);
            if (d.Ore)
            {
                piece.Stolen = true;
                Check(!Mining.Refine(g, piece) && !Smithing.Supply(p, d.Part).Any(), "金床なしでは鉱石のまま");
                g.Ground.Add(anvil);
                Check(Mining.Refine(g, piece) && !Mining.Refine(g, piece) && p.Bag.Single().Stolen, "精錬・盗品の保持");
                g.Ground.Remove(anvil);
            }
            Check(Smithing.Supply(p, d.Part).Count() == 1, d.Name + "を工房に渡す");
        }
    }
}

internal sealed partial class Adventure
{
    internal void CheckMining(string folder, bool preview)
    {
        g = store.Load(); active = true; page = Page.Play;
        void Select(string name, bool accept = true)
        {
            int index = rows.FindIndex(r => r.Name.Contains(name, StringComparison.Ordinal));
            MiningChecks.Check(index >= 0, $"{title} に {name} がない。");
            Key(Keys.Home);
            for (int i = 0; i < index; ++i) Key(Keys.Down);
            if (accept) Key(Keys.Enter);
        }
        P.Gold = 1000;
        var town = g.Sites[0];
        foreach (var shop in new[] { Facility.Smith, Facility.Market })
        {
            var vendor = g.Actors.First(a => a.SiteId == town.Id && a.Facility == shop && Markets.Fixed(a));
            var shelf = vendor.Shop!;
            (P.X, P.Y, P.Z) = (shelf.X, shelf.Y, shelf.Z);
            foreach (var id in new[] { Mining.Axe, Mining.Shovel, Mining.Pick })
            {
                var tool = Markets.Stock(g, vendor).First(i => i.BaseId == id);
                if (shop == Facility.Smith)
                    MiningChecks.Check(Smithing.Learn(g, vendor, id) || Smithing.Knows(P, Workshop.Plans[id]), id + "の伝授");
                else MiningChecks.Check(Society.Pickup(g, tool) && Society.Pay(g, vendor, tool) &&
                    (tool.Identified || Society.Identify(g, tool, false)), id + "を市場で購入");
            }
        }
        var pos = (from y in Enumerable.Range(town.Y + 20, 70)
                   from x in Enumerable.Range(town.X + 20, 70)
                   where g.Inside(x, y) && g.At(x, y) is { SiteId: 0, Terrain: Terrain.Ground or Terrain.Grass } &&
                         Farming.At(g, x, y, 0) == null && g.Occupant(x, y) == null &&
                         g.At(x + 1, y).Terrain is Terrain.Ground or Terrain.Grass &&
                         Mining.Stone(g, x + 1, y, -1).Ore
                   select (x, y)).First();
        (P.X, P.Y) = pos;
        long before = g.Turn;
        Key(Keys.Shift | Keys.F); Select("伐採・採掘"); Key(Keys.Escape);
        MiningChecks.Check(!Here.Down && page == Page.List && title.Contains("製作") && g.Turn == before, "方向指定を取り消して製作に戻る");
        Key(Keys.Escape);
        Key(Keys.D); Key(Keys.NumPad5); Select("実行する");
        MiningChecks.Check(g.At(pos.x, pos.y).Open && P.Distance(pos.x, pos.y) == 1 &&
            g.Turn > before + 1, "足元のショベルと掘削時間");
        var toward = Keys.NumPad5 + (pos.x - P.X) - 3 * (pos.y - P.Y);
        var cedar = Workshop.Parts["cedar"];
        P.Bag.AddRange([cedar.Create(g), cedar.Create(g)]);
        Key(Keys.B); Key(toward); Select("杉の階段");
        MiningChecks.Check(g.At(pos.x, pos.y).Down && g.At(pos.x, pos.y, -1).Up, "掘った穴に階段を設置");
        Key(toward);
        Key(Keys.PageDown);
        MiningChecks.Check(P.Z == -1 && Here.Up && Here.Mine, "竪穴の掘削・下降");
        Key(Keys.D1); Key(Keys.Tab);
        MiningChecks.Check(rows.Count == Mining.Minerals.Count(), "地質図鑑の切り替え");
        Key(Keys.Tab); Key(Keys.Escape); Key(Keys.D);
        if (preview)
        {
            var grid = new Grid();
            Draw(grid);
            using var display = new Display(10);
            display.Render(grid);
            display.Image.Save(Path.Combine(folder, "Mining.png"), System.Drawing.Imaging.ImageFormat.Png);
        }
        int count = P.Bag.Count(Mining.IsOre);
        Key(Keys.Right);
        MiningChecks.Check(page == Page.Play && P.Bag.Count(Mining.IsOre) > count, "鉱石を掘る操作");
        Key(Keys.V);
        MiningChecks.Check(page == Page.Floors && Stairs(P.Z).Any(s => s.Dz == 1), "坑道の階層図");
        Key(Keys.Escape); Key(Keys.U);
        MiningChecks.Check(P.Z == 0 && Here.Down, "坑道からの帰還");
    }
}
