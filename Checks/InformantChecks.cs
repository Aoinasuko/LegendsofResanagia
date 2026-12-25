namespace Resanagia;

internal static class InformantChecks
{
    public static void Check(bool condition, string detail)
    {
        if (!condition) throw new InvalidOperationException("情報屋 / " + detail);
    }

    public static void Run()
    {
        var g = new Game { Seed = 243 };
        WorldGen.Generate(g);
        Society.Generate(g);
        Society.SeedRumors(g);
        var home = g.Sites[0];
        var p = g.Player;
        p.Id = g.Id();
        var broker = g.Actors.Single(a => a.SiteId == home.Id && a.Informant);
        var host = g.Actors.Single(a => a.SiteId == home.Id && a.Facility == Facility.Tavern && a.Role == Role.Merchant);
        foreach (var bar in g.Actors.Where(a => a.Facility == Facility.Tavern && a.Role == Role.Merchant))
        {
            var person = g.Actors.Single(a => a.SiteId == bar.SiteId && a.Informant);
            Check(g.At(person.X, person.Y) is { Facility: Facility.Tavern, ShelfId: 0 } &&
                g.Cells(g.Site(bar.SiteId)!, 0).Any(c => c.Tile.Terrain == Terrain.Door &&
                    bar.Distance(c.X, c.Y) == 1 && person.Distance(c.X, c.Y) == 1), "酒場の入口から店主と情報屋に話せる");
        }
        var stock = g.Ground.Where(i => Markets.Unpaid(i) &&
            i.Kind is Kind.Weapon or Kind.Armor or Kind.Potion or Kind.Book or Kind.Scroll).ToArray();
        Check(stock.Length > 100 && stock.Count(i => !i.Identified) * 100 / stock.Length is >= 22 and <= 38 &&
            stock.All(i => i.Identified || i.Label != "" && i.Label != i.Name), $"未鑑定率と表示名 {stock.Length} / {stock.Count(i => !i.Identified)}");
        var unknown = stock.First(i => !i.Identified && g.Actors.Any(a => a.Id == i.ShopId && a.SiteId == home.Id));
        var seller = g.Actors.Single(a => a.Id == unknown.ShopId);
        (p.X, p.Y, p.Z, p.Gold) = (unknown.X, unknown.Y, unknown.Z, 5000);
        Check(Society.Pickup(g, unknown) && !Society.Appraise(g, broker, unknown) &&
            Society.Pay(g, seller) && !unknown.Identified, "会計では正体は分からない");
        var door = g.Cells(home, 0).First(c => c.Tile.Terrain == Terrain.Door && host.Distance(c.X, c.Y) == 1);
        (p.X, p.Y) = (door.X, door.Y);
        int gold = p.Gold;
        Check(Society.Appraise(g, broker, unknown) && unknown.Identified && !Society.Appraise(g, broker, unknown) &&
            p.Gold == gold - 5, "鑑定の重複課金を防ぐ");
        bool Buy(Intelligence option) => Society.BuyInformation(g, broker, option);
        p.Gold = 2;
        Check(!Buy(Intelligence.Hearsay) && p.Gold == 2 && g.Rumors.All(r => r.Level == 0), "所持金不足");
        p.Gold = 3000;
        Check(Buy(Intelligence.Hearsay) && p.Gold == 2997, "噂の値段");
        var rumor = g.Rumors.Single(r => r.Level == 1);
        foreach (var r in g.Rumors.Where(r => r != rumor)) r.Obsolete = true;
        Check(!Buy(Intelligence.Hearsay) && Buy(Intelligence.Investigation) && rumor.Level >= 2 &&
            rumor.Sources.SequenceEqual([broker.Id]) && p.Gold == 2977, "既知の手掛かりを調査");
        if (rumor.Level == 2) Check(Buy(Intelligence.Investigation), "追加調査");
        gold = p.Gold;
        Check(rumor.Level == 3 && !Buy(Intelligence.Investigation) && p.Gold == gold, "売り切れ");
        for (int j = 0; j < 32; j++) Check(Buy(Intelligence.Lesson), "生活の知恵");
        Check(p.Gold == gold - 32 * 8 && p.FieldNotes.DistinctBy(n => n.Topic).Count() == 32 &&
            p.FieldNotes.Any(n => g.Plants.Any(b => b.Id == n.Topic && n.Text.Contains(Flora.Describe(b)))) &&
            p.KnownRecipes.Count > 0 && p.Blueprints.Any(id => id.StartsWith("spell-")) &&
            Discipline.Plans(g, Kind.Potion).Any(r => p.Blueprints.Contains(r.Lesson)), "生態・料理・製本・製薬");
        string path = Path.Combine(Path.GetTempPath(), $"informants-{Guid.NewGuid():N}.lor");
        try
        {
            var save = new Store(path);
            save.Save(g);
            var copy = save.Load();
            Check(copy.Player.FieldNotes.SequenceEqual(p.FieldNotes) && copy.Actors.Any(a => a.Id == broker.Id && a.Informant),
                "生活の記録と情報屋を保存");
        }
        finally { File.Delete(path); }
    }
}

internal sealed partial class Adventure
{
    internal void CheckInformant(string folder, bool preview)
    {
        g = store.Load(); active = true; page = Page.Play;
        var tavern = Doors(g.Sites[0]).First(d => d.Type == Facility.Tavern);
        (P.X, P.Y, P.Z) = (tavern.X, tavern.Y, 0);
        void Focus(string term)
        {
            int index = rows.FindIndex(r => r.Name.Contains(term));
            InformantChecks.Check(index >= 0 && page == Page.List, title + " に " + term + " がない");
            Key(Keys.Home);
            for (int i = 0; i < index; i++) Key(Keys.Down);
        }
        Key(Keys.T); Focus("情報屋"); Key(Keys.Enter);
        Focus("生活の知恵");
        if (preview)
        {
            var grid = new Grid();
            Draw(grid);
            using var display = new Display(10);
            display.Render(grid);
            display.Image.Save(Path.Combine(folder, "Informant.png"), System.Drawing.Imaging.ImageFormat.Png);
        }
        int gold = P.Gold;
        Key(Keys.Enter);
        Key(Keys.J); Key(Keys.Tab); Key(Keys.Tab);
        InformantChecks.Check(P.Gold == gold - 8 && title.Contains("生活の知恵") && rows[0].Name == P.FieldNotes.Last().Title,
            "キーボードで購入、情報一覧から閲覧");
        Key(Keys.Tab);
        InformantChecks.Check(title.Contains("生物"), "生活の知恵から生物へ");
        Key(Keys.Tab);
        InformantChecks.Check(title.Contains("追跡中"), "先頭タブへ");
    }
}
