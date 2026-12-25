namespace Resanagia;

internal static class WorldChecks
{
    static void Survey(Game g, Action<bool, string> check)
    {
        uint rng = g.State;
        check(g.Formulas.Any(p => !p.Spell && !p.Offensive && p.Effects.Any(d => d.Effect == Essence.Regrow) &&
            g.Formulas.Any(s => s.Spell && s.Parent == p.Id && s.Effects.Any(d => d.Effect == Essence.Regrow && d.Chance == 100))), "欠損再生薬と派生呪文");
        check(Game.W == 100_000 && Game.H == 100_000 && Game.Index(99999, 99999, 0) == 9_999_999_999L, "地表の範囲");
        check(Game.Index(99999, 99999, -1) == -1 && Game.Index(0, 0, 1) == 10_000_000_000L, "階層の索引");
        // Count settlements including ruins from all 500 years, then bound
        // the persistent wilderness cells (ravines, passages and exits) separately.
        int lots = g.Sites.Sum(s => (2 * s.RadiusX + 1) * (2 * s.RadiusY + 1));
        int wild = g.Surface.Values.Count(t => t.SiteId == 0);
        check(g.Surface.Count - wild <= lots && wild < 5_000 && g.Surface.Count < 100_000,
            $"地表タイルの過剰生成 / 集落と建造物 {g.Surface.Count - wild}/{lots}、野外 {wild}");
        check(g.Islands.Count >= 2 && g.Sites.Any(s => s.IsTown && WorldGen.Landmass(g, s.X, s.Y) > 0), "離島の集落");
        check(g.Sites.Where(s => s.Kind == SiteKind.Lair).All(s => WorldGen.IsMainland(g, s.X, s.Y)), "竜の住処は本島内");
        foreach (var island in g.Islands)
        {
            int x = island.X - Game.W / 2, y = island.Y - Game.H / 2;
            double ratio = 39_500 / Math.Sqrt((double)x * x + (double)y * y);
            check(WorldGen.Landmass(g, island.X, island.Y) > 0 &&
                WorldGen.Natural(g, Game.W / 2 + (int)(x * ratio), Game.H / 2 + (int)(y * ratio)).Terrain == Terrain.Sea, "離島を隔てる海峡");
        }
        for (int i = 0; i < Game.W; i += 997)
            check(WorldGen.Landmass(g, i, 0) < 0 && WorldGen.Landmass(g, i, Game.H - 1) < 0 &&
                WorldGen.Landmass(g, 0, i) < 0 && WorldGen.Landmass(g, Game.W - 1, i) < 0, "世界の四縁");
        var biomes = new HashSet<Biome>();
        for (int x = 1500; x < Game.W; x += 3000)
            for (int y = 1500; y < Game.H; y += 3000)
                biomes.Add(WorldGen.Natural(g, x, y).Biome);
        // A rare variant may be absent from this coarse grid. All climate
        // zones and the ocean still have to occur on every generated map.
        check(biomes.Select(b => BiomeData.Of(b).Zone).Distinct().Count() == 10, "気候区分");
        check(g.At(0, 0).Depth == 100 && g.Inside(0, 0, -100) && !g.Inside(0, 0, -101), "外洋の深さ");
        check(!WorldGen.CanFound(g, 0, 0) && !WorldGen.CanFound(g, 400, 400), "海上の開拓禁止");
        var home = g.Sites[0];
        check(g.At(home.X + 110, home.Y) is { Terrain: Terrain.Bridge, BridgeMaterial: not null, Aquatic: false, Depth: 5 }, "川の橋");
        check(WorldGen.RiverCrosses(g, home.X + 100, home.Y, 100), "縮図に残る川");
        var depths = new HashSet<int>();
        for (int x = home.X + 75; x < home.X + 145; x++)
        {
            int y = home.Y + 2;
            if (g.At(x, y) is not { Aquatic: true } t) continue;
            depths.Add(t.Depth);
            check(g.Inside(x, y, -t.Depth) && !g.Inside(x, y, -t.Depth - 1) &&
                g.At(x, y, -t.Depth).Terrain == Terrain.Water && !WorldGen.CanFound(g, x, y), "川床の深さ");
        }
        check(depths.SetEquals([1, 2, 3, 4, 5]), "水深の変化");
        check(rng == g.State, "視界に依存する乱数消費");
    }

    // Flood only the footprint of a settlement. A worldwide tile-by-tile
    // flood would cross open sea and require ten billion visited flags.
    static bool Accessible(Game g, Site s)
    {
        var visited = new HashSet<(int, int)> { (s.X, s.Y) };
        Queue<(int x, int y)> q = new();
        q.Enqueue((s.X, s.Y));
        bool outside = false;
        void Visit(int x, int y)
        {
            var t = g.At(x, y);
            if (!t.Walkable || t.Aquatic || t.Terrain == Terrain.Lava) return;
            if (t.SiteId != s.Id) { outside = true; return; }
            if (visited.Add((x, y))) q.Enqueue((x, y));
        }
        while (q.TryDequeue(out var p))
        {
            Visit(p.x - 1, p.y); Visit(p.x + 1, p.y); Visit(p.x, p.y - 1); Visit(p.x, p.y + 1);
        }
        return outside && g.Cells(s, 0).All(c => !c.Tile.Aquatic &&
            (c.Tile.Facility == Facility.None || visited.Contains((c.X, c.Y))));
    }

    public static void Run(int count)
    {
        if (StructureCatalog.Count < 1000 || Enumerable.Range(0, StructureCatalog.Count)
            .Select(i => StructureCatalog.At(i).Title).Distinct().Count() != StructureCatalog.Count)
            throw new InvalidOperationException("構造物の不足または重複");
        var capitals = new HashSet<string>();
        var towers = new HashSet<string>();
        for (int seed = 1; seed <= count; seed++)
        {
            void Check(bool condition, string message)
            {
                if (!condition) throw new InvalidOperationException($"World {seed} — {message}");
            }
            Game g = new() { Seed = seed };
            WorldGen.Generate(g);
            var home = g.Sites[0];
            Check(g.Year == 501 && home.IsTown && home.Kind == SiteKind.Town && g.At(home.X, home.Y).Biome == Biome.Grass, "開始地点");
            Check(g.Sites.Count(s => s.Kind == SiteKind.Lair) == 1, "竜の住処");
            Check(g.Sites.Count(s => s.Kind == SiteKind.Tower && s.Wizard && s.Project == Project.Tower) == 1, "魔術師の塔");
            Check(g.Sites.Any(s => s.Kind == SiteKind.Tribe && s.Tribute != "") && g.Sites.Any(s => s.Kind == SiteKind.Slum), "集落の多様性");
            Survey(g, Check);
            Check(g.History.Select(h => h.Year).SequenceEqual(g.History.Select(h => h.Year).Order()), "年代順");

            // A plan and a date must both refer to the same physical site.
            var landmarks = g.Sites.Where(s => !s.IsTown && s.Kind != SiteKind.Ruin).ToList();
            Check(landmarks.Count == StructureCatalog.Quota && landmarks.DistinctBy(s => s.Type).Count() == landmarks.Count,
                "建造物の件数と種類");
            foreach (var s in landmarks)
            {
                Check(s.Founded is >= 1 and <= 500 && s.Origin.Length > 0 &&
                      g.History.Any(e => e.SiteId == s.Id && e.Year == s.Founded && e.Text.Contains(s.Name) && e.Text.Contains(s.Origin)), "史実の対応 " + s.Name);
                if (s.NationId != 0)
                {
                    var nation = g.Nations.Single(n => n.Id == s.NationId);
                    Check(nation.Founded <= s.Founded && (nation.Ruined == 0 || nation.Ruined >= s.Founded), "年代と国の存続");
                }
                var entry = g.At(s.X, s.Y);
                Check(s.Kind == SiteKind.Tower ? entry.Up && s.MaxZ >= 2 : entry.Down && s.MinZ <= -2, "階段の接続 " + s.Name);
            }
            Check(landmarks.Select(s => s.Founded).Distinct().Count() > 30, "年代の分布");
            string Footprint(Site site) => string.Join("|", g.Cells(site, 0).Select(c => $"{c.X - site.X},{c.Y - site.Y}:{c.Tile.Terrain}"));
            capitals.Add(Footprint(home));
            towers.Add(Footprint(landmarks.Single(s => s.Project == Project.Tower)));
            foreach (var site in g.Sites)
                Check(Accessible(g, site), "入口と施設の経路 " + site.Name);
            Society.Generate(g);
            var relics = g.Ground.Where(i => i.Rarity == Rarity.Unique).ToList();
            Check(relics.Count == 13 && relics.DistinctBy(i => i.Name).Count() == 13, "初期の唯一品");
            foreach (var relic in relics)
            {
                var entry = g.History.Single(e => e.ItemId == relic.Id);
                var origin = g.Site(entry.SiteId)!;
                Check(entry.Year == relic.Year && relic.Year == origin.Founded && relic.Origin.Length > 0 &&
                    entry.Text.Contains(relic.Origin) && origin.EndZ == relic.Z &&
                    g.At(relic.X, relic.Y, relic.Z).SiteId == origin.Id, "唯一品の製作記録と現物");
            }
            var sets = new HashSet<string>();
            foreach (var town in g.Sites.Where(s => s.IsTown))
            {
                var residents = g.Actors.Where(a => a.Alive && a.SiteId == town.Id).ToList();
                var facilities = g.Cells(town, 0).Select(c => c.Tile.Facility).Where(f => f != Facility.None).ToHashSet();
                sets.Add(string.Join(",", facilities.Order()));
                Check(facilities.Contains(Facility.Home) && facilities.Contains(Facility.Barracks) && facilities.Contains(Facility.Market), "生活拠点 " + town.Name);
                if (town == home) Check(Enum.GetValues<Facility>().Skip(1).All(facilities.Contains), "最初の街");
                Check(facilities.SetEquals(residents.Select(a => a.Facility)), "建物と住民 " + town.Name);
                Check(facilities.Contains(Facility.Tavern) == residents.Any(a => a.Role == Role.Recruit), "酒場の仲間");
                Check(residents.Count(a => a.Informant) == (facilities.Contains(Facility.Tavern) ? 1 : 0), "酒場ごとに一人の情報屋");
                var doors = g.Cells(town, 0).Where(c => c.Tile.Terrain == Terrain.Door).ToList();
                foreach (var f in facilities)
                    Check(doors.Any(d => new[] { (0, 1), (0, -1), (1, 0), (-1, 0) }.Any(delta =>
                        g.At(d.X + delta.Item1, d.Y + delta.Item2).Facility == f)), "案内板のある入口 " + town.Name + " " + f);
            }
            Check(sets.Count >= 2, "各地の施設構成に変化がない");
            if (seed <= 3) { Sim.Spawn(g); Society.SeedRumors(g); }
            var recruit = g.Actors.First(a => a.Role == Role.Recruit);
            recruit.Companion = true;
            int free = Enumerable.Range(45, 700).FirstOrDefault(d => WorldGen.CanFound(g, home.X - d, home.Y));
            Check(free > 0, "開拓可能な場所");
            g.Player.X = home.X - free;
            g.Player.Y = home.Y;
            Check(WorldGen.Found(g, recruit) && !recruit.Companion, "開拓と定住");
            var village = g.Sites.Last();
            Check(village.PlayerFounded && village.Id == recruit.SiteId, "開拓村の所属");
            int countBeforeWar = g.Sites.Count;
            Check(WorldGen.War(g, village, home) && !WorldGen.War(g, village, home), "宣戦と重複防止");
            Check(g.Sites.Count == countBeforeWar + 1 && g.Sites[^1] is { Kind: SiteKind.Fort, Founded: 501 } &&
                g.Sites[^1].NationId == village.NationId && g.Sites[^1].Origin.Contains("戦争"), "開戦からの築城");
            var fort = g.Sites[^1];
            Check(g.Actors.Any(a => a.SiteId == fort.Id && a.Z < 0), "新しい砦に敵がいない");
            if (seed <= 3) Check(g.Rumors.Any(r => r.SiteId == fort.Id && r.EventYear == 501), "築城の噂");
            Check(JusticeChecks.Sack(g, village) && !village.IsTown && village.Ruined == 501, "滅亡");
            Check(g.Sites.Count == countBeforeWar + 2 && g.Sites[^1].Origin.Contains(village.Name), "滅亡からの慰霊施設");
            Check(fort.Description.Contains("放棄"), "滅亡と守備隊の撤退");
            for (int i = 0; i < 2; i++) WorldGen.AdvanceYear(g);
            // Include the new fortress, memorial and any sites from the next two years.
            LevelChecks.Layout(g);
            Check(g.Year == 503 && g.Sites.Any(s => s.IsTown && g.At(s.X, s.Y).Walkable), "世代交代後の開始地点");
            foreach (var n in g.Nations)
            {
                Check((n.Ruined == 0) == g.Sites.Any(s => s.IsTown && s.NationId == n.Id), "領土と国家の整合");
                Check(n.Wars.All(id => g.Nations.Any(other => other.Id == id && other.Ruined == 0 && other.Wars.Contains(n.Id))), "交戦国");
            }
        }
        if (count >= 2 && (capitals.Count < 2 || towers.Count < 2)) throw new InvalidOperationException("建物が固定されています。");
    }
}


