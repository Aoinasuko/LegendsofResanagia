namespace Resanagia;

// Exercises cross-system invariants against a live generated world. Does not use
// the save path or the player's active session.
internal static class SocietyChecks
{
    static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException("Society: " + message);
    }

    public static void Run()
    {
        var g = new Game { Seed = 240118 };
        WorldGen.Generate(g);
        Society.Generate(g);
        Sim.Spawn(g);
        Society.SeedRumors(g);
        Actor p = g.Player;
        p.Id = g.Id();
        Society.StartingKit(g);
        Site home = g.Sites.First(s => s.IsTown);
        void Approach(Actor a) { p.X = a.X - 1; p.Y = a.Y; p.Z = a.Z; }
        bool Pick(Item i)
        {
            (p.X, p.Y, p.Z) = (i.X, i.Y, i.Z);
            return Society.Pickup(g, i);
        }
        Require(g.Catalog.Count == 200 && g.Catalog.All(i =>
            i.Year is >= 1 and <= 500 && i.Recipe.Length > 0 && i.Rarity != Rarity.Unique),
            "工房の製法と年次");
        Require(g.Catalog.Any(i => i.Rarity == Rarity.Legendary), "伝説級の発明");
        Require(g.Catalog.Where(i => i.Rarity == Rarity.Legendary).All(i =>
            g.Ground.Any(item => item.Name == i.Name && item.Id != i.Id)), "伝説級の現物");
        var wizard = g.Actors.First(a => a.Knowledge == 3 && a.Facility == Facility.Magic &&
            g.Site(a.SiteId)?.Kind == SiteKind.Tower);
        Require(wizard.Z > 0 && wizard.HomeZ == wizard.Z && g.Site(wizard.SiteId)?.EndZ == wizard.Z,
            "塔最上階の魔術師");
        foreach (var a in g.Actors.Where(a => a.Role is Role.Captive or Role.Merchant && a.Z != 0))
        {
            Require(WorldGen.CanBlock(g, g.Site(a.SiteId)!, a.X, a.Y, a.Z), "人物が階段や通路を塞いでいる");
            Require(!g.At(a.X, a.Y, a.Z + 1).Open, "落下先の人物");
        }
        foreach (var item in g.Ground)
        {
            var t = g.At(item.X, item.Y, item.Z);
            Require(t.Walkable && !t.Up && !t.Down && !g.At(item.X, item.Y, item.Z + 1).Open,
                "階段や吹き抜け、着地地点に宝がある");
            if (item.Rarity != Rarity.Unique) continue;
            var hint = g.Rumors.Single(r => r.ItemId == item.Id);
            Require(item.Z != 0 && item.Z == g.Site(t.SiteId)!.EndZ && hint.Z == item.Z &&
                hint.X == item.X && hint.Y == item.Y && hint.SiteId == t.SiteId, "唯一品の階層と手掛かり");
        }
        var people = g.Actors.Where(a => a.CaravanId == 0 && a.BandId == 0 && a.Role is Role.Merchant or Role.Resident or Role.Guard or Role.Recruit).ToList();
        Require(people.Count == people.Select(a => a.Name).Distinct().Count(), "住民の同名衝突");
        var townsfolk = people.Where(a => a.SiteId == home.Id).ToList();
        Require(Enum.GetValues<Facility>().Skip(1).All(f => townsfolk.Any(a => a.Facility == f)), "街の施設");
        foreach (var town in g.Sites.Where(s => s.IsTown))
        {
            var floor = g.Cells(town, 0).ToArray();
            var staff = people.Where(a => a.SiteId == town.Id).ToList();
            Require(staff.All(a => a.Z == 0 && g.At(a.X, a.Y).Facility == a.Facility), "実在しない施設の職員");
            Require(floor.Where(c => c.Tile.Facility != Facility.None)
                .All(c => staff.Any(a => a.Facility == c.Tile.Facility)), "職員のいない施設");
            Require(staff.Where(a => a.Role is Role.Merchant or Role.Recruit)
                .All(a => floor.Any(c => c.Tile.Terrain == Terrain.Door && a.Distance(c.X, c.Y, 0) == 1)), "店の入口からの会話");
        }
        var dragon = g.Rumors.First();
        Require(g.Actors.Single(a => a.Role == Role.Boss).Id == dragon.ActorId, "竜の情報源");
        Require(dragon.Z < 0 && g.Site(dragon.SiteId)?.MinZ == dragon.Z, "竜のいる最深部");
        for (int j = 0; j < 3; j++)
        {
            Actor a = townsfolk[j];
            Approach(a);
            a.Knowledge = 1;
            Require(Society.Talk(g, a) && dragon.Level == j + 1, "複数人の知識");
            Society.Talk(g, a);
            Require(dragon.Level == j + 1 && dragon.Sources.Count == j + 1, "証言の重複排除");
        }
        Require(RumorShowsFloor(), "地表の入口と目的階");
        bool RumorShowsFloor()
        {
            string text = Society.RumorText(g, dragon);
            var entrance = g.Site(dragon.SiteId)!;
            return text.Contains(entrance.Name) && text.Contains("地表の階段") && text.Contains(Game.LevelName(dragon.Z))
                && !text.Contains($"({entrance.X},{entrance.Y})") && !text.Contains($"({dragon.X},{dragon.Y})");
        }
        var mage = townsfolk.Single(a => a.Facility == Facility.Magic);
        Approach(mage);
        var book = Markets.Stock(g, mage).First(i => i.Kind == Kind.Book && i.Effect == "火矢");
        Require(Pick(book), "魔法書を棚から取る");
        int gold = p.Gold;
        p.Z = -1;
        Require(!Society.Talk(g, mage) && !Society.Buy(g, mage, book) && p.Gold == gold, "階をまたぐ会話や取引");
        p.Z = mage.Z;
        int price = !book.Identified ? 6 : Math.Max(1, book.Price * ((mage.Affinity >= 30 ? 80 : 100) - Talents.Discount(p)) / 100);
        Require(Talents.Level(p, Talent.交渉) == 2 && Society.Cost(g, mage, book) == $"{price}G" &&
            Society.Buy(g, mage, book) && p.Gold == gold - price && !Markets.Unpaid(book), "交渉上達後の金貨決済");
        if (!book.Identified)
            Require(Society.Identify(g, book, false), "未鑑定で購入した魔法書の鑑定");
        Require(Society.Use(g, book) && p.SpellRanks["火矢"] == book.Power &&
            Society.SpellPower(p) == Math.Max(1, book.Power + Stats.Delta(p, Stat.魔力) / 2 + Society.Bonus(p, "魔力")) &&
            p.Bag.Contains(book) && book.ReadsLeft == book.MaxReads - 1, "魔法書と装備補正、読了後の残り回数");
        Require(Society.Use(g, p.Bag.First(i => i.Effect == "鑑定")), "鑑定の習得");
        var relics = g.Ground.Where(i => i.Rarity == Rarity.Unique).ToList();
        Require(relics.Count == 13 && relics.DistinctBy(i => i.Name).Count() == 13, "唯一品の配置");
        var relic = relics.First();
        relic.Identified = false;
        p.X = relic.X; p.Y = relic.Y;
        Require(!Society.Pickup(g, relic) && g.Ground.Contains(relic), "別階からの拾得");
        p.Z = relic.Z;
        Require(Society.Pickup(g, relic) && !relic.NameKnown && !relic.Identified, "拾っただけでは未鑑定");
        Approach(wizard);
        p.Z = 0;
        Require(!Society.Identify(g, relic, false) && !relic.Identified, "別階の魔術師への依頼");
        p.Z = wizard.Z;
        Require(Society.Drop(g, relic) && relic.Z == p.Z && Society.Pickup(g, relic), "上階での投棄と拾得");
        Require(Society.Identify(g, relic, true) && p.Mp == p.MaxMp - 3 && Society.Use(g, relic), "魔法による鑑定");
        Require(g.Rumors.Single(r => r.ItemId == relic.Id).Obsolete, "不要な情報");
        Actor trader = townsfolk.Single(a => a.Facility == Facility.Market);
        var tribe = g.Sites.First(s => s.IsTown && s.Kind == SiteKind.Tribe);
        Approach(trader);
        var token = Markets.Stock(g, trader).First(i => i.Name == tribe.Tribute);
        Require(Pick(token) && Society.Buy(g, trader, token), "貢物の購入");
        Actor other = people.Single(a => a.SiteId == tribe.Id && a.Facility == Facility.Market);
        Approach(other);
        gold = p.Gold;
        var torch = Markets.Stock(g, other).First(i => i.Kind == Kind.Torch);
        Require(Pick(torch) && Society.Buy(g, other, torch)
            && !p.Bag.Contains(token) && p.Gold == gold, "物々交換");
        p.Gold = 35;
        Actor hire = townsfolk.First(a => a.Role == Role.Recruit);
        Actor captive = g.Actors.First(a => a.Role == Role.Captive);
        Actor pet = g.Actors.First(a => a.Role == Role.Animal);
        Approach(hire);
        Require(Society.Recruit(g, hire) && hire.Companion && p.Gold == 0, "傭兵");
        Approach(captive);
        Require(captive.Z < 0 && captive.Z == captive.HomeZ, "地下の捕虜");
        p.Z = 0;
        Require(!Society.Rescue(g, captive) && !captive.Companion, "別階の救出");
        p.Z = captive.Z;
        Require(Society.Rescue(g, captive) && captive.Companion, "捕虜");
        Approach(pet);
        for (int i = 0; i < 3 && !pet.Companion; i++) Society.Tame(g, pet);
        Require(pet.Companion, "動物の餌付け");
        Approach(captive);
        Society.OnDeath(g, p);
        Require(g.Ground.Count(i => i.Id == relic.Id) == 1 && relic.Z == captive.Z && p.Weapon == null && p.Armor == null
            && p.Bag.Count == 0, "世代交代時の唯一品の保持");
    }
}
