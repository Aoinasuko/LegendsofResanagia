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
        g.Actors.Any(a => a.Alive && !a.Detained && !a.Hostile && a.SiteId == id && Markets.Fixed(a));

    // Prefer separate routes across narrow bridges. Crossing at a junction is fine.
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

    internal static void LeaveCaravan(Game g, Actor member)
    {
        var party = g.Caravans.Find(c => c.Id == member.CaravanId);
        Detach(member);
        if (party == null) return;
        if (party.MerchantId == member.Id) Disband(g, party);
        else if (party.GuardId == member.Id) party.GuardId = 0;
        else if (party.HorseId == member.Id) party.HorseId = 0;
    }

    static void Disband(Game g, Caravan party)
    {
        g.Caravans.Remove(party);
        foreach (var a in g.Actors.Where(a => a.CaravanId == party.Id)) Detach(a);
    }

    static void Detach(Actor a)
    {
        a.CaravanId = 0;
        if (!a.Alive || a.Companion || a.Detained) return;
        (a.HomeX, a.HomeY, a.HomeZ) = (a.X, a.Y, a.Z);
        if (a.Role == Role.Animal) a.Description = Loc.T("Caravan.Stray");
    }

    sealed record Departure(RoadPoint Merchant, RoadPoint Guard, RoadPoint Horse, int Next, int Direction);

    // On a new world travellers can already be on their way. A replacement
    // must start on the main street of a living town at one end of the route.
    static Departure? Start(Game g, TradeWay way, int direction, bool onRoad)
    {
        int first = direction > 0 ? 0 : way.Points.Count - 1;
        var origin = g.Site(direction > 0 ? way.A : way.B)!;
        for (int next = first + direction; next >= 0 && next < way.Points.Count; next += direction)
        {
            var from = way.Points[next - direction];
            var to = way.Points[next];
            int length = from.Distance(to);
            if (onRoad && length < 22) continue;
            int radius = from.X == to.X ? origin.RadiusY : origin.RadiusX;
            int near = onRoad ? 17 : 5;
            int far = Math.Min(length, onRoad ? 34 : radius - 1);
            bool Ready(RoadPoint p) =>
                g.Player.Distance(p.X, p.Y, 0) > 3 &&
                (onRoad ? FreeRoad(g, p.X, p.Y) :
                    g.At(p.X, p.Y) is { Terrain: Terrain.Road, BoardId: 0 } tile && tile.SiteId == origin.Id) &&
                Available(g, p.X, p.Y);
            for (int offset = 0; offset <= far - near; offset++)
            {
                int step = onRoad ? near + offset : far - offset;
                var leader = from.Toward(to, step);
                var escort = from.Toward(to, step - 1);
                var pack = from.Toward(to, step - 2);
                if (Ready(leader) && Ready(escort) && Ready(pack))
                    return new(leader, escort, pack, next, direction);
            }
            if (!onRoad) break;
        }
        return null;
    }

    static void Dispatch(Game g, bool initial = false)
    {
        if (!g.MarketsReady) return;
        if (g.CaravanTarget < 0)
            g.CaravanTarget = ModApi.RandomFor(g, "Trade.Population", 0, 0)
                .Next(TradeRules.MinCaravans, TradeRules.Caravans + 1);

        // Detention, old age and the loss of a town can bypass combat deaths.
        var active = new Dictionary<int, int>();
        foreach (var member in g.Actors.Where(a => a.CaravanId != 0))
        {
            if (!member.Alive || member.Detained || member.Companion) Detach(member);
            else active.Add(member.Id, member.CaravanId);
        }
        foreach (var party in g.Caravans.ToArray())
        {
            var way = g.Ways[party.Way];
            if (active.GetValueOrDefault(party.MerchantId) != party.Id ||
                g.Site(way.A)?.IsTown != true || g.Site(way.B)?.IsTown != true)
            {
                Disband(g, party);
                continue;
            }
            if (active.GetValueOrDefault(party.HorseId) != party.Id) party.HorseId = 0;
            if (active.GetValueOrDefault(party.GuardId) != party.Id) party.GuardId = 0;
        }
        if (g.Caravans.Count >= g.CaravanTarget) return;

        var rng = ModApi.RandomFor(g, "Trade.Departures", g.Caravans.Count, Markets.Date(g));
        var routes = Enumerable.Range(0, g.Ways.Count).Where(i =>
        {
            var way = g.Ways[i];
            return way.Opened && way.Points.Count >= 2 && TradeTown(g, way.A) && TradeTown(g, way.B);
        });
        int[] order = (initial ? routes.OrderBy(i => g.Ways[i].A == g.Sites[0].Id ? 0 : 1)
            .ThenBy(i => g.Ways[i].Length) : routes.OrderBy(_ => rng.Next())).ToArray();

        // Prefer an independent corridor. In sparse networks try unused roads
        // first, then stagger departures on the least crowded remaining routes.
        bool independent = true;
        while (g.Caravans.Count < g.CaravanTarget)
        {
            int before = g.Caravans.Count;
            foreach (int index in order.OrderBy(i => g.Caravans.Count(c => c.Way == i)))
            {
                var way = g.Ways[index];
                if (independent && g.Caravans.Any(c => c.Way == index || Overlap(way, g.Ways[c.Way]))) continue;
                int direction = initial || rng.Next(2) == 0 ? 1 : -1;
                var start = initial && independent ? Start(g, way, 1, onRoad: true) : null;
                start ??= Start(g, way, direction, onRoad: false) ?? Start(g, way, -direction, onRoad: false);
                if (start == null) continue;
                Send(g, index, start);
                if (g.Caravans.Count >= g.CaravanTarget) return;
            }
            if (!independent && g.Caravans.Count == before) return;
            independent = false;
        }
    }

    static void Send(Game g, int index, Departure start)
    {
        var w = g.Ways[index];
        var party = new Caravan
        {
            Id = g.Id(), Way = index, Next = start.Next, Direction = start.Direction,
            RestUntil = g.Turn + g.Caravans.Count(c => c.Way == index) * Game.TurnsPerHour
        };
        var merchant = Wanderer(g, start.Merchant, Role.Merchant, "行商人", w.Name + "で各地の品を仕入れている。", caravan: party.Id);
        var guard = Wanderer(g, start.Guard, Role.Resident, "隊商の護衛", merchant.Name + "に雇われた。", caravan: party.Id);
        var horse = Wanderer(g, start.Horse, Role.Animal, "荷馬", merchant.Name + "の交易品を運んでいる。", caravan: party.Id);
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
            var item = pool[rng.Next(pool.Count)].MakeCopy(g, true);
            Gear.Enchant(g, item);
            ItemLevels.Merchandise(merchant, item);
            merchant.Bag.Add(item);
        }
        horse.Bag.Add(ItemDefinitions.Supply(g, ItemDefinitions.Tributes[rng.Next(ItemDefinitions.Tributes.Length)].Id));
    }

    // Select the outbound purchases before unloading, so a trader never buys
    // back the same cargo just unloaded. An imported item retains its original ID.
    internal static void Exchange(Game g, Caravan c, Actor trader, Actor? horse, Site town)
    {
        if (trader.Distance(town.X, town.Y, 0) > 5 || !town.IsTown || trader.Detained || Doors.AfterHours(g)) return;
        var rng = new Random(unchecked(g.Seed * 5569 + c.Id + c.Visits * 7927));
        var shops = g.Actors.Where(a => a.SiteId == town.Id && Markets.Fixed(a) && a.Alive && !a.Hostile && !a.Detained)
            .OrderBy(_ => rng.Next()).ToArray();
        if (shops.Length == 0) return;
        var purchase = shops.SelectMany(a => Markets.Stock(g, a).Where(i => i.Rarity != Rarity.Unique &&
            !i.Stolen && i.Identified && i.Price <= trader.Gold && i.Kind != Kind.Container)
            .OrderByDescending(i => TradeRules.Priority(g, town, trader, a, i)).ThenBy(_ => rng.Next()).Take(TradeRules.PerShop)
            .Select(i => (Shop: a, Item: i))).Take(TradeRules.Purchases).ToArray();
        if (horse != null)
        {
            trader.Bag.AddRange(horse.Bag);
            horse.Bag.Clear();
        }
        int sold = 0, bought = 0;
        foreach (var i in trader.Bag.Where(i => i.Rarity != Rarity.Unique && i.Contents.Count == 0).Take(TradeRules.Sales).ToList())
        {
            var department = TradeRules.Shop(g, town, i);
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
            g.Log(Loc.T("Log.Caravans.Exchange.01", trader.Name, town.Name, sold, bought));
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
            g.Log(Loc.T("Log.Caravans.Discuss.01", a.DisplayName(g), place));
        }
        c.RestUntil = Math.Max(c.RestUntil, g.Turn + 4);
        a.Affinity = Math.Min(100, a.Affinity + 2);
        return true;
    }
}
