namespace Resanagia;

internal static class InventoryChecks
{
    static void Check(bool ok, string message)
    {
        if (!ok) throw new InvalidOperationException("持ち物 / " + message);
    }

    static Game Fixture()
    {
        var g = new Game();
        g.Player.Id = g.Id();
        g.Player.X = g.Player.Y = 25;
        g.Sites.Add(new Site { Kind = SiteKind.Town, Id = g.Id(), X = 25, Y = 25 });
        g.Surface[Game.Index(25, 25, 0)] = new Tile { SiteId = g.Sites[0].Id };
        return g;
    }

    public static void Run()
    {
        CheckCapacity();
        CheckContainers();
        CheckWonders();

        var g = new Game { Seed = 101 };
        WorldGen.Generate(g);
        Society.Generate(g);
        Sim.Spawn(g);
        Society.SeedRumors(g);
        var treasures = g.Ground.Where(i => i.WonderId.Length != 0).ToList();
        Check(treasures.Count == 3 && treasures.Select(i => i.Kind).Distinct().Count() == 3, "初期の三系列");
        foreach (var i in treasures)
        {
            var entry = g.History.Single(e => e.ItemId == i.Id);
            var rumor = g.Rumors.Single(r => r.ItemId == i.Id);
            var site = g.Site(entry.SiteId)!;
            Check(g.MadeWonders.Contains(i.WonderId) && i.Rarity == Rarity.Unique && site.EndZ == i.Z &&
                entry.Year == i.Year && i.Year == site.Founded && entry.Text.Contains(i.Origin) &&
                rumor.SiteId == site.Id && rumor.Detail.Contains(i.Origin), "由来と配置");
        }
    }

    static void CheckCapacity()
    {
        var g = Fixture();
        Actor p = g.Player;
        var trader = new Actor { Role = Role.Merchant, X = 26, Y = 25, SiteId = g.Sites[0].Id };
        p.Gold = 500;
        for (int i = 0; i < 26; i++) p.Bag.Add(new Item { Kind = Kind.Weapon, Id = g.Id() });
        var salt = ItemDefinitions.Supply(g, "moonSalt");
        p.Bag.Add(salt);
        var bread = ItemDefinitions.Supply(g, "bread");
        bread.X = bread.Y = 25;
        g.Ground.Add(bread);
        Check(Society.StackCount(p) == 27 && !Society.Pickup(g, bread) && g.Ground.Contains(bread),
            "28種類目を拾えない");
        var extra = ItemDefinitions.Supply(g, "moonSalt");
        extra.X = extra.Y = 25;
        g.Ground.Add(extra);
        Check(Society.Pickup(g, extra) && Society.StackCount(p) == 27 &&
            Inventory.Stacks(p.Bag).Last().Count == 2, "同じ品の重ね持ち");
        var box = ItemDefinitions.Supply(g, "box");
        trader.Bag.Add(box);
        Check(!Society.Buy(g, trader, box) && p.Gold == 500 && trader.Bag.Contains(box), "満杯なら支払いなし");
        g.Sites[0].Tribute = salt.Name;
        Check(!Society.Buy(g, trader, box) && p.Bag.Contains(extra) && p.Bag.Contains(salt), "物々交換の取り消し");
        Check(Society.Drop(g, extra) && Society.Buy(g, trader, box) && !p.Bag.Contains(salt) &&
            Society.StackCount(p) == 27, "交換後の空き枠を使う");
        box.Contents.Add(ItemDefinitions.Supply(g, "pear"));
        Check(!Society.TakeOut(g, box, box.Contents[0]) && box.Contents.Count == 1, "満杯なら取り出さない");
        g.Sites[0].Tribute = "";
        Check(!Society.Sell(g, trader, box), "中身のある箱の売却禁止");
        Check(Society.StoreIn(g, box, p.Bag[0]) && Society.TakeOut(g, box, box.Contents[0]), "収納で枠を解放");
    }

    static void CheckContainers()
    {
        var g = Fixture();
        var p = g.Player;
        var dry = ItemDefinitions.Supply(g, "dryBag");
        var box = ItemDefinitions.Supply(g, "box");
        var book = ItemDefinitions.Supply(g, "healBook");
        var relic = Wonders.Create(g, Wonders.All.Values.First(d => d.Basis.Kind == Kind.Potion), 8);
        p.Bag.AddRange([dry, box, book, relic]);
        int load = Society.LoadGrams(p);
        Check(dry.Weight == 850 * MaterialDefinitions.All["sharkSkin"].WeightPercent / 100, "基準重量と倍率");
        Check(!Society.StoreIn(g, dry, dry) && !Society.StoreIn(g, box, dry), "容器の循環禁止");
        Check(Society.StoreIn(g, dry, book) && Society.StoreIn(g, dry, relic) &&
            !Inventory.Exposed(p, true).Contains(book) && Inventory.Exposed(p, false).Contains(book) &&
            !Inventory.Exposed(p, false).Contains(relic) && !Inventory.Destroy(p, relic), "耐水と唯一品の保護");
        Check(Society.LoadGrams(p) == load, "通常容器は中身が軽くならない");
        Check(Society.Drop(g, dry) && Society.LoadGrams(p) == box.Weight, "地面に置いた容器の重量");
        p.Z = 1;
        Check(!Society.TakeOut(g, dry, book), "別階からの出し入れ禁止");
        p.Z = 0;
        Check(Society.TakeOut(g, dry, book) && Society.StoreIn(g, box, book) &&
            Inventory.Exposed(p, true).Contains(book), "床の鞄と木箱の間の移動");
        Check(Inventory.Destroy(p, book) && box.Contents.Count == 0, "中身だけを破壊");
        p.Armor = new Item { Kind = Kind.Armor, Weight = 65000 };
        Check(Society.LoadGrams(p) == 65000 + box.Weight && Sim.Speed(p) < 40, "装備込みの過積載");
        string path = Path.Combine(Path.GetTempPath(), $"resanagia-bag-{Guid.NewGuid():N}.lor");
        try
        {
            var store = new Store(path);
            store.Save(g);
            var loaded = store.Load();
            var container = loaded.Ground.Single(i => i.Id == dry.Id);
            Check(container.Waterproof && container.Contents.Single().WonderId == relic.WonderId &&
                Society.TakeOut(loaded, container, container.Contents[0]) &&
                loaded.Player.Bag.Any(i => i.Id == relic.Id), "収納状態の保存と復元");
        }
        finally { File.Delete(path); File.Delete(path + ".tmp"); }
    }

    static void CheckWonders()
    {
        var rules = Wonders.All;
        Check(rules.Count > 300, "効能の組み合わせ数");
        HashSet<string> effects = [];
        foreach (var rule in rules.Values)
        {
            var g = Fixture();
            var p = g.Player;
            var item = Wonders.Create(g, rule, 5);
            p.Bag.Add(item);
            Check(effects.Add(Society.Describe(item)), "同じ効能の重複 " + rule.Id);
            if (item.Kind == Kind.Potion)
            {
                p.Mp = 0;
                p.Hp[1] = 4;
                Check(Society.Use(g, item) && Society.Use(g, item) && p.Bag.Contains(item), "尽きない薬");
                if (Wonders.NeedsHealing(item)) Check(p.Hp[1] > 4, "治療の霊薬");
                continue;
            }
            if (item.Kind == Kind.Container)
            {
                var cargo = new Item { Weight = 1000, Kind = rule.Favored!.Value, Id = g.Id() };
                p.Bag.Add(cargo);
                Check(Society.StoreIn(g, item, cargo) && Inventory.Mass(item) < item.Weight + cargo.Weight &&
                    Inventory.Mass(item) > item.Weight, "鞄の軽量化");
                for (int n = 0; n < 72; n++) Wonders.Tick(g);
                Check(item.WonderCharge == 0 && g.Messages.Count > 0, "鞄の祝福");
                continue;
            }

            switch (rule.When)
            {
                case Wonders.Window.Rest: p.Sleep = 1; break;
                case Wonders.Window.Night: g.Minute = 0; break;
                case Wonders.Window.Winter: g.Day = 101; break;
                case Wonders.Window.Summer: g.Day = 35; break;
                case Wonders.Window.Above: p.Z = 1; break;
                case Wonders.Window.Underground: p.Z = -1; break;
                case Wonders.Window.Journey: g.Actors.Add(new Actor { Companion = true, X = 25, Y = 24 }); break;
                case Wonders.Window.Wilderness: g.At(25, 25).SiteId = 0; break;
            }
            Check(Society.Use(g, item) && item.WonderPaused, "巻物の一時停止");
            Wonders.Tick(g);
            Check(item.WonderCharge == 0 && Society.Use(g, item), "巻物の再開");
            for (int n = 0; n < 48; n++) Wonders.Tick(g);
            Check(p.Bag.Count == 2 && p.Bag.Last().BaseId == rule.Product!.Id, "巻物の産出 " + rule.Id);
        }
    }
}
