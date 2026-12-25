namespace Resanagia;

public sealed class Caravan
{
    public int Id, Way, MerchantId, GuardId, HorseId, Next, Visits;
    public int Direction = 1;
    public long RestUntil;
}

internal static partial class Roads
{
    static bool TradeTown(Game g, int id) =>
        g.Site(id) is { IsTown: true, Tribute.Length: 0 } &&
        g.Actors.Any(a => a.Alive && a.SiteId == id && Markets.Fixed(a));

    // A pack train cannot safely pass a second train on a narrow bridge.
    // Dispatch to independent corridors, still allowing perpendicular crossings.
    static bool Overlap(TradeWay x, TradeWay y)
    {
        static bool Shared(int a, int b, int c, int d) =>
            Math.Min(Math.Max(a, b), Math.Max(c, d)) - Math.Max(Math.Min(a, b), Math.Min(c, d)) > 8;
        for (int i = 1; i < x.Points.Count; i++)
            for (int j = 1; j < y.Points.Count; j++)
            {
                var a = x.Points[i - 1];
                var b = x.Points[i];
                var c = y.Points[j - 1];
                var d = y.Points[j];
                if (a.X == b.X && c.X == d.X && a.X == c.X && Shared(a.Y, b.Y, c.Y, d.Y) ||
                    a.Y == b.Y && c.Y == d.Y && a.Y == c.Y && Shared(a.X, b.X, c.X, d.X)) return true;
            }
        return false;
    }

    static void Dispatch(Game g)
    {
        if (!g.MarketsReady) return;
        g.Caravans.RemoveAll(c => !g.Actors.Any(a => a.Id == c.MerchantId && a.CaravanId == c.Id && a.Alive));
        if (g.Caravans.Count >= 6) return;
        var ways = g.Ways.Where(w => w.Opened && TradeTown(g, w.A) && TradeTown(g, w.B))
            .OrderBy(w => w.A == g.Sites[0].Id ? 0 : 1).ThenBy(w => w.Length);
        foreach (var w in ways)
        {
            int index = g.Ways.IndexOf(w);
            if (g.Caravans.Any(c => c.Way == index || Overlap(w, g.Ways[c.Way]))) continue;
            int segment = Enumerable.Range(1, w.Points.Count - 1).FirstOrDefault(j => w.Points[j - 1].Distance(w.Points[j]) >= 22);
            if (segment < 1) continue;
            RoadPoint? start = null;
            RoadPoint? previous = null;
            RoadPoint? back = null;
            // Start an outgoing party where the player can meet it on the road,
            // without blocking a shop entrance or the initial town square.
            for (int j = 17; j <= 34; j++)
            {
                var a = w.Points[segment - 1];
                var b = w.Points[segment];
                if (a.Distance(b) < j || a.Distance(b) < 17) break;
                bool Ready(RoadPoint spot) => FreeRoad(g, spot.X, spot.Y) &&
                    Available(g, spot.X, spot.Y) && g.Player.Distance(spot.X, spot.Y, 0) > 3;
                var v = a.Toward(b, j);
                var u = a.Toward(b, j - 1);
                var t = a.Toward(b, j - 2);
                if (!Ready(v) || !Ready(u) || !Ready(t)) continue;
                (start, previous, back) = (v, u, t);
                break;
            }
            if (start == null) continue;
            var party = new Caravan { Id = g.Id(), Way = index, Next = segment };
            var merchant = Wanderer(g, start, Role.Merchant, "行商人", w.Name + "で各地の品を仕入れている。", caravan: party.Id);
            var guard = Wanderer(g, previous!, Role.Resident, "隊商の護衛", merchant.Name + "に雇われた。", caravan: party.Id);
            var horse = Wanderer(g, back!, Role.Animal, "荷馬", merchant.Name + "の交易品を運んでいる。", caravan: party.Id);
            party.MerchantId = merchant.Id;
            party.GuardId = guard.Id;
            party.HorseId = horse.Id;
            g.Caravans.Add(party);
            var rng = new Random(unchecked(g.Seed * 3271 + party.Id));
            merchant.Bag.Add(ItemDefinitions.Supply(g, "torch"));
            merchant.Bag.Add(ItemDefinitions.Supply(g, "rations"));
            foreach (var kind in new[] { Kind.Potion, Kind.Scroll, Kind.Weapon })
            {
                var pool = g.Catalog.Where(i => i.Kind == kind && i.Rarity == Rarity.Common).ToList();
                if (pool.Count == 0) continue;
                var item = pool[rng.Next(pool.Count)].MakeCopy(g.Id(), true);
                Gear.Enchant(g, item);
                ItemLevels.Merchandise(merchant, item);
                merchant.Bag.Add(item);
            }
            horse.Bag.Add(ItemDefinitions.Supply(g, ItemDefinitions.Tributes[rng.Next(ItemDefinitions.Tributes.Length)].Id));
            if (g.Caravans.Count >= 6) return;
        }
    }

    // Select the outbound purchases before unloading, so a trader never buys
    // back the same cargo just unloaded. An imported item retains its original ID.
    internal static void Exchange(Game g, Caravan c, Actor trader, Actor? horse, Site town)
    {
        if (trader.Distance(town.X, town.Y, 0) > 5 || !town.IsTown || trader.Detained) return;
        var rng = new Random(unchecked(g.Seed * 5569 + c.Id + c.Visits * 7927));
        var shops = g.Actors.Where(a => a.SiteId == town.Id && Markets.Fixed(a) && a.Alive && !a.Hostile && !a.Detained)
            .OrderBy(_ => rng.Next()).ToArray();
        if (shops.Length == 0) return;
        var purchase = shops.SelectMany(a => Markets.Stock(g, a).Where(i => i.Rarity != Rarity.Unique &&
            !i.Stolen && i.Identified && i.Price <= trader.Gold && i.Kind != Kind.Container)
            .OrderByDescending(i => i.DiscoveryId != 0).ThenBy(_ => rng.Next()).Take(2)
            .Select(i => (Shop: a, Item: i))).Take(5).ToArray();
        if (horse != null)
        {
            trader.Bag.AddRange(horse.Bag);
            horse.Bag.Clear();
        }
        int sold = 0, bought = 0;
        foreach (var i in trader.Bag.Where(i => i.Rarity != Rarity.Unique && i.Contents.Count == 0).Take(6).ToList())
        {
            var department = i.Kind switch
            {
                Kind.Book or Kind.Scroll or Kind.Wand => Facility.Magic,
                Kind.Weapon or Kind.Armor => Facility.Smith,
                _ => Facility.Market
            };
            var shop = shops.FirstOrDefault(a => a.Facility == department) ??
                shops.FirstOrDefault(a => a.Facility == Facility.Market) ?? shops[0];
            if (Markets.SellToShop(g, trader, shop, i)) sold++;
        }
        foreach (var order in purchase)
            if (Markets.BuyFromShop(g, trader, order.Shop, order.Item)) bought++;
        if (horse != null && trader.Bag.Count > 2)
        {
            var load = trader.Bag[^1];
            trader.Bag.Remove(load);
            horse.Bag.Add(load);
        }
        c.Visits++;
        if (Sim.CanSee(g, trader))
            g.Log($"{trader.Name}が{town.Name}で{sold}点を卸し、{bought}点を仕入れた。");
    }

    public static bool Discuss(Game g, Actor a)
    {
        var c = g.Caravans.Find(c => c.MerchantId == a.Id && c.Id == a.CaravanId);
        var p = g.Player;
        if (c == null || !a.Alive || a.Hostile || a.Detained || p.Distance(a) > 1) return false;
        var way = g.Ways[c.Way];
        foreach (var id in new[] { way.A, way.B })
        {
            if (g.Site(id) is not { IsTown: true } town) continue;
            town.Discovered = true;
            string place = g.At(p.X, p.Y).SiteId == town.Id || p.Distance(town.X, town.Y) == 0
                ? $"ここが{town.Name}だ" : $"{town.Name}はここから{Game.BearingFrom(p.X, p.Y, town.X, town.Y)}ほどだ";
            g.Log($"{a.DisplayName(g)}「{place}。地図に印をつけておくよ」");
        }
        c.RestUntil = Math.Max(c.RestUntil, g.Turn + 4);
        a.Affinity = Math.Min(100, a.Affinity + 2);
        return true;
    }
}
