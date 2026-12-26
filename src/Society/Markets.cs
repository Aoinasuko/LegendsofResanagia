namespace Resanagia;

public partial class Tile
{
    // A shelf belongs to the shopkeeper. The doorway has its own ownership field.
    public int ShelfId;
}

public partial class Item
{
    // The same instance moves between shelf, shopper and caravan. ShopId is
    // cleared on checkout, not on taking the item off its shelf.
    public int ShopId;
    public bool Stolen, ShopMade;
}

public sealed class Shopfront
{
    public int X, Y, Z, NextDelivery;
    public int DoorX = -1, DoorY;
    public long DoorHoldUntil;
}

public partial class Actor
{
    public Shopfront? Shop;
}

public partial class Game
{
    public bool MarketsReady;
}

internal static partial class Markets
{
    public static bool Fixed(Actor a) => a.Shop != null && a.Role == Role.Merchant && a.CaravanId == 0;
    public static bool Unpaid(Item item) => item.ShopId != 0;
    public static string Tag(Item item) => Unpaid(item) ? Loc.T("Text.Markets.Tag.01") : item.Stolen ? Loc.T("Text.Markets.Tag.02") : "";
    public static int Date(Game g) => g.Year * 120 + g.Day;

    static bool LocalTrader(Actor a) => a.Role == Role.Merchant && a.CaravanId == 0 &&
        a.Facility is Facility.Smith or Facility.Magic or Facility.Market or Facility.Tavern;

    public static void Generate(Game g)
    {
        g.MarketsReady = true;
        foreach (var merchant in g.Actors.Where(LocalTrader)) Open(g, merchant, generating: true);
    }

    public static IEnumerable<Item> Stock(Game g, Actor merchant) =>
        Fixed(merchant) ? g.Ground.Where(i => i.ShopId == merchant.Id) : merchant.Bag;

    public static void Display(Game g, Actor merchant, Item item)
    {
        item.Egg = null; // Eggs sold for food cannot hatch after purchase.
        if (merchant.Shop is not { } shelf) { merchant.Bag.Add(item); return; }
        item.ShopId = merchant.Id;
        (item.X, item.Y, item.Z) = (shelf.X, shelf.Y, shelf.Z);
        g.Ground.Add(item);
    }

    static (int X, int Y, int DoorX, int DoorY) Counter(Game g, Actor merchant, Site site)
    {
        // A passing animal can be standing in the doorway when a new village
        // is founded. Keep the actual threshold available even in that case.
        var cells = g.Cells(site, merchant.HomeZ).Where(c =>
            (site.Kind == SiteKind.Tower || merchant.Distance(c.X, c.Y) == 1) && c.Tile.Pillar == null && c.Tile.ShelfId == 0 &&
            !c.Tile.Up && !c.Tile.Down && !g.At(c.X, c.Y, merchant.HomeZ + 1).Open &&
            (c.Tile.Terrain == Terrain.Door || c.Tile.Terrain == Terrain.Floor &&
             (site.Kind != SiteKind.Tower || g.Occupant(c.X, c.Y, merchant.HomeZ) == null))).ToList();
        if (site.Kind == SiteKind.Tower)
        {
            // A tower wizard leaves the landing and the holes between floors clear.
            var spot = cells.Where(c => c.Tile.Terrain == Terrain.Floor).MinBy(c => merchant.Distance(c.X, c.Y));
            return (spot.X, spot.Y, -1, 0);
        }
        var door = cells.First(c => c.Tile.Terrain == Terrain.Door &&
            Math.Abs(c.X - merchant.HomeX) + Math.Abs(c.Y - merchant.HomeY) == 1);
        // In a tavern the recruit and the informant both need a seat at the front.
        // Put the goods behind the keeper instead of cutting a seat into the wall.
        var inside = cells.Where(c => c.Tile.Facility == merchant.Facility &&
            c.Tile.BoardId == 0 && Heritage.At(g, c.X, c.Y, merchant.HomeZ) == null &&
            Construction.At(g, c.X, c.Y, merchant.HomeZ) == null &&
            Math.Max(Math.Abs(c.X - door.X), Math.Abs(c.Y - door.Y)) == (merchant.Facility == Facility.Tavern ? 2 : 1))
            .OrderBy(c => g.Occupant(c.X, c.Y, merchant.HomeZ) != null).FirstOrDefault();
        // A bystander may occupy a reserved square, but the shelf is permanent.
        // Fall back to the keeper's indoor post, never to the door itself.
        return inside.Tile == null ? (merchant.HomeX, merchant.HomeY, door.X, door.Y) : (inside.X, inside.Y, door.X, door.Y);
    }

    public static void Open(Game g, Actor merchant, bool generating = false)
    {
        if (!merchant.Alive || !LocalTrader(merchant) || merchant.Shop != null ||
            g.Site(merchant.SiteId) is not { } town) return;
        var (x, y, doorX, doorY) = Counter(g, merchant, town);
        var shelf = merchant.Shop = new Shopfront { X = x, Y = y, Z = merchant.HomeZ, DoorX = doorX, DoorY = doorY };
        Doors.RegisterShop(g, merchant);
        g.At(x, y, shelf.Z).ShelfId = merchant.Id;
        if (!generating) MartialArts.Restock(g, merchant);
        Receive(g, merchant, shelf, true);
        Workstations.FitShop(g, town, merchant);
    }

    static void Receive(Game g, Actor merchant, Shopfront shelf, bool opening)
    {
        int day = Date(g);
        var rng = new Random(unchecked(g.Seed * 59 + 1889 * merchant.Id + day * 7841));
        shelf.NextDelivery = day + StockRules.Interval(rng, merchant);
        uint state = g.State;
        // Initial stock is already in the merchant's bag after world generation.
        // Later deliveries must leave their personal belongings untouched.
        var personal = opening ? [] : merchant.Bag;
        if (!opening) merchant.Bag = [];
        try
        {
            g.State = (uint)rng.Next() | 1u;
            if (!opening) Society.Restock(g, merchant);
            switch (merchant.Facility)
            {
                case Facility.Smith: Arrows.Stock(g, merchant); break;
                case Facility.Magic: Spellcraft.AddStock(g, merchant, rng); break;
                case Facility.Market: FieldGoods.Stock(g, merchant); break;
            }
            if (merchant.Facility is Facility.Market or Facility.Tavern) Cooking.Stock(g, merchant);
            Smithing.Stock(g, merchant, rng);
            StockRules.Stock(g, merchant, day);
            if (merchant.Facility == Facility.Market) Farming.Stock(g, merchant, rng);
            Discipline.Stock(g, merchant, rng);
            if (merchant.Facility == Facility.Magic) Wands.Stock(g, merchant, rng);
            Restoration.Stock(g, merchant);
            if (!opening) MartialArts.Restock(g, merchant);
            if (ModHooks.Active) ModHooks.Delivery(g, merchant, opening);
            // A delivery replaces unsold workshop stock, never traded goods,
            // regional designs, unique items or goods already held by the player.
            if (!opening) g.Ground.RemoveAll(i => i.ShopId == merchant.Id && i.ShopMade);
            foreach (var item in merchant.Bag)
            {
                ItemKnowledge.Track(g, item);
                ItemLevels.Merchandise(merchant, item);
                // Roll once per new piece, never on return, checkout or resale.
                if (!Journals.IsPage(item) && item.Kind is Kind.Weapon or Kind.Armor or Kind.Potion or Kind.Book or Kind.Scroll or Kind.Wand)
                {
                    item.Identified = WorldGen.Sample(g.Seed, merchant.Id, item.Id) % 100 >= StockRules.Unknown;
                    if (!item.Identified && (item.Appearance.Length == 0 || item.Appearance == item.Name))
                        item.Appearance = item.Kind switch
                        {
                            Kind.Potion => "封をした小瓶",
                            Kind.Book => "古びた魔法書",
                            Kind.Scroll => "古びた巻物",
                            Kind.Weapon => "銘の読めない武器",
                            _ => "銘の読めない防具"
                        };
                }
                item.ShopMade = item.DiscoveryId == 0 && item.Rarity != Rarity.Unique;
                Display(g, merchant, item);
            }
        }
        finally
        {
            merchant.Bag = personal;
            g.State = state;
        }
    }

    public static void Day(Game g)
    {
        if (!g.MarketsReady) return;
        int today = Date(g);
        foreach (var merchant in g.Actors)
        {
            if (!merchant.Alive || !Fixed(merchant) || merchant.Shop is not { } shelf ||
                today < shelf.NextDelivery || merchant.Detained) continue;
            Receive(g, merchant, shelf, false);
            if (g.Player.Distance(shelf.X, shelf.Y, shelf.Z) <= 5) g.Log(Loc.T("Log.Markets.Day.01", merchant.DisplayName(g)));
        }
    }

    internal static bool InsideShop(Game g, Actor merchant) =>
        InsideShop(g, merchant, g.Player.X, g.Player.Y, g.Player.Z);

    internal static bool InsideShop(Game g, Actor merchant, int x, int y, int z)
    {
        if (merchant.Shop is not { } shelf || z != shelf.Z) return false;
        var here = g.At(x, y, z);
        if (here.SiteId != merchant.SiteId) return false;
        if (g.Site(merchant.SiteId)?.Kind == SiteKind.Tower) return true;
        return here.ShelfId == merchant.Id || here.Facility == merchant.Facility ||
            here.Terrain == Terrain.Door && Math.Abs(x - merchant.HomeX) + Math.Abs(y - merchant.HomeY) == 1;
    }

    public static bool Return(Game g, Item item)
    {
        if (!Unpaid(item) || !g.Player.Bag.Contains(item)) return false;
        var owner = g.Actors.Find(a => a.Id == item.ShopId);
        if (owner == null || !owner.Alive || !InsideShop(g, owner)) return false;
        g.Player.Bag.Remove(item);
        Display(g, owner, item);
        g.Log(Loc.T("Log.Markets.Return.01", item.Label));
        return true;
    }

    static void Alarm(Game g, int siteId, Actor? owner, string cause)
    {
        var p = g.Player;
        int guards = 0;
        foreach (var a in g.Actors)
        {
            if (!a.Alive || a.Companion || a.Detained || a.SiteId != siteId || a.CaravanId != 0 ||
                a != owner && a.Role != Role.Guard) continue;
            if (a.Role == Role.Guard) guards++;
            a.Hostile = true;
            a.Affinity = -100;
            a.Alert = 36;
            a.Sleep = 0;
            a.Pursuit = new Sighting(p.Id, p.X, p.Y, p.Z, g.Turn);
        }
        if (owner is { Alive: true }) g.Log(Loc.T("Log.Markets.Alarm.01", owner.DisplayName(g), cause));
        if (guards > 0) g.Log(Loc.T("Log.Markets.Alarm.02", guards));
    }

    static void Theft(Game g, int id)
    {
        foreach (var item in g.Player.Bag.Where(i => i.ShopId == id))
        {
            item.Stolen = true;
            item.ShopId = 0;
            item.ShopMade = false;
        }
    }

    public static void Moved(Game g)
    {
        foreach (int id in g.Player.Bag.Where(Unpaid).Select(i => i.ShopId).Distinct().ToArray())
        {
            var merchant = g.Actors.Find(a => a.Id == id);
            if (merchant is { Alive: true } && InsideShop(g, merchant)) continue;
            Theft(g, id);
            g.Log(Loc.T("Log.Markets.Moved.01"));
            if (merchant != null) Alarm(g, merchant.SiteId, merchant, Loc.T("Log.Markets.Moved.02"));
        }
    }

    public static void BreakPillar(Game g, Tile t)
    {
        if (g.Site(t.SiteId) is not { } site || !site.IsTown && site.Kind != SiteKind.Tower) return;
        var owner = g.Actors.Find(a => a.Alive && Fixed(a) && a.SiteId == site.Id &&
            (site.Kind == SiteKind.Tower || a.Facility == t.Facility));
        Alarm(g, site.Id, owner, Loc.T("Log.Markets.BreakPillar.01"));
    }

    public static bool BreakWall(Game g, int dx, int dy)
    {
        var p = g.Player;
        int x = p.X + dx, y = p.Y + dy;
        if (Math.Max(Math.Abs(dx), Math.Abs(dy)) != 1 || !g.Inside(x, y, p.Z)) return false;
        if (Construction.At(g, x, y, p.Z) != null)
        {
            g.Log(Loc.T("Log.Markets.BreakWall.01"));
            return false;
        }
        var wall = g.At(x, y, p.Z);
        if (wall.Terrain != Terrain.Wall || g.Site(wall.SiteId) is not { } site ||
            !site.IsTown && site.Kind != SiteKind.Tower)
        {
            g.Log(Loc.T("Log.Markets.BreakWall.02"));
            return false;
        }
        bool Borders(Facility facility)
        {
            // Include the corners of the building, diagonally next to its room.
            for (int yy = y - 1; yy <= y + 1; yy++)
                for (int xx = x - 1; xx <= x + 1; xx++)
                    if (g.At(xx, yy, p.Z).Facility == facility) return true;
            return false;
        }
        var owner = g.Actors.Find(a => a.Alive && Fixed(a) && a.SiteId == site.Id &&
            (site.Kind == SiteKind.Tower || a.HomeZ == p.Z && Borders(a.Facility)));
        bool fence = wall.WoodFence;
        wall.WoodFence = false;
        wall.Terrain = fence ? Terrain.Ground : Terrain.Floor;
        g.Log(Loc.T(fence ? "Palisade.Broken" : "Log.Markets.BreakWall.03"));
        Alarm(g, site.Id, owner, Loc.T(fence ? "Palisade.Alarm" : "Log.Markets.BreakWall.04"));
        Stability.Changed(g, x, y, p.Z);
        return true;
    }

    public static void OnDeath(Game g, Actor victim)
    {
        if (victim == g.Player)
        {
            foreach (var item in victim.Bag.Where(Unpaid).ToList()) Return(g, item);
            return;
        }
        Close(g, victim, g.Raids.Contains(victim.SiteId));
    }

    static void Close(Game g, Actor victim, bool abandoned)
    {
        if (victim.Shop is not { } shelf) return;
        Theft(g, victim.Id);
        g.At(shelf.X, shelf.Y, shelf.Z).ShelfId = 0;
        Doors.TransferShop(g, victim, 0);
        Workstations.TransferShop(g, victim.Id, 0);
        foreach (var item in g.Ground.Where(i => i.ShopId == victim.Id))
        {
            item.ShopId = 0;
            // The keeper can die before the last guard falls. Unclaimed
            // stock still on the floor then shares the fate of the town.
            item.ShopMade = abandoned;
        }
        victim.Shop = null;
    }

    static bool TradeAllowed(Game g, Actor caravan, Actor merchant) =>
        caravan is { Alive: true, Unconscious: false, Role: Role.Merchant, CaravanId: not 0 } &&
        merchant.Alive && !merchant.Unconscious && Fixed(merchant) && !merchant.Detained && !merchant.Hostile &&
        !Doors.ShopClosed(g, merchant) && g.Site(merchant.SiteId)?.Tribute == "";

    // Caravan trades transfer the actual item. No new item or recipe is created.
    public static bool BuyFromShop(Game g, Actor caravan, Actor merchant, Item item)
    {
        if (!TradeAllowed(g, caravan, merchant) || item.ShopId != merchant.Id || item.Stolen) return false;
        int price = Math.Max(1, item.Price);
        if (caravan.Gold < price || !g.Ground.Remove(item)) return false;
        caravan.Gold -= price;
        merchant.Gold += price;
        item.ShopId = 0;
        item.ShopMade = false;
        caravan.Bag.Add(item);
        if (ModHooks.Active) ModHooks.Traded(g, caravan, merchant, item, TradeEvent.CaravanPurchase);
        return true;
    }

    public static bool SellToShop(Game g, Actor caravan, Actor merchant, Item item)
    {
        if (!TradeAllowed(g, caravan, merchant) || item.Stolen || Unpaid(item) || item.Kind == Kind.Blood ||
            item.Contents.Count > 0 || JusticeRules.Prohibited(g, merchant, item) || !caravan.Bag.Remove(item)) return false;
        int price = Math.Max(1, item.Price);
        caravan.Gold += price;
        merchant.Gold -= Math.Min(merchant.Gold, price);
        Display(g, merchant, item);
        if (ModHooks.Active) ModHooks.Traded(g, caravan, merchant, item, TradeEvent.CaravanSale);
        return true;
    }
}

public static partial class Society
{
    public static bool Pay(Game g, Actor merchant, Item? selected = null)
    {
        if (Doors.ShopClosed(g, merchant)) return Fail(g, Loc.T("ShopHours.Closed"));
        if (Justice.Refuses(g, merchant)) return Fail(g, Loc.T("Log.Markets.Pay.01"));
        var p = g.Player;
        if (!Markets.Fixed(merchant) || merchant.Detained || !CanSpeak(g, merchant)) return false;
        var order = p.Bag.Where(i => i.ShopId == merchant.Id && (selected == null || selected == i)).ToList();
        if (order.Count == 0) return Fail(g, Loc.T("Log.Markets.Pay.02"));
        string paid;
        if (Tribute(g, merchant) is { Length: > 0 } tribute)
        {
            int units = order.Sum(Units);
            var payment = p.Bag.Where(i => i.Kind == Kind.Material && !i.Stolen && !Markets.Unpaid(i) && i.Name == tribute)
                .Take(units).ToList();
            if (payment.Count < units) return Fail(g, Loc.T("Log.Markets.Pay.03", tribute, units));
            foreach (var item in payment) p.Bag.Remove(item);
            paid = $"{tribute} × {units}";
        }
        else
        {
            int price = order.Sum(i => Price(g, merchant, i));
            if (p.Gold < price) return Fail(g, Loc.T("Log.Markets.Pay.04", price));
            p.Gold -= price;
            merchant.Gold += price;
            paid = $"{price} G";
        }
        foreach (var item in order)
        {
            item.ShopId = 0;
            item.ShopMade = false;
            if (Smithing.IsBench(item)) BaseKnowledge.Learn(p, item);
            if (item.Rarity == Rarity.Unique) Archive(g, item);
        }
        PractiseTrade(g);
        if (ModHooks.Active)
            foreach (var item in order) ModHooks.Traded(g, p, merchant, item, TradeEvent.Purchase);
        g.Log(Loc.T("Log.Markets.Pay.05", merchant.DisplayName(g), paid, order.Count));
        return true;
    }

    internal static string Total(Game g, Actor merchant)
    {
        var order = g.Player.Bag.Where(i => i.ShopId == merchant.Id);
        return Tribute(g, merchant) is { Length: > 0 } tribute ? $"{tribute} × {order.Sum(Units)}" :
            $"{order.Sum(i => Price(g, merchant, i))} G";
    }
}
