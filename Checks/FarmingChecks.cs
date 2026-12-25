namespace Resanagia;

internal static class FarmingChecks
{
    const int X = 50008, Y = 50008;

    internal static void Check(bool ok, string message)
    {
        if (!ok) throw new InvalidOperationException("栽培 / " + message);
    }

    static Game Field()
    {
        var g = new Game { Seed = 129, Year = 501, Minute = 480 };
        g.Player.Id = g.Id();
        g.Player.X = X; g.Player.Y = Y;
        g.Sites.Add(new Site { Id = g.Id(), X = X + 100, Y = Y, Kind = SiteKind.Village });
        Flora.Generate(g);
        return g;
    }

    static void Bed(Game g, string id, int dx = 0, int dy = 0)
    {
        var plant = g.Plants.Single(p => p.Id == id);
        long key = Game.Index(X + dx, Y + dy, 0);
        g.Surface[key] = new() { Terrain = Terrain.Ground, Biome = plant.Biomes[0] };
        g.Plots[key] = new(X + dx, Y + dy, id, 0, 0, plant.Days * 24, plant.Yield, false, false);
    }

    public static void Run()
    {
        Lifecycle();
        Hazards();
        Competition();
        WildDispersal();
        Dispersal();
    }

    static void Lifecycle()
    {
        var g = Field();
        var p = g.Player;
        long key = Game.Index(X, Y, 0);
        g.Surface[key] = new Tile { Terrain = Terrain.Ground };
        g.Regrows[key] = Farming.Day;
        var seed = Flora.Seed(g, g.Plants.Single(s => s.Id == "healleaf"));
        p.Bag.Add(seed);
        seed.ShopId = 845;
        Check(!Farming.Sow(g, seed, X, Y) && p.Bag.Contains(seed), "未払いの種");
        seed.ShopId = 0;
        var hot = Flora.Seed(g, g.Plants.Single(s => s.Id == "firemoss"));
        p.Bag.Add(hot);
        Check(!Farming.Sow(g, hot, X, Y) && !Farming.Sow(g, seed, X + 2, Y), "気候と手の届く距離");
        Check(Farming.Sow(g, seed, X, Y) && !Farming.Sow(g, seed, X, Y) && !p.Bag.Contains(seed), "種を一度だけ消費");
        var crop = Farming.At(g, X, Y, 0)!.Value;
        Check(crop.Plot?.Ready == Farming.Day && !Farming.Reap(g, crop) && !Farming.Water(g, crop), "未熟・水源なし");
        var flask = Workshop.Parts["water"].Create(g);
        p.Bag.Add(flask);
        Check(Farming.Water(g, crop) && !Farming.Water(g, crop) && !p.Bag.Contains(flask), "蒸留水で一度だけ水やり");
        var watered = Farming.At(g, X, Y, 0)!.Value;
        Check(watered.Ready == Farming.Day * 3 / 4 && Farming.Tend(g) && !Farming.Tend(g), "水やりの短縮と手入れ");
        p.X += 1000;
        g.Turn = watered.Ready;
        var ripe = Farming.At(g, X, Y, 0)!.Value;
        Check(ripe.Mature(g) && !Farming.Reap(g, ripe), "遠方で成熟");
        p.X = X;
        p.Z = 1;
        Check(Farming.At(g, X, Y, 1) == null && !Farming.Reap(g, ripe), "別の階から収穫できない");
        p.Z = 0;
        for (int i = 0; i < Inventory.Limit - 2; ++i) p.Bag.Add(ItemDefinitions.Supply(g, "box"));
        int next = g.NextId;
        Check(!Farming.Reap(g, ripe) && g.NextId == next && g.Plots.ContainsKey(key), "必要な空きがなければ収穫を保留");
        p.Bag.Clear();
        Check(Farming.Reap(g, ripe) && !Farming.Reap(g, ripe) && !g.Plots.ContainsKey(key) &&
            p.Bag.Count(i => i.Kind == Kind.Seed) == 2 && p.Bag.Count(i => i.Kind == Kind.Food) == 2 &&
            p.Bag.All(i => i.PlantId == "healleaf") && p.Bag.DistinctBy(i => i.Id).Count() == 4, "収穫と採種");
        Check(SkillDefinitions.Action(Talent.農業).Practiced(p), "栽培経験");
        var species = g.Plants.Single(f => f.Id == "wheat");
        Check(Farming.GrowthHours(species, 99) < Farming.GrowthHours(species, 1) &&
            Farming.Yield(species, 99) > Farming.Yield(species, 1), "農業技能補正");
        Check(Farming.Forecast(g, species with { MinTemp = 18 }, X, Y, g.Turn, 24, false) > g.Turn + Farming.Day,
            "夜の冷え込みで生育停止");
        p.Bag.Clear();
        uint state = g.State;
        var wild = g.GardenSectors.Values.Single().Select(k => Farming.At(g, (int)(k % Game.W), (int)(k / Game.W), 0))
            .OfType<Farming.Stand>().First(s => !s.Dangerous);
        (p.X, p.Y) = (wild.X, wild.Y);
        Check(Farming.At(g, p.X, p.Y, 0) == wild && g.State == state, "自生地の再現性");
        Check(Farming.Reap(g, wild) && !Farming.Reap(g, wild) && p.Bag.Count == 2 &&
            p.Bag.Single(i => i.Kind == Kind.Seed).PlantId == wild.Species.Id, "自生種の採取と再生待ち");
    }

    static void Hazards()
    {
        var g = Field();
        Bed(g, "nettles", 1);
        Check(Sim.Move(g, 1, 0) && g.Player.Dizziness > 0, "触れると激痛");
        g = Field();
        Bed(g, "deathcap", 1);
        var other = new Actor { X = X, Y = Y, Z = -1 };
        for (int i = 1; i <= 72; ++i)
        {
            g.Turn = 12 * i;
            Farming.EmitSpores(g, g.Player);
            Farming.EmitSpores(g, other);
            if (g.Player.Poison > 0) break;
        }
        Check(g.Player.Poison >= 22 && other.Poison == 0, "危険な胞子・高さを区別");
    }

    static void Competition()
    {
        var g = Field();
        Bed(g, "mint");
        Bed(g, "healleaf", 1);
        long field = Game.Index(X + 1, Y, 0);
        g.Player.X = X + 1;
        Check(Farming.Tend(g), "保護");
        g.Player.X += 200;
        g.Day = 2; g.Turn = 2L * Farming.Day;
        Farming.SpreadDay(g);
        Check(g.Plots.ContainsKey(field), "遠隔地でも侵食を防げる");
        g.Day = 3; g.Turn += Farming.Day;
        Farming.SpreadDay(g);
        Check(!g.Plots.ContainsKey(field) && g.Colonies[field].PlantId == "mint" &&
            g.PlantChanges.Any(c => c.Text.Contains("侵食")), "放任した畑に地下茎が侵食");
        g.Player.X = X;
        var seedling = Farming.At(g, X + 1, Y, 0)!.Value;
        Check(!seedling.Mature(g) && Farming.Weed(g, seedling) && Farming.At(g, X + 1, Y, 0) == null, "若芽を除去");
        g.Day++; g.Turn += Farming.Day;
        Farming.SpreadDay(g);
        Check(!g.Colonies.ContainsKey(field), "草取り後の侵食防止");

        Farming.Observe(g);
        var store = new Store(Path.Combine(Path.GetTempPath(), $"resanagia-garden-{Guid.NewGuid():N}.lor"));
        try
        {
            store.Save(g);
            var restored = store.Load();
            Check(restored.Plots.SequenceEqual(g.Plots) && restored.Colonies.SequenceEqual(g.Colonies) &&
                restored.GardenSectors.Count == g.GardenSectors.Count && restored.PlantChanges.SequenceEqual(g.PlantChanges),
                "栽培・繁殖・保護の復元");
            restored.Turn += 240L * Farming.Day;
            Farming.CatchUp(restored);
            Check(restored.Colonies.Values.GroupBy(c => (c.X >> 4, c.Y >> 4)).All(group => group.Count() <= Farming.SectorLimit) &&
                restored.PlantChanges.Count <= 24 && restored.LastSpread > g.LastSpread, "世代交代と区画あたりの上限");
        }
        finally { File.Delete(store.FilePath); File.Delete(store.FilePath + ".tmp"); }
    }

    static void WildDispersal()
    {
        var g = Field();
        g.Plants = [g.Plants.Single(p => p.Id == "mint")];
        for (int x = X & ~15; x <= (X | 15); x++)
            for (int y = Y & ~15; y <= (Y | 15); y++)
                g.Surface[Game.Index(x, y, 0)] = new() { Terrain = Terrain.Grass, Biome = Biome.Grass };
        Farming.Observe(g);
        var sources = g.GardenSectors.Values.Single();
        g.Player.X += 500;
        g.Day = 1; g.Turn = Farming.Day;
        Farming.SpreadDay(g);
        Check(g.Plots.Count == 0 && g.Colonies.Count > 0 &&
            g.Colonies.Values.All(c => sources.Contains(Game.Index(c.FromX, c.FromY, 0)) && c.Ready > g.Turn),
            "訪れた自生地から離れても野生株が繁殖する");
    }

    static void Dispersal()
    {
        foreach (var mode in Enum.GetValues<Spread>().Where(m => m != Spread.Runner))
        {
            var g = Field();
            var id = mode switch { Spread.Wind => "dandelion", Spread.Water => "rainrice", Spread.Spore => "puffcap", _ => "healleaf" };
            var plant = g.Plants.Single(p => p.Id == id) with { Spread = mode, Vigor = 10 };
            g.Plants = [plant];
            for (int dy = -24; dy <= 24; ++dy)
                for (int dx = -24; dx <= 24; ++dx)
                    g.Surface[Game.Index(X + dx, Y + dy, 0)] = new() { Terrain = Terrain.Ground, Biome = mode == Spread.Spore ? Biome.Forest : Biome.Grass };
            Bed(g, plant.Id);
            if (mode is Spread.Water or Spread.Animal)
            {
                for (int i = 1; i <= 3; ++i)
                {
                    g.Day++; g.Turn += Farming.Day;
                    Farming.SpreadDay(g);
                }
                Check(g.Colonies.Count == 0, "散布の条件 " + mode);
                if (mode == Spread.Water)
                    for (int y = -8; y <= 8; y++) g.Surface[Game.Index(X + 1, Y + y, 0)].Terrain = Terrain.Water;
                else
                    g.Actors.Add(new() { Id = g.Id(), Role = Role.Animal, X = X + 1, Y = Y + 1 });
            }
            for (int i = 0; i < 20 && g.Colonies.Count == 0; ++i)
            {
                g.Day++; g.Turn += Farming.Day;
                Farming.SpreadDay(g);
            }
            Check(g.Colonies.Count > 0, "繁殖 " + mode);
            foreach (var c in g.Colonies.Values)
            {
                int distance = Math.Max(Math.Abs(c.X - X), Math.Abs(c.Y - Y));
                Check(distance > 0 && distance <= plant.Range && (mode != Spread.Wind || distance >= 12), "拡散距離 " + mode);
                Check(mode != Spread.Animal || g.Actors[0].Distance(c.X, c.Y) == 0, "動物の現在地へ種が移る");
                Check(mode != Spread.Water || Math.Abs(c.X - X - 1) <= 1, "水流沿い");
            }
        }
    }
}

internal sealed partial class Adventure
{
    internal void CheckFarming(string folder, bool preview)
    {
        g = store.Load(); active = true; page = Page.Play;
        void Pick(string prefix, bool confirm = true)
        {
            int index = rows.FindIndex(r => r.Name.StartsWith(prefix, StringComparison.Ordinal));
            FarmingChecks.Check(index >= 0, $"{title} に {prefix} がない。");
            Key(Keys.Home);
            for (int i = 0; i < index; ++i) Key(Keys.Down);
            if (confirm) Key(Keys.Enter);
        }
        var town = g.Sites[0];
        var market = g.Actors.First(a => a.SiteId == town.Id && a.Facility == Facility.Market && Markets.Fixed(a));
        var shelf = market.Shop!;
        (P.X, P.Y, P.Z) = (shelf.X, shelf.Y, shelf.Z);
        foreach (string id in new[] { "wheat", "healleaf", "puffcap" })
            FarmingChecks.Check(Markets.Stock(g, market).Any(i => i.Kind == Kind.Seed && i.PlantId == id), "市場の基本種 " + id);
        Key(Keys.G); Pick("取る  癒し葉の種");
        Key(Keys.T);
        if (title == "話しかける相手") Pick(market.Name);
        Pick("代金を支払う");
        var tile = g.Cells(town, 0).First(c => c.Tile.Terrain is Terrain.Grass or Terrain.Ground &&
            c.Tile.Biome == Biome.Grass && Farming.At(g, c.X, c.Y, 0) == null && g.Occupant(c.X, c.Y, 0) == null);
        (P.X, P.Y) = (tile.X, tile.Y);
        Key(Keys.Shift | Keys.F); Pick("栽培・採取"); Pick("耕して種をまく"); Pick("癒し葉の種"); Pick("現在地");
        FarmingChecks.Check(g.Plots.Count == 1, "市場から種まきまでの操作");
        Key(Keys.Shift | Keys.F); Pick("栽培・採取"); Pick("水やり");
        var bed = g.Plots.Values.Single();
        FarmingChecks.Check(bed.Watered && bed.Ready > g.Turn, "水やりの操作");
        Key(Keys.Shift | Keys.F); Pick("栽培・採取"); Pick("栽培中", false);
        if (preview)
        {
            var grid = new Grid();
            Draw(grid);
            using var display = new Display(10);
            display.Render(grid);
            display.Image.Save(Path.Combine(folder, "Farming.png"), System.Drawing.Imaging.ImageFormat.Png);
        }
        Key(Keys.Escape); Key(Keys.Escape);
        g.Turn = bed.Ready;
        Key(Keys.Shift | Keys.F); Pick("栽培・採取"); Pick("収穫");
        FarmingChecks.Check(page == Page.Play && P.Bag.Count(i => i.PlantId == "healleaf" && i.Kind == Kind.Seed) == 2 &&
            P.Bag.Count(i => i.PlantId == "healleaf" && i.Kind == Kind.Food) >= 2, "収穫と採種の操作");
    }
}
