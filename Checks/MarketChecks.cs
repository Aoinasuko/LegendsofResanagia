namespace Resanagia;

internal static class MarketChecks
{
    static void Check(bool ok, string reason)
    {
        if (!ok) throw new InvalidOperationException("市場 / " + reason);
    }

    public static void Run()
    {
        var g = new Game { Seed = 14122 };
        WorldGen.Generate(g);
        Society.Generate(g);
        var home = g.Sites[0];
        var vendors = g.Actors.Where(Markets.Fixed).ToArray();
        Check(vendors.Length > 4, "複数の施設");
        Actor Vendor(Facility f) => vendors.Single(a => a.SiteId == home.Id && a.Facility == f);
        var market = Vendor(Facility.Market);
        var smith = Vendor(Facility.Smith);
        foreach (var trader in vendors)
        {
            var shelf = trader.Shop!;
            Check(shelf.NextDelivery - Markets.Date(g) is >= 5 and <= 7, "入荷予定");
            var t = g.At(shelf.X, shelf.Y, shelf.Z);
            Check(trader.Distance(shelf.X, shelf.Y, shelf.Z) == 1 &&
                t.ShelfId == trader.Id && t.Walkable && t.SiteId == trader.SiteId &&
                !t.Up && !t.Down && !g.At(shelf.X, shelf.Y, shelf.Z + 1).Open, $"安全な棚 {trader.Name}");
            var goods = Markets.Stock(g, trader).ToList();
            Check(goods.Count > 0 && goods.All(i => i.X == shelf.X && i.Y == shelf.Y && i.Z == shelf.Z &&
                !trader.Bag.Contains(i)), "商品と店主の荷物を区別");
            if (trader.Facility == Facility.Magic)
                Check(trader.SpellRanks.Count > 0 && trader.SpellRanks.Keys.All(s =>
                    goods.Any(i => i.Kind == Kind.Book && i.Effect == s) &&
                    goods.Any(i => i.Kind == Kind.Scroll && i.Effect == s)), "魔術師の得意な呪文を仕入れる");
        }
        var p = g.Player;
        p.Id = g.Id();
        void Approach(Actor shop)
        {
            var counter = shop.Shop!;
            (p.X, p.Y, p.Z) = (counter.X, counter.Y, counter.Z);
        }
        Approach(market);
        p.Gold = 0;
        p.Hunger = 5;
        var bread = Markets.Stock(g, market).First(i => i.Kind == Kind.Food);
        var torch = Markets.Stock(g, market).First(i => i.Kind == Kind.Torch);
        int gold = market.Gold;
        Check(!Society.Buy(g, market, bread), "棚から取らずに会計しない");
        Check(Society.Pickup(g, bread) && Society.Pickup(g, torch) && p.Gold == 0 && market.Gold == gold, "支払いは店主との会話時");
        Markets.Moved(g);
        Check(Markets.Unpaid(bread) && !bread.Stolen && !Society.Pay(g, market) && !Society.Use(g, bread) &&
            !Society.Sell(g, market, torch) && !Society.Gift(g, market) && p.Hunger == 5, "未払い品の悪用防止");
        var bag = ItemDefinitions.Supply(g, "bag");
        p.Bag.Add(bag);
        Check(!Society.StoreIn(g, bag, bread) && !Inventory.Destroy(p, bread), "未払い品の隠蔽防止");
        Check(Markets.Return(g, torch) && Markets.Stock(g, market).Contains(torch), "返品");
        Check(Society.Pickup(g, torch), "再取得");
        var branch = Guilds.Branches(g, home).First(b => Guilds.Rules[b.Guild].Service == GuildService.Magic);
        p.Gold = Guilds.Rules[branch.Guild].Fee;
        Check(Guilds.Order(g, branch, Guilds.Spells.Last(), Kind.Scroll), "保存前の注文");
        string path = Path.Combine(Path.GetTempPath(), $"shelves-{Guid.NewGuid():N}.lor");
        try
        {
            var save = new Store(path);
            save.Save(g);
            var copy = save.Load();
            var seller = copy.Actors.Single(a => a.Id == market.Id);
            var guild = copy.Branches.Single(b => b.Guild == branch.Guild && b.SiteId == home.Id);
            Check(guild.Delivery == branch.Delivery && guild.Order == Guilds.Spells.Last() &&
                guild.Requested == Kind.Scroll && guild.Goods.Select(i => i.Id).SequenceEqual(branch.Goods.Select(i => i.Id)),
                "ギルドの注文と在庫を保存・再開");
            Check(copy.Player.Bag.Single(i => i.Id == torch.Id).ShopId == market.Id &&
                seller.Shop!.NextDelivery == market.Shop!.NextDelivery &&
                copy.At(p.X, p.Y, p.Z).ShelfId == seller.Id && !Markets.Stock(copy, seller).Any(i => i.Id == torch.Id), "未払いで保存・再開");
        }
        finally { File.Delete(path); File.Delete(path + ".bak"); File.Delete(path + ".tmp"); }
        p.Gold = 1000;
        Check(Society.Pay(g, market) && !Markets.Unpaid(bread) && !Markets.Unpaid(torch) &&
            p.Gold == 1000 - bread.Price - torch.Price && market.Gold == gold + bread.Price + torch.Price &&
            !Society.Pay(g, market), "合算請求は一度だけ");
        Check(Society.Use(g, bread) && Society.Sell(g, market, torch) && Markets.Stock(g, market).Contains(torch), "支払い後の消費と売却");
        var cart = new Actor { Id = g.Id(), Role = Role.Merchant, CaravanId = 1, Gold = 500 };
        Check(Markets.BuyFromShop(g, cart, market, torch) && cart.Bag.Contains(torch) &&
            !g.Ground.Contains(torch) && !Markets.Unpaid(torch) && cart.Gold == 500 - torch.Price, "行商人の買付");
        Check(Markets.SellToShop(g, cart, smith, torch) && !cart.Bag.Contains(torch) &&
            Markets.Stock(g, smith).Contains(torch), "行商人の納入");
        var sale = Markets.Stock(g, smith).First(i => i.Kind == Kind.Weapon && i.ShopMade);
        var rng = g.State;
        g.Day = smith.Shop!.NextDelivery - g.Year * 120 - 1;
        Markets.Day(g);
        Check(g.Ground.Contains(sale), "入荷前に棚を替えない");
        Approach(smith);
        var held = Markets.Stock(g, smith).First(i => i.Kind == Kind.Armor && i.ShopMade);
        Check(Society.Pickup(g, held), "入荷前に選んだ商品");
        g.Day++;
        Markets.Day(g);
        Check(smith.Shop.NextDelivery - Markets.Date(g) is >= 5 and <= 7 && g.State == rng &&
            !g.Ground.Contains(sale) && Markets.Stock(g, smith).Any(i => i.Kind == Kind.Weapon && i.ShopMade) &&
            Markets.Stock(g, smith).Contains(torch), "工房の品を入替、取引品を保持");
        Check(p.Bag.Contains(held) && Markets.Unpaid(held) && !g.Ground.Contains(held) &&
            Society.Drop(g, held) && Markets.Stock(g, smith).Contains(held), "入荷をまたいだ未払い品の返品");
        var weapon = Markets.Stock(g, smith).First(i => i.Kind == Kind.Weapon);
        Check(Society.Pickup(g, weapon) && !Society.Equip(g, weapon), "会計前に装備できない");
        (p.X, p.Y) = (home.X, home.Y);
        Markets.Moved(g);
        var guards = g.Actors.Where(a => a.SiteId == home.Id && a.Role == Role.Guard && a.CaravanId == 0).ToArray();
        Check(weapon.Stolen && !Markets.Unpaid(weapon) && smith.Hostile && guards.Length > 0 &&
            guards.All(a => a.Hostile && a.Pursuit?.Hero == p.Id), "万引きへの追跡");
        Approach(market);
        Check(!Society.Sell(g, market, weapon), "盗品の拒否");
        var walls = g.Cells(home, 0).Where(c => c.Tile.Terrain == Terrain.Wall);
        var target = (from w in walls
                      from d in new[] { (dx: 1, dy: 0), (dx: -1, dy: 0), (dx: 0, dy: 1), (dx: 0, dy: -1) }
                      where g.At(w.X + d.dx, w.Y + d.dy).Facility == Facility.Market
                      select (w, d)).First();
        (p.X, p.Y) = (target.w.X + target.d.dx, target.w.Y + target.d.dy);
        foreach (var guard in guards) guard.Hostile = false;
        Check(Markets.BreakWall(g, -target.d.dx, -target.d.dy) && target.w.Tile.Walkable &&
            market.Hostile && guards.All(a => a.Hostile), "壁破壊への対応");
        Markets.OnDeath(g, market);
        Check(market.Shop == null && !g.Ground.Any(i => i.ShopId == market.Id), "店主死亡で所有解除");
    }
}
