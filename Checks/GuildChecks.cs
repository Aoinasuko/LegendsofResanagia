namespace Resanagia;

internal static class GuildChecks
{
    static void Check(bool value, string message)
    {
        if (!value) throw new InvalidOperationException("ギルド / " + message);
    }

    public static void Run()
    {
        var g = new Game { Seed = 44082 };
        WorldGen.Generate(g);
        Society.Generate(g);
        var home = g.Sites[0];
        var p = g.Player;
        p.Id = g.Id();
        (p.X, p.Y) = (home.X, home.Y);
        var local = Guilds.Branches(g, home).ToList();
        Check(local.Count == Guilds.Rules.Count && g.Branches.Count > local.Count, "初期都市の全支部と地方支部");
        Branch BranchOf(GuildService service) => local.First(b => Guilds.Rules[b.Guild].Service == service);
        var training = BranchOf(GuildService.Training);
        var rule = Guilds.Rules[training.Guild];
        var sword = ItemDefinitions.All["sword"];
        var practice = sword.Create(g, sword.Materials[0]);
        Check(!Guilds.Train(g, training, sword) && p.Lessons.Count == 0, "金貨不足");
        p.Gold = 5000;
        Check(Guilds.Train(g, training, sword), "最初の受講");
        g.Turn += 3;
        Check(Guilds.Train(g, training, sword) && p.Gold == 5000 - 2 * rule.Fee, "二度目の受講");
        Society.Practice(g, p, practice);
        Check(p.WeaponUses[sword.Id] == 3 && Guilds.PracticeBonus(g, p, "mace") == 0, "種類別の累積");
        g.Turn = rule.Turns;
        Check(Guilds.PracticeBonus(g, p, sword.Id) == 1, "最初の期限");
        g.Turn += 3;
        Check(Guilds.PracticeBonus(g, p, sword.Id) == 0, "指導の終了");
        var magic = BranchOf(GuildService.Magic);
        var catalogue = Guilds.Rules[magic.Guild];
        foreach (var b in g.Branches.Where(b => Guilds.Rules[b.Guild].Service == GuildService.Magic))
            Check(b.Goods.Select(i => i.Effect).Distinct().Count() == Guilds.Rules[b.Guild].Stock &&
                b.Goods.All(i => i.Kind is Kind.Book or Kind.Scroll), "各支部の品ぞろえ");
        foreach (var s in Guilds.Spells.Where(Spellcraft.Attack))
            Check(Spellcraft.Details(s).Contains(ElementData.Attacks[s].Element), "術式の属性名");
        int purse = p.Gold;
        string title = Guilds.Spells.First(s => !magic.Goods.Any(i => i.Effect == s));
        Check(Guilds.Order(g, magic, title, Kind.Book) && !Guilds.Order(g, magic, title, Kind.Scroll) &&
            p.Gold == purse - catalogue.Fee && magic.Order == title, "予約の重複を防ぐ");
        int oldDelivery = magic.Delivery;
        g.Day = oldDelivery - g.Year * 120 - 1;
        Guilds.Advance(g);
        Check(magic.Order == title && !magic.Goods.Any(i => i.Effect == title), "入荷まで予約を保持");
        g.Day++;
        Guilds.Advance(g);
        var book = magic.Goods.Single(i => i.Effect == title);
        Check(magic.Order == "" && magic.Delivery - oldDelivery is >= 5 and <= 7 &&
            magic.Goods.Count == catalogue.Stock && book.Kind == Kind.Book, "指定した魔法書が入荷");
        p.Z = -1;
        Check(!Guilds.Buy(g, magic, book) && magic.Goods.Contains(book), "別階からの購入を防ぐ");
        p.Z = 0;
        Check(Guilds.Buy(g, magic, book) && p.Gold == purse - catalogue.Fee - book.Price &&
            !Guilds.Buy(g, magic, book) && Society.Use(g, book) && p.Skills.Contains(title), "購入と習得");
        Check(Guilds.Order(g, magic, title, Kind.Scroll), "同じ術の巻物を予約");
        g.Day = magic.Delivery - g.Year * 120;
        Guilds.Advance(g);
        Check(magic.Goods.Any(i => i.Kind == Kind.Scroll && i.Effect == title), "予約通り巻物が入荷");
        var fence = BranchOf(GuildService.Fence);
        var stolen = ItemDefinitions.Supply(g, "torch");
        stolen.ShopId = 42;
        p.Bag.Add(stolen);
        Check(!Guilds.Fence(g, fence, stolen), "未払い品の取引を拒否");
        stolen.ShopId = 0;
        stolen.Stolen = true;
        purse = p.Gold;
        Check(Guilds.Fence(g, fence, stolen) && p.Gold == purse + stolen.Price &&
            fence.Goods.Contains(stolen) && !p.Bag.Contains(stolen), "盗品の買取と現物の移動");
        Check(fence.People.Count == 2 && fence.People.All(Family.Adult), "取引対象は成人");
        var strong = fence.People.MaxBy(Guilds.Price)!;
        Check(Guilds.Price(strong) > fence.People.Min(Guilds.Price), "能力に応じた価格");
        purse = p.Gold;
        Check(Guilds.Purchase(g, fence, strong) && strong.Companion && strong.CustodyState == Custody.Bound &&
            g.Actors.Contains(strong) && !fence.People.Contains(strong) && strong.Distance(p) == 1 &&
            p.Gold == purse - Guilds.Price(strong) - Guilds.Rules[fence.Guild].Fee, "購入と同行");
    }
}

internal sealed partial class Adventure
{
    internal void CheckGuildScreens(string folder, bool preview)
    {
        Key(Keys.Enter);
        var turn = g.Turn;
        var gold = P.Gold;
        void Frame(string name)
        {
            var grid = new Grid();
            Draw(grid);
            if (!preview) return;
            using var display = new Display(10);
            display.Render(grid);
            display.Image.Save(Path.Combine(folder, name + ".png"), System.Drawing.Imaging.ImageFormat.Png);
        }
        void Visit(GuildService service)
        {
            var name = Guilds.Rules.Values.First(r => r.Service == service).Name;
            Key(Keys.Home);
            int index = rows.FindIndex(r => r.Name == name);
            if (index == -1) throw new InvalidOperationException(name + "の支部がない");
            for (int j = 0; j < index; j++) Key(Keys.Down);
            Key(Keys.Enter);
        }
        Key(Keys.Shift | Keys.B); Key(Keys.Enter); Frame("Guilds");
        Visit(GuildService.Training); Frame("Training"); Key(Keys.Escape);
        Visit(GuildService.Magic); Frame("GuildStock"); Key(Keys.Tab); Key(Keys.End);
        Frame("SpellOrder"); Key(Keys.Tab); Key(Keys.Escape);
        Visit(GuildService.Fence); Key(Keys.Tab); Key(Keys.Escape); Key(Keys.Escape);
        if (g.Turn != turn || P.Gold != gold || page != Page.Play)
            throw new InvalidOperationException("支部の閲覧で時間や資金を消費した");
    }
}
