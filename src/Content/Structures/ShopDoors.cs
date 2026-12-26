namespace Resanagia;

public partial class Game
{
    public bool AfterClosing;
    public HashSet<int> PendingShopLocks = [];
}

internal static partial class Doors
{
    // Keep shop hours in step with the daytime merchants' sleeping hours.
    internal static bool AfterHours(Game g) => g.Minute is >= 1320 or < 360;
    internal static bool ShopClosed(Game g, Actor merchant) => Markets.Fixed(merchant) && AfterHours(g);

    internal static void RegisterShop(Game g, Actor owner)
    {
        if (owner.Shop is not { DoorX: >= 0 } shop) return;
        var tile = g.At(shop.DoorX, shop.DoorY, shop.Z);
        tile.DoorShopId = owner.Id;
        tile.DoorOpen = true;
        tile.DoorLocked = false;
        RequestLock(g, tile);
    }

    internal static void TransferShop(Game g, Actor owner, int successor)
    {
        if (owner.Shop is not { DoorX: >= 0 } shop) return;
        g.PendingShopLocks.Remove(owner.Id);
        var tile = g.At(shop.DoorX, shop.DoorY, shop.Z);
        if (tile.DoorShopId != owner.Id) return;
        tile.DoorShopId = successor;
        if (successor == 0) tile.DoorLocked = false;
        else if (!tile.DoorLocked) RequestLock(g, tile);
    }

    internal static void RequestLock(Game g, Tile tile, Actor? opener = null)
    {
        if (tile.DoorShopId == 0 || !AfterHours(g)) return;
        g.PendingShopLocks.Add(tile.DoorShopId);
        // Opening a door costs an NPC one action. Allow its next movement attempt.
        if (opener != null && opener != g.Player && g.Actors.Find(a => a.Id == tile.DoorShopId)?.Shop is { } shop)
            shop.DoorHoldUntil = Math.Max(shop.DoorHoldUntil, g.Turn + 1 + 99 / Sim.Speed(opener));
    }

    static void SetShopDoor(Game g, Actor owner, bool close, HashSet<long>? occupied = null)
    {
        if (owner.Shop is not { DoorX: >= 0 } shop || !owner.Alive) return;
        int x = shop.DoorX, y = shop.DoorY, z = shop.Z;
        var tile = g.At(x, y, z);
        if (tile.Terrain != Terrain.Door || tile.DoorShopId != owner.Id) return;
        if (close && (shop.DoorHoldUntil > g.Turn && tile.DoorOpen || g.Player.Distance(x, y, z) == 0 ||
            tile.DoorOpen && g.Player.Distance(x, y, z) == 1 && Markets.InsideShop(g, owner) ||
            (occupied?.Contains(Game.Index(x, y, z)) ?? g.Occupant(x, y, z) != null)))
        {
            RequestLock(g, tile);
            return;
        }
        tile.DoorLocked = close;
        tile.DoorOpen = !close;
    }

    internal static void StoreHours(Game g)
    {
        bool close = AfterHours(g);
        if (close != g.AfterClosing)
        {
            g.AfterClosing = close;
            g.PendingShopLocks.Clear();
            // One occupancy scan for all shops. Never close on a creature.
            var occupied = close ? g.Actors.Where(a => a.Alive).Select(a => Game.Index(a.X, a.Y, a.Z)).ToHashSet() : null;
            foreach (var owner in g.Actors)
                if (Markets.Fixed(owner)) SetShopDoor(g, owner, close, occupied);
        }
        else if (close && g.PendingShopLocks.Count != 0)
        {
            foreach (int id in g.PendingShopLocks.ToArray())
            {
                g.PendingShopLocks.Remove(id);
                if (g.Actors.Find(a => a.Id == id) is { } owner) SetShopDoor(g, owner, true);
            }
        }
    }
}
