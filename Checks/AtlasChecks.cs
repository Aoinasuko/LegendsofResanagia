namespace Resanagia;

internal sealed partial class Adventure
{
    internal static void CheckAtlas(Store source)
    {
        static void Check(bool ok, string reason)
        {
            if (!ok) throw new InvalidOperationException("世界地図 / " + reason);
        }
        var edge = new Game();
        Check(!edge.ChartedAt(0, 0), "未踏で始まる");
        edge.ChartSurroundings();
        Check(edge.ChartedCount == 4 && edge.ChartedAt(199, 199) && !edge.ChartedAt(200, 199) &&
            !edge.ChartedAt(-1, 0) && !edge.ChartedAt(Game.W - 1, 0), "北西端で折り返さない");
        (edge.Player.X, edge.Player.Y) = (Game.W - 1, Game.H - 1);
        edge.ChartSurroundings();
        Check(edge.ChartedCount == 8 && edge.ChartedCenters().Count() == 8 &&
            edge.ChartedAt(Game.W - 200, Game.H - 200) && !edge.ChartedAt(Game.W, Game.H - 1), "南東端");

        var file = new Store(Path.Combine(Path.GetTempPath(), $"atlas-{Guid.NewGuid():N}.lor"));
        try
        {
            var a = new Adventure(file) { g = source.Load(), active = true, page = Page.Play };
            var g = a.g;
            var p = a.P;
            var grid = new Grid();
            string Panel()
            {
                a.DrawAtlas(grid);
                return new string(grid.Cells.Where((c, i) => i % Grid.W >= 102 && i / Grid.W < 34 && c.Span > 0)
                    .Select(c => c.Glyph).ToArray());
            }
            var start = (p.X, p.Y, g.Turn, g.State, p.Mp);
            Check(g.ChartedCount == 9 && g.ChartedAt(p.X - 100, p.Y + 100) && !g.ChartedAt(p.X + 200, p.Y), "旅立ちの周囲一マス");
            var far = g.Sites.First(s => s.IsTown && WorldGen.Landmass(g, s.X, s.Y) > 0);
            Check(!a.Known().Contains(far), "未踏の街を一覧に載せない");
            a.Atlas(far.X, far.Y);
            string panel = Panel();
            Check(panel.Contains("未踏の地") && !panel.Contains(far.Name) && !panel.Contains("℃") &&
                grid.Cells[4 * Grid.W + 2].Glyph == '.', "未踏の地域図と照準");
            a.Key(Keys.Space);
            Check(Panel() == panel && grid.Cells[4 * Grid.W + 20].Glyph == '.' &&
                a.overviewSamples!.Any(s => s.HasValue) && a.overviewSamples!.All(s => s == null || g.ChartedAt(s.Value.X, s.Value.Y)),
                "群島図は探索済みの地形だけを代表点にする");
            a.Key(Keys.G);
            Check(a.page == Page.Atlas && a.notice.Contains("案内"), "未踏の着地点を詮索できない");
            a.Key(Keys.Enter);
            a.Key(Keys.U);
            Check(!a.Walking && !g.MarkGuided && g.MarkName == "未踏の地" && a.page == Page.Play &&
                (p.X, p.Y, g.Turn, g.State, p.Mp) == start && g.ChartedCount == 9, "未知の目印が案内に化けない");
            a.Atlas(p.X, p.Y);
            a.Key(Keys.H);
            Check((a.lookX, a.lookY) == (p.X, p.Y), "未表示の地点キーは無効");
            var extra = g.Sites.Where(s => !s.Discovered && !g.ChartedAt(s.X, s.Y)).Take(6).ToArray();
            foreach (var site in extra) site.Discovered = true;
            var expected = a.Known().OrderBy(s => Math.Max(Math.Abs(s.X - p.X), Math.Abs(s.Y - p.Y))).Take(6).ToArray();
            foreach (var (key, index) in new[] { (Keys.A, 0), (Keys.B, 1), (Keys.C, 2), (Keys.D, 3), (Keys.F, 4), (Keys.H, 5) })
            {
                a.Key(Keys.Home);
                Check(Panel().Contains($"{key})"), "地点の英字表示 " + key);
                a.Key(key);
                Check((a.lookX, a.lookY) == (expected[index].X, expected[index].Y) && a.page == Page.Atlas &&
                    (p.X, p.Y, g.Turn, g.State, p.Mp) == start && g.ChartedCount == 9 && !g.MarkGuided, "既知の地点に照準だけを移す " + key);
            }
            a.Key(Keys.Home);
            a.Key(Keys.Shift | Keys.H);
            Check(a.lookX == expected[5].X && a.lookY == expected[5].Y, "Shift と英字で同じ拠点を選択");
            a.Key(Keys.Home);
            a.Key(Keys.Shift | Keys.E);
            Check(a.lookX == p.X + 1 && a.lookY == p.Y - 1, "Shift+E は北東へ1歩");
            a.Key(Keys.Home);
            a.Key(Keys.E);
            Check(a.lookX == p.X + AtlasScale && a.lookY == p.Y - AtlasScale, "E は北東移動");
            foreach (var site in extra) site.Discovered = false;
            a.Atlas(far.X, far.Y, "旅の仲間");
            Check(Panel().Contains("旅の仲間") && !Panel().Contains(far.Name), "仲間の居場所から周辺の土地を明かさない");
            a.Key(Keys.Enter);
            Check(g.MarkGuided && a.GuideAt(far.X, far.Y) == "旅の仲間" && a.GuideAt(far.X + 1, far.Y) == null,
                "案内を受けた地点の目印だけを記録");
            far.Discovered = true;
            a.Atlas(far.X, far.Y);
            Check(Panel().Contains("案内あり") && Panel().Contains(far.Name) && !Panel().Contains("℃"), "案内は地点だけを示す");
            a.Key(Keys.G);
            Check(a.page == Page.List && !g.ChartedAt(far.X, far.Y), "案内された未踏の街へ転移を確認できる");
            a.Key(Keys.Escape);
            a.Key(Keys.Escape);
            var rumor = g.Rumors.Single(r => r.Subject == "不老不死の竜");
            var entrance = g.Site(rumor.SiteId)!;
            rumor.Level = 2;
            Check(!a.Known().Contains(entrance), "明確な証言で入口は分からない");
            rumor.Level = 3;
            Check(a.GuideAt(entrance.X, entrance.Y) == entrance.Name && a.GuideAt(entrance.X + 1, entrance.Y) == null &&
                !g.ChartedAt(entrance.X, entrance.Y), "確実な証言で入口だけを知る");

            const int x = 51_499, y = 51_450;
            g.WildWorld = false;
            g.Actors.RemoveAll(n => n.Distance(x, y) < 40);
            for (int i = -2; i < 210; i++)
                for (int j = -1; j <= 1; j++)
                {
                    long index = Game.Index(x + i, y + j, 0);
                    g.Surface[index] = new Tile { Terrain = j == 0 ? Terrain.Road : Terrain.Wall };
                    g.Regrows[index] = g.Turn + Farming.Day;
                }
            Sim.Arrive(g, new Actor { X = x, Y = y });
            Check(g.ChartedCount == 9, "他の生物の移動では広がらない");
            (p.X, p.Y) = (x, y);
            Sim.Arrive(g, p);
            Check(g.ChartedCount == 18 && !g.ChartedAt(x + 101, y) && !g.ChartedAt(x - 500, y - 500), "到着先のみ開示");
            a.Travel(x + 205, y);
            Check(a.route.Count == 1 && !g.ChartedAt(x + 101, y), "経路を求めただけで未踏地の地形を使わない");
            a.StepRoute();
            Check(p.X == x + 1 && a.Walking && g.ChartedCount == 21 && g.ChartedAt(x + 101, y) &&
                !g.ChartedAt(x + 201, y), "歩いて境界を越えた後で続きの経路を決定");
            a.StopWalking("中断");

            var heir = g.Actors.First(n => n.Alive && n.Role == Role.Resident && n.Z == 0 && !g.ChartedAt(n.X, n.Y));
            heir.Parents = new(p.Id, p.Name, 0, "", new() { ["人間"] = 1 }, "");
            p.Dead = true;
            g.Generation++;
            g.AwaitingHeir = true;
            a.Inherit(heir);
            var resumed = file.Load();
            Check(resumed.Player.Id == heir.Id && resumed.ChartedAt(heir.X, heir.Y) &&
                resumed.ChartedAt(start.X, start.Y) && resumed.ChartedAt(x + 101, y) &&
                resumed.ChartedCount == resumed.ChartedCenters().Count(), "実子が親の地図と自身の出発地点を保存・再開");
        }
        finally
        {
            File.Delete(file.FilePath);
            File.Delete(file.FilePath + ".bak");
            File.Delete(file.FilePath + ".tmp");
        }
    }
}
