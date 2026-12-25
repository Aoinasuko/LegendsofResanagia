namespace Resanagia;

internal static class ErrandChecks
{
    internal static void Check(bool pass, string reason)
    {
        if (!pass) throw new InvalidOperationException("依頼 / " + reason);
    }

    public static void Run()
    {
        var g = new Game { Seed = 1 };
        WorldGen.Generate(g);
        Society.Generate(g);
        g.Player.Id = g.Id();
        Check(g.Sites.Where(t => t.IsTown).All(t => Errands.Board(g, g.At(t.BoardX, t.BoardY)) == t &&
            g.At(t.BoardX, t.BoardY).Walkable && g.Errands.Any(q => q.TownId == t.Id)), "集落ごとの掲示板");
        var jobs = g.Errands.ToArray();
        Check(jobs.DistinctBy(q => q.ClientId).Count() == jobs.Length &&
            jobs.All(q => Errands.Valid(g, q)) && Enum.GetValues<ErrandKind>().Where(k => k != ErrandKind.Assignment).All(k => jobs.Any(q => q.Kind == k)),
            "重複のない依頼人と5種類の依頼");
        int next = g.NextId;
        uint state = g.State;
        Errands.Refresh(g);
        Check(g.Errands.SequenceEqual(jobs) && state == g.State && next == g.NextId, "同じ日付の再生成を禁止");

        void VisitBoard(Errand q)
        {
            var town = g.Site(q.TownId)!;
            (g.Player.X, g.Player.Y, g.Player.Z) = (town.X, town.Y, 0);
        }
        Actor VisitClient(Errand q)
        {
            var client = Errands.Client(g, q)!;
            (g.Player.X, g.Player.Y, g.Player.Z) = (client.X, client.Y + 1, client.Z);
            return client;
        }
        var herb = jobs.First(q => q.Kind == ErrandKind.Herb);
        VisitBoard(herb);
        var home = g.Site(herb.TownId)!;
        home.Warning = new(g.Player.Id, 0, 0);
        Check(!Errands.Accept(g, herb), "手配された街の拒否");
        home.Warning = null;
        Check(Errands.Accept(g, herb) && !Errands.Accept(g, herb), "受注・重複受注防止");
        var plant = g.Plants.Single(p => p.Id == herb.Key);
        var leaf = Flora.Harvest(g, plant);
        var other = Flora.Harvest(g, g.Plants.First(p => p.Id != herb.Key && p.Type == "薬草"));
        g.Player.Bag.AddRange([other, Flora.Seed(g, plant), leaf]);
        var requester = VisitClient(herb);
        int prior = requester.Affinity;
        leaf.ShopId = requester.Id;
        Check(!Errands.Deliver(g, herb), "別種・種・未払いの品は納品不可");
        leaf.ShopId = 0;
        leaf.Stolen = true;
        Check(!Errands.Deliver(g, herb), "盗品を現金化しない");
        leaf.Stolen = false;
        leaf.Identified = false;
        Check(!Errands.Deliver(g, herb), "未鑑定のまま渡せない");
        leaf.Identified = true;
        requester.Sleep = 1;
        Check(!Errands.Deliver(g, herb), "寝ている人物には報告できない");
        requester.Sleep = 0;
        g.Player.Z++;
        Check(!Errands.Deliver(g, herb), "階を越えた納品禁止");
        g.Player.Z--;
        Check(Errands.Deliver(g, herb) && !Errands.Deliver(g, herb) &&
            g.Player.Gold == herb.Gold && requester.Affinity == prior + herb.Goodwill &&
            g.Player.Bag.Contains(other) && !g.Player.Bag.Contains(leaf) &&
            g.Player.Bag.Any(i => i.BaseId == herb.RewardId && i.Id != 0), "薬草・品物・好感度・二重受取禁止");

        var hunt = jobs.First(q => q.Kind == ErrandKind.Meat);
        VisitClient(hunt);
        Check(Errands.Accept(g, hunt), "依頼人から直接受注");
        var prey = g.Actors.First(a => a.Role == Role.Animal && a.Species == hunt.Key && a.CaravanId == 0);
        var carcass = Cooking.Corpse(g, prey)!;
        g.Player.Bag.AddRange([carcass, ItemDefinitions.Supply(g, "meat")]);
        Check(!Errands.Ready(g, hunt) && Cooking.Butcher(g, carcass) && Errands.Ready(g, hunt) &&
            Errands.Deliver(g, hunt) && g.Player.Bag.Any(i => i.BaseId == "meat"), "指定種の解体肉だけを引き渡す");

        var bounty = jobs.First(q => q.Kind == ErrandKind.Bounty);
        VisitBoard(bounty);
        Check(Errands.Accept(g, bounty), "討伐依頼を受注");
        var foe = g.Actors.Single(a => a.Id == bounty.TargetId);
        var wrong = g.Actors.First(a => a.BandId != 0 && a != foe);
        Errands.OnDeath(g, wrong, g.Player);
        Check(!bounty.Slain, "別の盗賊の討伐は対象外");
        foe.Dead = true;
        Society.OnDeath(g, foe, new Actor { Companion = true });
        Check(bounty.Slain, "仲間による指定個体の討伐");

        string path = Path.Combine(Path.GetTempPath(), $"resanagia-errands-{Guid.NewGuid():N}.lor");
        try
        {
            var save = new Store(path);
            save.Save(g);
            g = save.Load();
        }
        finally { File.Delete(path); File.Delete(path + ".tmp"); }
        bounty = g.Errands.Single(q => q.Kind == ErrandKind.Bounty && q.Slain);
        VisitClient(bounty);
        Check(g.Errands.Any(q => q.State == ErrandState.Completed) &&
            bounty.State == ErrandState.Accepted && Errands.Ready(g, bounty), "保存した達成済み・報告待ちを再開");
        g.Player.Bag.Clear();
        for (int n = 0; n < Inventory.Limit; ++n)
            g.Player.Bag.Add(new() { Kind = Kind.Weapon, Id = g.Id() });
        int gold = g.Player.Gold;
        Check(!Errands.Deliver(g, bounty) && g.Player.Gold == gold && bounty.State == ErrandState.Accepted, "満杯時に報酬も達成も保留");
        g.Player.Bag.Clear();
        Check(Errands.Deliver(g, bounty) && g.Player.Gold == gold + bounty.Gold, "空きを作って討伐報告");

        var late = g.Errands.First(q => q.Kind == ErrandKind.Supply);
        VisitBoard(late);
        Check(Errands.Accept(g, late), "期限前の受注");
        g.Day = 14;
        Errands.Refresh(g);
        Check(Errands.Valid(g, late) && late.Until == Markets.Date(g) + 1, "15日中は有効");
        g.Minute = 1435;
        Sim.Tick(g);
        Check(g.Day == 15 && g.Errands.Count > 0 && g.Errands.All(q => q.Until == Markets.Date(g) + 15 &&
            q.State == ErrandState.Posted) && !Errands.Deliver(g, late), "16日になった瞬間に受注中も含め更新");
    }
}

internal sealed partial class Adventure
{
    internal void CheckErrands(string folder, bool preview)
    {
        g = store.Load(); active = true; page = Page.Play;
        void Select(string name)
        {
            int index = rows.FindIndex(r => r.Name.Contains(name));
            ErrandChecks.Check(index >= 0, title + " に " + name + " がない");
            Key(Keys.Home);
            for (int i = 0; i < index; ++i) Key(Keys.Down);
            Key(Keys.Enter);
        }
        var home = g.Sites[0];
        (P.X, P.Y, P.Z) = (home.X, home.Y, 0);
        Key(Keys.V); Select("依頼掲示板");
        ErrandChecks.Check(title.Contains("依頼掲示板") && rows.Count >= 3, "街の案内から掲示板");
        if (preview)
        {
            var grid = new Grid();
            Draw(grid);
            using var display = new Display(10);
            display.Render(grid);
            display.Image.Save(Path.Combine(folder, "Errands.png"), System.Drawing.Imaging.ImageFormat.Png);
        }
        var job = g.Errands.First(q => q.Kind == ErrandKind.Supply && q.TownId == home.Id);
        Select(job.Goal); Select("依頼を受ける");
        ErrandChecks.Check(page == Page.Play && job.State == ErrandState.Accepted, "掲示板から受注");
        Key(Keys.Shift | Keys.J); Key(Keys.Tab);
        ErrandChecks.Check(title.Contains("受注中") && rows[0].Name.Contains(job.Goal), "受注一覧");
        Key(Keys.Enter); Select("依頼人に目印");
        var client = Errands.Client(g, job)!;
        ErrandChecks.Check(g.MarkX == client.X && g.MarkY == client.Y, "依頼人の目印");
        for (int n = 0; n < job.Count; n++) P.Bag.Add(ItemDefinitions.Supply(g, job.Key));
        var near = g.Cells(home, 0).First(c => c.Tile.Walkable && client.Distance(c.X, c.Y, 0) == 1 &&
            g.Occupant(c.X, c.Y) == null);
        (P.X, P.Y) = (near.X, near.Y);
        int before = P.Gold;
        Key(Keys.T);
        if (title == "話しかける相手") Select(client.Name);
        Select("依頼を報告"); Select("を渡す");
        ErrandChecks.Check(job.State == ErrandState.Completed && P.Gold == before + job.Gold && page == Page.Play,
            "依頼人の隣で会話して納品");
    }
}
