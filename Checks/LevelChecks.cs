using System.Drawing.Imaging;

namespace Resanagia;

internal static class LevelChecks
{
    public static string Layout(Game g)
    {
        int floors = 0, links = 0, shafts = 0;
        int deepLava = 0;
        if (!g.Sites.Any(s => s.Project == Project.Labyrinth && s.MinZ == -50) ||
            g.Sites.Any(s => s.MinZ < -50 || s.Kind == SiteKind.Dungeon && s.MinZ > -3))
            throw new InvalidOperationException($"種 {g.Seed} ダンジョンの深さは3～50階");
        if (!g.Sites.Any(s => s.MaxZ == Game.MaxZ) || g.Sites.Any(s => s.MaxZ > Game.MaxZ))
            throw new InvalidOperationException("天文台とワールドの高さ");
        var stairs = new HashSet<(int, int, int)>();
        var blocked = g.Actors.Where(a => a.Z != 0 && a.Role is Role.Captive or Role.Merchant)
            .Select(a => (a.X, a.Y, a.Z)).ToHashSet();
        foreach (var site in g.Sites.Where(s => s.EndZ != 0))
        {
            void Check(bool ok, string message)
            {
                if (!ok) throw new InvalidOperationException($"種 {g.Seed} {site.Name} {message}");
            }
            int dz = Math.Sign(site.EndZ);
            int sx = site.X, sy = site.Y;
            int before = shafts;
            for (int z = 0; z != site.EndZ + dz; z += dz)
            {
                var cells = g.Cells(site, z).ToList();
                Check(cells.Any(c => c.Tile is { Pillar: not null, Walkable: true, Up: false, Down: false }),
                    $"Z={z}に通行可能な柱がない");
                if (g.Seed == 1 && z < site.MaxZ)
                    Check(cells.All(c => Stability.Distance(g, c.X, c.Y, z) < Stability.Radius), $"Z={z}の支えが不足");
                if (z < 0)
                {
                    int lava = cells.Count(c => c.Tile.Terrain == Terrain.Lava);
                    if (z >= -30) Check(lava == 0, "浅層に溶岩");
                    else deepLava += lava;
                    if (z == site.MinZ)
                        Check(cells.All(c => !c.Tile.Down && !c.Tile.Open && !g.Inside(c.X, c.Y, z - 1)), "最深階より下への通路");
                }
                foreach (var (x, y, t) in cells.Where(c => c.Tile.Open))
                {
                    int bottom = z - g.DropDepth(x, y, z);
                    var landing = g.At(x, y, bottom);
                    Check(bottom >= site.MinZ && landing.SiteId == site.Id && landing.Walkable && landing.Terrain != Terrain.Lava, "落下先");
                    if (z - bottom >= 2) shafts++;
                }
                if (z != 0)
                {
                    floors++;
                    var entrance = g.At(sx, sy, z);
                    Check(dz > 0 ? entrance.Down : entrance.Up, "帰り階段");
                    var visited = new HashSet<(int, int)>();
                    var q = new Queue<(int, int)>();
                    q.Enqueue((sx, sy)); visited.Add((sx, sy));
                    while (q.TryDequeue(out var p))
                        foreach (var d in new[] { (-1, 0), (0, 1), (1, 0), (0, -1) })
                        {
                            int x = p.Item1 + d.Item1, y = p.Item2 + d.Item2;
                            var t = g.At(x, y, z);
                            if (!t.Walkable || t.Terrain == Terrain.Lava || blocked.Contains((x, y, z)) || !visited.Add((x, y))) continue;
                            q.Enqueue((x, y));
                        }
                    Check(cells.All(c => !c.Tile.Walkable || c.Tile.Terrain == Terrain.Lava || blocked.Contains((c.X, c.Y, z)) || visited.Contains((c.X, c.Y))),
                        $"Z={z}で床が孤立");
                }
                if (z == site.EndZ) break;
                var dest = cells.Single(c => dz > 0 ? c.Tile.Up : c.Tile.Down);
                sx = dest.X; sy = dest.Y;
                Check(stairs.Add((sx, sy, z)), "階段の重複");
                links++;
            }
            if (site.MaxZ >= 2 || site.MinZ <= -3) Check(shafts > before, "縦穴");
        }
        if (g.Ravines.Count == 0 || g.Ravines.Any(r => !g.At(r.X, r.Y).Open ||
            !g.At(r.X, r.Y, -1).Walkable || !g.At(r.X - 3, r.Y, -1).Up || !g.At(r.X + 3, r.Y, -1).Up))
            throw new InvalidOperationException("渓谷の階段");
        if (deepLava == 0) throw new InvalidOperationException($"種 {g.Seed} 深層の溶岩がない");
        return $"{floors} floors, {links} stair pairs, {shafts} multi-level drops, {g.Ravines.Count} ravines, deepest dungeon B50, tower Z+100";
    }
}

internal sealed partial class Adventure
{
    internal static void CheckFloors(Store file, string folder, bool preview, List<string> report)
    {
        Adventure a = new(file);
        a.Key(Keys.Enter);
        Adventure journey = new(file);
        journey.Key(Keys.Enter);
        Game world = a.g;
        report.Add("PASS " + LevelChecks.Layout(world));
        var tower = world.Sites.Single(s => s.Kind == SiteKind.Tower && s.Project == Project.Tower);
        var hero = a.P;
        var canvas = new Grid();
        void Assert(bool ok, string why)
        {
            if (!ok) throw new InvalidOperationException($"{why} at ({hero.X},{hero.Y},{hero.Z})");
        }
        void Frame(string title)
        {
            a.Draw(canvas);
            if (!preview) return;
            using var d = new Display(10);
            d.Render(canvas);
            d.Image.Save(Path.Combine(folder, title + ".png"), ImageFormat.Png);
        }
        void RecoverAfterFall()
        {
            if (!hero.Unconscious) return;
            int x = hero.X, y = hero.Y, z = hero.Z;
            for (int i = 0; i < 30 && hero.Alive && hero.Unconscious; i++) a.Key(Keys.Space);
            Assert(hero.Alive && !hero.Unconscious && hero.VitalHp >= hero.WakeHp &&
                hero.Distance(x, y, z) == 0, "落下後はその場で全体HPの回復を待つ");
        }
        void WalkNear(int tx, int ty, bool adjacent)
        {
            var path = new Queue<(int X, int Y)>();
            var parent = new Dictionary<(int X, int Y), (int X, int Y)>();
            path.Enqueue((hero.X, hero.Y));
            (int X, int Y) end = default;
            while (path.TryDequeue(out var p))
            {
                if (Math.Max(Math.Abs(p.X - tx), Math.Abs(p.Y - ty)) <= (adjacent ? 1 : 0)) { end = p; break; }
                foreach (var (dx, dy) in new[] { (-1, 0), (0, 1), (1, 0), (0, -1) })
                {
                    int x = p.X + dx, y = p.Y + dy;
                    if (!world.At(x, y, hero.Z).Walkable || world.Occupant(x, y, hero.Z) != null ||
                        !parent.TryAdd((x, y), p)) continue;
                    path.Enqueue((x, y));
                }
            }
            Assert(end != default, "塔の内部経路");
            var steps = new Stack<(int X, int Y)>();
            while (end != (hero.X, hero.Y)) { steps.Push(end); end = parent[end]; }
            foreach (var c in steps)
            {
                a.Key(Keys.NumPad5 + c.X - hero.X - 3 * (c.Y - hero.Y));
                Assert(hero.Distance(c.X, c.Y) == 0, "塔の移動");
                a.Draw(canvas);
            }
        }
        // Fixture starts at the tower entrance. Move only through the input handler thereafter.
        hero.X = tower.X; hero.Y = tower.Y;
        long turn = world.Turn;
        a.Key(Keys.PageDown);
        Assert(hero.Z == 0 && world.Turn == turn, "無効な階段");
        a.Draw(canvas);
        for (int z = 1; z <= tower.MaxZ; z++)
        {
            if (z == 1) a.Key(Keys.Oemcomma, true); else a.Key(Keys.PageUp);
            Assert(hero.Z == z && a.Here.Down, "上り階段");
            a.Draw(canvas);
            if (z == tower.MaxZ) break;
            var exit = world.Cells(tower, z).Single(c => c.Tile.Up);
            WalkNear(exit.X, exit.Y, false);
        }
        var mage = world.Actors.Single(n => n.SiteId == tower.Id && n.Role == Role.Merchant);
        WalkNear(mage.X, mage.Y, true);
        Assert(a.Visible(1).Contains(mage), "最上階の魔術師");
        Frame("Tower");
        a.Key(Keys.V);
        Assert(a.page == Page.Floors, "階層図");
        a.Key(Keys.Down); Frame("Floors");
        Assert(a.diagramZ == hero.Z - 1, "階層図の閲覧");
        a.Key(Keys.Escape);
        a.Key(Keys.Shift | Keys.S);
        Adventure resumed = new(file);
        resumed.Key(Keys.Enter);
        var saved = resumed.g;
        Assert(saved.Player.Z == tower.EndZ && saved.Levels.Count == world.Levels.Count &&
            saved.Levels.Count(p => p.Value.Seen) == world.Levels.Count(p => p.Value.Seen) &&
            saved.Actors.Single(n => n.Id == mage.Id).Z == mage.Z, "上階のセーブと復帰");
        resumed.Key(Keys.Shift | Keys.H);
        int entry = saved.History.AsEnumerable().Reverse().TakeWhile(e => e.SiteId != tower.Id).Count();
        for (int row = 0; row < entry; row++) resumed.Key(Keys.Down);
        resumed.Key(Keys.Enter);
        Assert(resumed.page == Page.Atlas && resumed.lookX == tower.X && resumed.lookY == tower.Y, "年代記から塔の入口を照合");
        resumed.Key(Keys.Escape);
        resumed.Key(Keys.V);
        resumed.Key(Keys.Enter);
        while (resumed.Walking) resumed.StepRoute();
        Assert(resumed.Here.Down && resumed.P.Z == tower.MaxZ, "階層図から階段へ自動移動");
        resumed.Key(Keys.U);
        Assert(resumed.Here.Up && resumed.P.Z == tower.MaxZ - 1, "帰路で階を移動");
        var shaft = world.Cells(tower, hero.Z).First(c => world.DropDepth(c.X, c.Y, hero.Z) == tower.MaxZ);
        WalkNear(shaft.X, shaft.Y, true);
        int hp = hero.Hp[1];
        var step = Keys.NumPad5 + shaft.X - hero.X - 3 * (shaft.Y - hero.Y);
        a.Key(Keys.X); a.Key(step);
        Assert(a.InspectText().Contains($"落差 {tower.MaxZ}階分"), "落差の観察");
        a.Key(Keys.Escape);
        a.Key(step);
        Assert(hero.Z == 0 && hero.Hp[1] < hp && hero.Distance(shaft.X, shaft.Y) == 0, "吹き抜けを落下");
        RecoverAfterFall();
        var r = world.Ravines.First(r => !world.Actors.Any(n => n.Distance(r.X, r.Y, 0) < 5));
        hero.X = r.X - 3; hero.Y = r.Y;
        a.Draw(canvas);
        Frame("Ravine");
        a.Key(Keys.Right);
        Assert(hero.Z == -1, "崖からの落下");
        RecoverAfterFall();
        a.Key(Keys.Left);
        a.Key(Keys.PageUp);
        Assert(hero.Z == 0 && a.Here.Down, "谷底から帰還");
        report.Add($"PASS tower Z+{tower.MaxZ}, wizard, history to map, stair navigation, save/load, shaft and valley");

        var abyss = world.Sites.Single(s => s.Project == Project.Labyrinth);
        var baseCell = world.Cells(abyss, abyss.MinZ).Single(t => t.Tile.Up);
        (hero.X, hero.Y, hero.Z) = (baseCell.X, baseCell.Y, abyss.MinZ);
        hero.Torch = 100;
        turn = world.Turn;
        a.Key(Keys.PageDown);
        Assert(hero.Z == -50 && world.Turn == turn, "地下50階から下りられない");
        Frame("Deep");
        a.Key(Keys.V);
        a.Key(Keys.PageUp);
        Assert(a.diagramZ == -40, "階層図の十階送り");
        a.Key(Keys.Home); a.Key(Keys.Down);
        Assert(a.diagramZ == -50, "階層図の下端");
        a.Key(Keys.Escape);
        var peak = world.Sites.Single(s => s.Project == Project.Observatory);
        baseCell = world.Cells(peak, 100).Single(t => t.Tile.Down);
        (hero.X, hero.Y, hero.Z) = (baseCell.X, baseCell.Y, 100);
        Frame("Peak");
        Assert(!world.Inside(hero.X, hero.Y, 101) && !world.Inside(hero.X, hero.Y, -101), "上下限");
        // Test actual generated water and terrain memory, away from any special fixture.
        int ry = Game.H / 2 + 2;
        int rx = Enumerable.Range(Game.W / 2 + 70, 80).First(x => world.At(x, ry).Depth == 5);
        (hero.X, hero.Y, hero.Z) = (rx, ry, 0);
        a.Key(Keys.PageDown);
        Assert(hero.Z == -1 && hero.Air < Talents.Breath(hero), "川へ潜水");
        Frame("Swim");
        world.CommitTerrain();
        Assert(world.At(rx, ry, -1).Seen, "水中の探索記録");
        a.Key(Keys.PageUp); a.Key(Keys.Y);
        Assert(hero.Z == 0 && hero.Boat && hero.Air == Talents.Breath(hero), $"川から浮上し乗船（筏 {hero.Boat}、息 {hero.Air}/{Talents.Breath(hero)}、{Sim.VitalStatus(hero)}）");
        Frame("River");
        report.Add("PASS altitude limits, generated river, raft, underwater exploration memory");

        // Sail from the actual mainland coast with the regular movement keys.
        int beach = Game.W / 2;
        while (WorldGen.Landmass(world, beach, Game.H / 2) == 0) beach += 100;
        while (WorldGen.Landmass(world, beach - 1, Game.H / 2) < 0) beach--;
        (hero.X, hero.Y, hero.Z) = (beach - 1, Game.H / 2, 0);
        a.Key(Keys.Right);
        Assert(hero.Z == 0 && a.Here.Terrain == Terrain.Sea, "筏で海へ");
        Frame("Ocean");
        a.Key(Keys.Left);
        Assert(hero.Z == 0 && !a.Here.Aquatic, "海から上陸");

        // Use an unmodified start for the atlas trip; the tower fixture has fallen twice.
        var map = journey.g;
        // The caravan guide has marked one distant landing, without revealing the terrain.
        map.Sites.First(s => s.IsTown && WorldGen.Landmass(map, s.X, s.Y) > 0).Discovered = true;
        journey.Key(Keys.M);
        for (int i = 0; i < map.Sites.Count && WorldGen.Landmass(map, journey.lookX, journey.lookY) == 0; i++) journey.Key(Keys.Tab);
        int island = WorldGen.Landmass(map, journey.lookX, journey.lookY);
        long departure = map.Turn;
        journey.Key(Keys.G);
        Assert(island > 0 && journey.page == Page.List, "離島を選択");
        journey.Key(Keys.Down); journey.Key(Keys.Enter);
        Assert(map.Turn > departure && journey.P.Alive && WorldGen.Landmass(map, journey.P.X, journey.P.Y) == island &&
            map.ChartedAt(journey.P.X, journey.P.Y) && journey.Here.Walkable && !journey.Here.Aquatic, "時間を進めて離島へ");
        report.Add($"PASS 100x100 atlas, mainland coastline, travel to island {island} in {map.Turn - departure} turns");
    }
}
