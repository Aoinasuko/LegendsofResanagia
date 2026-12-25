namespace Resanagia;

internal sealed partial class Adventure
{
    internal static void CheckFieldwork()
    {
        static void Check(bool test, string detail)
        {
            if (!test) throw new InvalidOperationException("方向指定と作業 / " + detail);
        }
        const int x = 50009, y = 50009;
        string path = Path.Combine(Path.GetTempPath(), $"resanagia-{Guid.NewGuid():N}.lor");
        var g = new Game { Seed = 144, Year = 501 };
        var a = new Adventure(new Store(path)) { g = g, page = Page.Play, active = true };
        var p = g.Player;
        p.Id = g.Id();
        p.Species = "人間";
        g.Sites.Add(new() { Id = g.Id(), X = x + 100, Y = y, Kind = SiteKind.Village });
        (p.X, p.Y) = (x, y);
        Flora.Generate(g);
        ConstructionChecks.Clearing(g, x, y);
        Check(KeypadKey(Keys.Home) == Keys.NumPad7 && KeypadKey(Keys.Clear) == Keys.NumPad5 &&
            KeypadKey(Keys.PageDown) == Keys.NumPad3 && KeypadKey(Keys.Delete) == Keys.Decimal, "NumLock オフ");
        for (int dx = -1; dx <= 1; dx++)
            for (int dy = -1; dy <= 1; dy++)
            {
                if (dx == 0 && dy == 0) continue;
                a.Key(Keys.NumPad5 + dx - 3 * dy);
                Check(p.Distance(x + dx, y + dy) == 0, "テンキーで８方向へ移動");
                a.Key(Keys.NumPad5 - dx + 3 * dy);
                Check(p.Distance(x, y) == 0, "テンキーで戻る");
            }
        var foe = new Actor { Id = g.Id(), Role = Role.Monster, X = x + 1, Y = y + 1, Hostile = true };
        g.Actors.Add(foe);
        Sim.KnockOut(foe);
        int before = foe.Hp.Sum();
        for (int i = 0; i < 4 && foe.Hp.Sum() == before; i++) a.Key(Keys.NumPad3);
        Check(p.Distance(x, y) == 0 && foe.Hp.Sum() < before, "テンキーで斜めに近接攻撃");
        g.Actors.Remove(foe);

        var tree = g.At(x - 1, y);
        tree.Terrain = Terrain.Tree;
        long start = g.Turn;
        a.Key(Keys.D); a.Key(Keys.Left);
        Check(g.Turn == start && tree.Terrain == Terrain.Tree, "道具なしなら時間を進めない");
        var axe = ItemDefinitions.Supply(g, Mining.Axe);
        var better = ItemDefinitions.Supply(g, Mining.Axe);
        better.Level = 180;
        p.Bag.AddRange([axe, better]);
        var job = Mining.Inspect(g, x - 1, y, 0);
        int time = Fieldwork.DigTime(p, job, better);
        Check(Mining.AvailableTool(p, Mining.Axe) == better && time < Fieldwork.DigTime(p, job, axe), "性能の高い道具を選択");
        a.Key(Keys.D); a.Key(Keys.NumPad4);
        Check(g.Turn == start + time && tree.Terrain == Terrain.Ground && a.page == Page.Play, "伐採時間");
        int ordinary = Fieldwork.DigTime(p, job, axe);
        Stats.Mutate(p, Stat.筋力, 40);
        Check(Fieldwork.DigTime(p, job, axe) < ordinary, "筋力と伐採時間");
        Stats.Mutate(p, Stat.筋力, -40);
        var wall = Construction.Plans["wall"];
        var wood = Workshop.Parts["cedar"];
        var slate = Workshop.Parts["slate"];
        int regular = Fieldwork.BuildTime(p, wall, wood);
        Check(Fieldwork.BuildTime(p, wall, slate) > regular, "石材の作業時間");
        Stats.Mutate(p, Stat.器用, 40);
        Check(Fieldwork.BuildTime(p, wall, wood) < regular, "器用と建築時間");
        Stats.Mutate(p, Stat.器用, -40);
        p.Blueprints.Add(wall.Lesson);
        p.Bag.AddRange([wood.Create(g), wood.Create(g), slate.Create(g), slate.Create(g), slate.Create(g), slate.Create(g)]);
        a.Key(Keys.B); a.Key(Keys.Right);
        while (!a.rows[a.cursor].Name.Contains("粘板岩の壁") && a.cursor < a.rows.Count - 1) a.Key(Keys.Down);
        a.Key(Keys.Enter);
        Check(Construction.At(g, x + 1, y, 0)?.MaterialId == slate.Id, "方向・材質を選んで設置");
        try
        {
            a.store.Save(g);
            var resumed = new Adventure(a.store);
            resumed.Key(Keys.Enter); resumed.Key(Keys.B); resumed.Key(Keys.NumPad2);
            Check(resumed.page == Page.List && resumed.rows[resumed.cursor].Name.Contains("粘板岩の壁"),
                "再開後にも前回の工法・材質を選択");
            resumed.Key(Keys.Enter);
            Check(Construction.At(resumed.g, x, y + 1, 0)?.MaterialId == slate.Id, "Enter で同じ建築を繰り返す");
        }
        finally { File.Delete(path); File.Delete(path + ".tmp"); }
        var bed = Construction.Plans["bed"];
        p.Blueprints.Add(bed.Lesson);
        p.Bag.AddRange(bed.Extras.SelectMany(c => Enumerable.Range(0, c.Amount).Select(_ => c.Part.Create(g))));
        a.Key(Keys.B); a.Key(Keys.OemPeriod);
        int row = a.rows.FindIndex(r => r.Name.Contains("杉のベッド"));
        Check(row >= 0 && a.rows[row].Choose != null, "ピリオドで足元に家具");
        a.Key(Keys.Home);
        for (int i = 0; i < row; i++) a.Key(Keys.Down);
        int stock = p.Bag.Count;
        p.Poison = 3;
        a.Key(Keys.Enter);
        Check(p.Bag.Count == stock && Construction.At(g, x, y, 0) == null && p.LastPlan == "wall",
            "被害を受けたら材料を失わず建築を中断");
        p.Poison = 0;
        a.Key(Keys.B); a.Key(Keys.D5); a.Key(Keys.Home);
        for (int i = 0; i < row; i++) a.Key(Keys.Down);
        a.Key(Keys.Enter);
        Check(Construction.At(g, x, y, 0)?.PlanId == "bed", "数字の5で足元に設置");

        const int shaft = x + 10;
        ConstructionChecks.Clearing(g, shaft, y);
        p.X = shaft;
        p.Bag.Add(ItemDefinitions.Supply(g, Mining.Shovel));
        for (int dx = -1; dx <= 1; dx++)
            for (int dy = -1; dy <= 1; dy++)
                if (dx != 0 || dy != 0) g.At(shaft + dx, y + dy).Terrain = Terrain.Rock;
        start = g.Turn;
        a.Key(Keys.D); a.Key(Keys.NumPad5);
        Check(g.Turn == start && g.Messages[^1].Contains("退避") && a.Here.Terrain == Terrain.Ground &&
            !g.Inside(shaft, y, -1), "退避できない場所では掘り始めない");
        g.At(shaft - 1, y).Terrain = Terrain.Ground;
        Check(Mining.Inspect(g, shaft, y, -1).Retreat == (-1, 0), "退避できる場所を確認");
        var bystander = new Actor { Id = g.Id(), X = shaft - 1, Y = y };
        g.Actors.Add(bystander);
        Check(!Mining.Dig(g, shaft, y, -1) && a.Here.Terrain == Terrain.Ground && !g.Inside(shaft, y, -1),
            "作業中に退避先が塞がったら穴を開けない");
        g.Actors.Remove(bystander);
        a.Here.FloorMaterial = "cedar";
        Check(Mining.Inspect(g, shaft, y, -1).Error.Contains("床"), "建てた床の下を掘れない");
        a.Here.FloorMaterial = null;
        a.Key(Keys.D); a.Key(Keys.NumPad5);
        Check(a.page == Page.List && a.cursor == 0 && a.rows[0].Text.Contains("退避") && g.Turn == start,
            "真下の掘削前に落下の危険と退避先を確認");
        a.Key(Keys.Down); a.Key(Keys.Enter);
        Check(g.Turn > start && p.Distance(shaft - 1, y, 0) == 0 && g.At(shaft, y).Open &&
            !g.At(shaft, y, -1).Up, "穴の完成と同時に隣の足場に移る");
        p.Bag.AddRange([wood.Create(g), wood.Create(g)]);
        a.Key(Keys.B); a.Key(Keys.Right);
        row = a.rows.FindIndex(r => r.Name.Contains("杉の階段"));
        Check(row >= 0 && a.rows[row].Choose != null, "穴の方向を選んで階段を指定");
        a.Key(Keys.Home);
        for (int i = 0; i < row; i++) a.Key(Keys.Down);
        a.Key(Keys.Enter);
        a.Key(Keys.Right); a.Key(Keys.PageDown);
        Check(p.Distance(shaft, y, -1) == 0 && a.Here.Up, "造った階段を下りる");
        start = g.Turn;
        a.Key(Keys.D); a.Key(Keys.NumPad5);
        Check(g.Turn == start && g.Messages[^1].Contains("横穴") && a.Here.Up, "階段上では横穴の掘削を案内");
    }
}
