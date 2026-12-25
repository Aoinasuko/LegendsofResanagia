namespace Resanagia;

internal static class HeritageChecks
{
    public static void Check(bool condition, string detail)
    {
        if (!condition) throw new InvalidOperationException("郷土の家具 / " + detail);
    }

    static void Rooms(Game g, Site town)
    {
        Check(town.Compact ? town.RadiusX is >= 15 and <= 17 && town.RadiusY is >= 13 and <= 14 :
            town.RadiusX is >= 20 and <= 23 && town.RadiusY is >= 16 and <= 18, town.Name + "の広さ");
        var cells = g.Cells(town, 0).ToArray();
        var doors = cells.Where(c => c.Tile.Terrain == Terrain.Door).ToArray();
        var floor = cells.Where(c => c.Tile.Facility != Facility.None).Select(c => (c.X, c.Y)).ToHashSet();
        int rooms = 0;
        HashSet<DecorKind> kinds = [];
        HashSet<int> rulers = [];
        while (floor.Count > 0)
        {
            int area = 0, furniture = 0;
            var todo = new Queue<(int X, int Y)>();
            todo.Enqueue(floor.First());
            while (todo.TryDequeue(out var p))
            {
                var (x, y) = p;
                if (!floor.Remove(p)) continue;
                area++;
                todo.Enqueue((x - 1, y)); todo.Enqueue((x + 1, y));
                todo.Enqueue((x, y - 1)); todo.Enqueue((x, y + 1));
                if (Heritage.At(g, x, y, 0) is not { } d) continue;
                furniture++;
                kinds.Add(d.Kind);
                if (d.National) rulers.Add(d.NationId);
                Check(g.At(x, y) is { Terrain: Terrain.Floor, ShelfId: 0, BoardId: 0 } &&
                    doors.All(c => Math.Max(Math.Abs(c.X - x), Math.Abs(c.Y - y)) > 1) &&
                    Heritage.At(g, x, y, -1) == null, "出入口・陳列・階層 " + town.Name);
                Check(d.National || d.SiteId == town.Id, "地方の意匠が別の町に混入");
            }
            Check(area >= 9 && furniture >= 2 && furniture < area, $"室内 {town.Name} 床{area} 家具{furniture}");
            rooms++;
        }
        Check(rulers.SetEquals(town.Governments.Select(r => r.NationId)), "領主の交代前後の紋 " + town.Name);
        Check(rooms == doors.Length && rooms >= 3 &&
            new[] { DecorKind.絨毯, DecorKind.観葉植物, DecorKind.飾り, DecorKind.食卓 }.All(kinds.Contains), "室数・国と郷土の意匠 " + town.Name);
    }

    public static void Run()
    {
        Game g = new() { Seed = 3127 };
        WorldGen.Generate(g);
        Society.Generate(g);
        var towns = g.Sites.Where(s => s.IsTown).ToArray();
        foreach (var town in towns) Rooms(g, town);
        Check(towns.Select(t => (t.RadiusX, t.RadiusY)).Distinct().Count() >= 3, "街区の変化");
        Check(g.Decor.All(d => d.Glyph is >= '!' and <= '~' && d.Material.Length != 0 &&
            d.Year >= g.Site(d.SiteId)!.Founded && g.History.Any(e => e.DecorId == d.Id && e.SiteId == d.SiteId &&
                e.Year == d.Year && e.Text.Contains(d.Name) && e.Text.Contains(d.Story))), "年代記と現物の一致");
        Check(g.Decor.Any(d => d.Year > g.Site(d.SiteId)!.Founded && g.Interiors.ContainsValue(d.Id)) &&
            g.Nations.All(n => g.Decor.Count(d => d.National && d.NationId == n.Id) == 1), "建国と後代の制作");
        var home = g.Sites[0];
        var recruit = g.Actors.First(a => a.Role == Role.Recruit);
        recruit.Companion = true;
        g.Player.Name = "カルナ";
        g.Player.Y = home.Y;
        g.Player.X = Enumerable.Range(45, 700).Select(d => home.X - d).First(x => WorldGen.CanFound(g, x, home.Y));
        Check(WorldGen.Found(g, recruit), "開拓");
        var village = g.Sites[^1];
        Rooms(g, village);
        Check(g.Decor.Any(d => d.SiteId == village.Id && d.Year == g.Year && d.Story.Contains(g.Player.Name)), "村を開いた人の記録");
        Check(WorldGen.War(g, village, home), "開戦");
        var seat = g.Decor.Last(d => d.SiteId == village.Id && d.Kind == DecorKind.腰掛け);
        Check(seat.Story.Contains("衛兵") && g.Interiors.ContainsValue(seat.Id), "築城をきっかけに家具を作る");
        Check(JusticeChecks.Sack(g, village) && g.Interiors.ContainsValue(seat.Id) &&
            Heritage.Describe(g, seat).Contains("滅びた"), "廃墟に残る家具");
        var path = Path.Combine(Path.GetTempPath(), $"heritage-{Guid.NewGuid():N}.lor");
        try
        {
            var save = new Store(path);
            save.Save(g);
            var copy = save.Load();
            Check(copy.Decor.SequenceEqual(g.Decor) && copy.Interiors.Count == g.Interiors.Count &&
                g.Interiors.All(kv => copy.Interiors.GetValueOrDefault(kv.Key) == kv.Value), "来歴と配置の復元");
            Rooms(copy, copy.Sites[0]);
        }
        finally { File.Delete(path); File.Delete(path + ".tmp"); }
    }
}

internal sealed partial class Adventure
{
    internal void CheckHeritage(string folder, bool preview)
    {
        g = store.Load(); active = true; page = Page.Play;
        var town = g.Sites[0];
        void Frame(string name)
        {
            if (!preview) return;
            var grid = new Grid();
            Draw(grid);
            using var display = new Display(10);
            display.Render(grid);
            display.Image.Save(Path.Combine(folder, name + ".png"), System.Drawing.Imaging.ImageFormat.Png);
        }
        Frame("HeritageTown");
        var sample = g.Cells(town, 0).Where(c => g.Occupant(c.X, c.Y) == null &&
            Heritage.At(g, c.X, c.Y, 0) is { Kind: DecorKind.絨毯 }).MinBy(c => P.Distance(c.X, c.Y));
        (P.X, P.Y, P.Z) = (sample.X, sample.Y, 0);
        var d = Heritage.At(g, P.X, P.Y, 0)!;
        Key(Keys.X);
        HeritageChecks.Check(page == Page.Inspect && InspectText().Contains(d.Name), "家具の記号を調べる");
        Key(Keys.Enter);
        HeritageChecks.Check(rows[0].Name == d.Name && rows[0].Text.Contains(d.Story), "家具から来歴を読む");
        Key(Keys.Escape); Key(Keys.Escape);
        Key(Keys.V);
        HeritageChecks.Check(Doors(town).Count() == g.Cells(town, 0).Count(c => c.Tile.Terrain == Terrain.Door),
            "広い街の案内に全ての建物を掲載");
        Key(Keys.End); Key(Keys.Enter);
        int index = rows.FindIndex(r => r.Name.Contains(d.Name));
        HeritageChecks.Check(title.Contains("郷土の家具") && index >= 0, "街の案内から家具を探す");
        for (int n = 0; n < index; n++) Key(Keys.Down);
        Frame("Heritage");
        Key(Keys.Enter);
        HeritageChecks.Check(page == Page.Play && (g.MarkX, g.MarkY) == (P.X, P.Y), "最寄りの家具に目印を付ける");
        Key(Keys.Shift | Keys.H);
        for (int i = 0; i < 6; ++i) Key(Keys.Tab);
        HeritageChecks.Check(title.Contains("家具の来歴") && rows.Any(r => r.Text.Contains(d.Story)), "歴史閲覧の家具タブ");
    }
}
