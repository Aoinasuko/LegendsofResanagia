namespace Resanagia;

internal static class FieldChecks
{
    internal static void Check(bool ok, string text)
    {
        if (!ok) throw new InvalidOperationException("矢・看板・捕虜 / " + text);
    }

    public static void Run()
    {
        Game g = new() { Seed = 7701, Year = 501 };
        Actor p = g.Player;
        p.Id = g.Id(); p.X = p.Y = 32;
        for (int y = 25; y < 40; y++)
            for (int x = 25; x < 40; x++)
                g.Surface[Game.Index(x, y, 0)] = new Tile { Terrain = Terrain.Floor };
        var t = new Actor { Id = g.Id(), X = 35, Y = 32, Role = Role.Resident, Age = "26", Name = "リム", Species = "人間" };
        g.Actors.Add(t);
        p.Precision = 100;
        var bow = ItemDefinitions.All["bow"];
        p.Weapon = bow.Create(g, bow.Materials[0]);
        var light = Arrows.Make(g, 0);
        var heavy = Arrows.Make(g, 3);
        var poison = ItemDefinitions.Supply(g, "nerveOil");
        p.Bag.AddRange([light, heavy, poison]);
        Check(heavy.Power > light.Power && heavy.Weight > light.Weight && !Sim.Shoot(g, t) && !t.Hostile, "材質と未選択時");
        poison.ShopId = 15;
        Check(!Arrows.Coat(g, heavy, poison) && p.Bag.Contains(poison), "未精算");
        poison.ShopId = 0;
        Check(Arrows.Coat(g, heavy, poison) && !p.Bag.Contains(poison) && Arrows.Ready(p) == heavy, "薬の消費と選択");
        int n = heavy.ArrowCount, weight = heavy.Weight;
        g.At(33, 32).Terrain = Terrain.Wall;
        Check(!Sim.Shoot(g, t) && heavy.ArrowCount == n, "遮蔽");
        g.At(33, 32).Terrain = Terrain.Floor;
        Check(Sim.Shoot(g, t) && t.NervePoison > 0 && heavy.ArrowCount == n - 1 && heavy.Weight < weight &&
            light.ArrowCount == n, "薬効と消費");
        t.X = 33;
        for (int j = 0; j < t.Hp.Length; j++) t.Hp[j] = t.MaxHp[j] = 500;
        p.Precision = -500;
        for (int i = 1; i < n; i++) Check(Sim.Move(g, 1, 0), "隣接発射");
        Check(!p.Bag.Contains(heavy) && !Sim.Move(g, 1, 0) && p.Bag.Contains(light) && p.QuiverId == 0, "外れ矢も消費、別の束には切り替えない");
        t.NervePoison = 0;
        Check(!Detention.Capture(g, t), "意識あり");
        for (int j = 0; j < 100 && !Detention.Vulnerable(t); j++) Detention.Subdue(g, t);
        Check(Sim.Immobilized(t) && Detention.Capture(g, t), "気絶して拘束");
        p.X--;
        Detention.Follow(g);
        Check(t.X == 32 && !Detention.Enclosed(g, t), "連行と屋外");
        var cage = ItemDefinitions.Supply(g, "cage");
        p.Bag.Add(cage);
        Check(Society.Drop(g, cage) && Detention.Confine(g, t, cage) && Detention.Locked(g, cage), "檻に収容");
        Check(t.Unconscious && !Detention.Speak(g, t, false), "収容で意識は戻らない");
        Sim.Heal(t, t.WakeHp);
        Check(!t.Unconscious && Detention.Speak(g, t, false) && !Detention.Speak(g, t, false) && !Detention.Enslave(g, t), "面会間隔と意志");
        for (int i = 0; i < 8 && t.Will > 0; i++)
        {
            g.Turn += 12;
            Check(Detention.Speak(g, t, i == 0), "継続処遇");
        }
        Check(Detention.Enslave(g, t) && t.Companion && !Detention.Locked(g, cage), "同行");
        p.Gold = 5;
        int unrest = t.Unrest;
        Check(Detention.Care(g, t, true) && p.Gold == 0 && t.Unrest < unrest, "待遇");
        for (int i = 0; i < 24 && t.Detained; i++) { g.Turn += 36; Detention.Tick(g); }
        Check(t.Rebel && t.Hostile && !t.Companion && g.History.Any(e => e.Text.Contains("反旗")), "反乱");
        t.Paralysis = 4;
        Check(Detention.Capture(g, t), "麻痺");
        for (int x = t.X - 1; x <= t.X + 1; x++)
            for (int y = t.Y - 1; y <= t.Y + 1; y++)
                if (t.Distance(x, y) == 1) g.At(x, y).Terrain = Terrain.Wall;
        Check(!Detention.Enclosed(g, t), "扉のない部屋");
        g.At(p.X, p.Y).Terrain = Terrain.Door;
        Check(Detention.Confine(g, t), "閉じた独房");
        g.At(t.X - 1, t.Y).Terrain = Terrain.Floor;
        Detention.Tick(g);
        Check(t.Hostile && !t.Detained, "壁に穴が開くと脱走");
    }
}

internal sealed partial class Adventure
{
    internal void CheckFieldTools(string folder, bool preview)
    {
        g = store.Load(); active = true; page = Page.Play;
        void Frame(string name)
        {
            if (!preview) return;
            var canvas = new Grid();
            Draw(canvas);
            using var display = new Display(10);
            display.Render(canvas);
            display.Image.Save(Path.Combine(folder, name + ".png"), System.Drawing.Imaging.ImageFormat.Png);
        }
        var oil = ItemDefinitions.Supply(g, "fireOil");
        var oak = Arrows.Make(g, 1);
        var sign = ItemDefinitions.Supply(g, "sign");
        P.Bag.AddRange([sign, Arrows.Make(g, 0), oak, Arrows.Make(g, 3), Arrows.Make(g, 4), oil]);
        Key(Keys.Shift | Keys.O); Key(Keys.Down); Key(Keys.Enter); Key(Keys.Down); Key(Keys.Enter); Key(Keys.End);
        Frame("Coating");
        Key(Keys.Enter); Key(Keys.Shift | Keys.O); Key(Keys.Down);
        FieldChecks.Check(Arrows.Ready(P) == oak && oak.Coating == "火炎" && !P.Bag.Contains(oil), "矢の塗布メニュー");
        Frame("Quiver");
        Key(Keys.Escape); Key(Keys.A);
        cursor = rows.FindIndex(r => r.Name.Contains(sign.Label)); Key(Keys.Enter);
        cursor = rows.FindIndex(r => r.Name == "文字を書く"); Key(Keys.Enter);
        FieldChecks.Check(Editing && signEditor == sign, "看板の入力開始");
        CommitText("北の門を出て西へ"); Editing = false;
        FieldChecks.Check(sign.Inscription == "北の門を出て西へ" && page == Page.Play, "看板に文字を書く");
        var actor = new Actor
        {
            Id = g.Id(),
            Name = "アス・リス",
            Species = "人間",
            Role = Role.Resident,
            Age = "26",
            X = P.X,
            Y = P.Y + 1,
            Sex = Sex.Male,
            CustodyState = Custody.Cell,
            Will = 60,
            Unrest = 15
        };
        g.Actors.Add(actor);
        Key(Keys.P); Key(Keys.End); Key(Keys.Enter); Key(Keys.Enter);
        FieldChecks.Check(rows.Any(r => r.Name == "話し合う"), "面会の操作");
        Frame("Custody");
        string path = Path.Combine(Path.GetTempPath(), $"resanagia-field-{Guid.NewGuid():N}.lor");
        try
        {
            var file = new Store(path);
            file.Save(g);
            var saved = file.Load();
            FieldChecks.Check(Arrows.Ready(saved.Player)?.Coating == "火炎" &&
                saved.Player.Bag.Single(i => i.Id == sign.Id).Inscription == sign.Inscription &&
                saved.Actors.Single(a => a.Id == actor.Id).Will == 60, "保存と再開");
        }
        finally { File.Delete(path); File.Delete(path + ".tmp"); }
    }
}
