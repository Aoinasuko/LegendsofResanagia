namespace Resanagia;

internal static class RestorationChecks
{
    internal static void Check(bool condition, string reason)
    {
        if (!condition) throw new InvalidOperationException("義肢と教会 / " + reason);
    }

    public static void Run()
    {
        var g = new Game { Seed = 14122 };
        WorldGen.Generate(g);
        Society.Generate(g);
        var start = g.Sites[0];
        var p = g.Player;
        CreatureDefinitions.Playable[0].Type.Apply(p);
        (p.Id, p.Name, p.Gold) = (g.Id(), "旅人", 1000);
        var stores = g.Actors.Where(a => Markets.Fixed(a) && a.Facility == Facility.Market &&
            g.Site(a.SiteId)?.Tribute == "").ToList();
        // Trigger scheduled deliveries, not a direct supply to the player.
        var restocked = new HashSet<string>();
        bool sometimesAbsent = false;
        for (int delivery = 1; delivery <= 12 && (restocked.Count < 2 || !sometimesAbsent); delivery++)
        {
            g.Day = delivery * 7;
            Markets.Day(g);
            foreach (var trader in stores)
            {
                var goods = Markets.Stock(g, trader).Where(Restoration.IsProsthesis).ToList();
                Check(goods.Count <= 1, "毎回入れ替わる義肢");
                if (goods.Count == 0) { sometimesAbsent = true; continue; }
                var item = goods.Single();
                if (!restocked.Add(item.BaseId)) continue;
                var shelf = trader.Shop!;
                (p.X, p.Y, p.Z) = (shelf.X, shelf.Y, shelf.Z);
                int slot = item.BaseId == Restoration.Arm ? 2 : 5;
                Check(item.Identified && item.ShopMade && item.Price > 0 && Society.Pickup(g, item), "商品棚から拾う");
                Sim.BodyHit(g, null, p, slot, p.Hp[slot], "検査");
                Check(!Restoration.Attach(g, item, slot) && p.Bag.Contains(item), "未払い品を使用できない");
                int gold = p.Gold;
                Check(Society.Pay(g, trader) && p.Gold < gold && Restoration.Matches(p, item, slot), "支払い後は装着可");
                Check(!Restoration.Attach(g, item, slot == 2 ? 5 : 2) && p.Bag.Contains(item), "異なる部位に使えない");
            }
        }
        Check(sometimesAbsent && restocked.SetEquals([Restoration.Arm, Restoration.Leg]), "不定期の義手と義足の仕入れ");
        var store = new Store(Path.Combine(Path.GetTempPath(), $"lor-church-{Guid.NewGuid():N}.lor"));
        try
        {
            Adventure.CheckRestoration(g, start, store);
        }
        finally { File.Delete(store.FilePath); }
    }
}

internal sealed partial class Adventure
{
    internal static void CheckRestoration(Game g, Site start, Store store)
    {
        var view = new Adventure(store) { g = g, page = Page.Play };
        var p = g.Player;
        void Check(bool ok, string why) => RestorationChecks.Check(ok, why);
        void Select(string word)
        {
            int n = view.rows.FindIndex(r => r.Name.Contains(word));
            Check(view.page == Page.List && n >= 0, "選択できない / " + word);
            view.Key(Keys.Home);
            for (int i = 0; i < n; i++) view.Key(Keys.Down);
            view.Key(Keys.Enter);
        }
        var doors = view.Doors(start).ToList();
        var church = doors.Single(d => d.Type == Facility.Church);
        var temple = doors.Single(d => d.Type == Facility.Temple);
        (p.X, p.Y) = (temple.X, temple.Y);
        Check(!Restoration.Miracle(g), "神殿で教会の奇跡を使えない");
        view.Key(Keys.I); Select("義手"); Select("装着");
        view.Key(Keys.A); Select("義足"); Select("装着");
        Check(AnatomyRules.Prosthetic(p, 2) && AnatomyRules.Prosthetic(p, 5) &&
            !p.Bag.Any(Restoration.IsProsthesis), "左右別の義肢を各1本消費");
        store.Save(g);
        var copy = store.Load().Player;
        Check(AnatomyRules.Prosthetic(copy, 2) && AnatomyRules.Prosthetic(copy, 5), "義肢の保存と再開");
        int eye = AnatomyRules.Index(p, BodySlot.LeftEye);
        Sim.BodyHit(g, null, p, eye, p.Hp[eye], "検査");
        Sim.BodyHit(g, null, p, 4, 1, "検査", "凍傷");
        (p.X, p.Y) = (church.X, church.Y);
        p.Gold = Restoration.Fee - 1;
        Check(!Restoration.Miracle(g) && p.Hp[eye] == 0 && p.Gold == Restoration.Fee - 1, "金貨不足");
        p.Gold = 2 * Restoration.Fee;
        long before = g.Turn;
        view.Key(Keys.V);
        Check(view.rows.Any(r => r.Name.Contains("教会") && r.Name.Contains('R')), "案内に看板を表示");
        view.Key(Keys.Escape);
        view.Key(Keys.B, true); Select("全身再生"); view.Key(Keys.Escape);
        Check(g.Turn == before && p.Gold == 2 * Restoration.Fee && p.Hp[eye] == 0, "取り消しで消費しない");
        Select("全身再生"); Select("実行する");
        Check(p.Gold == Restoration.Fee && p.Wounds.Count == 0 && p.Prostheses == 0 &&
            p.Hp.SequenceEqual(p.MaxHp) && p.VitalLoss == 0, "教会の治療で全身を再生");
        Check(!Restoration.Miracle(g) && p.Gold == Restoration.Fee, "健康な状態で課金しない");

        foreach (var (id, name, slot) in new[] { (Restoration.Arm, "義手", 3), (Restoration.Leg, "義足", 4) })
        {
            int end = AnatomyRules.End(p, slot);
            Sim.BodyHit(g, null, p, end, p.Hp[end], "検査");
            p.Bag.Add(ItemDefinitions.Supply(g, id));
            view.Key(Keys.I); Select(name); Select(Sim.BodyPart(p, end) + "に");
            Check(AnatomyRules.Prosthetic(p, end) && !AnatomyRules.Prosthetic(p, slot), "手足だけの欠損を補う");
        }
        Sim.Heal(p, 1000);
        Check(p.Hp.SequenceEqual(p.MaxHp) && p.VitalLoss == 0 && p.Prostheses != 0 &&
            Restoration.Miracle(g) && p.Prostheses == 0 && p.Gold == 0, "全快後の義肢も生身に戻せる");
    }
}
