namespace Resanagia;

internal static partial class Workstations
{
    internal static IEnumerable<WorkshopPart> ForShop(Facility use) =>
        Workshop.Benches.Values.Where(b => b.Shops!.Contains(use));

    // During the first 500 years buildings can receive new furnishings before
    // shops open. Keep the three entrance squares and a place for each bench.
    internal static bool RoomForDecor(Game g, Site town, Facility use)
    {
        if (g.MarketsReady) return true;
        int count = ForShop(use).Count();
        return count == 0 || g.Cells(town, 0).Where(c => c.Tile.Facility == use &&
            c.Tile.Terrain == Terrain.Floor && Heritage.At(g, c.X, c.Y, 0) == null).Skip(3 + count).Any();
    }

    // Fit out the premises only when they first open. Restocking merchandise
    // must never recreate a workbench that was stolen or destroyed.
    internal static void FitShop(Game g, Site site, Actor owner)
    {
        var benches = ForShop(owner.Facility).ToArray();
        if (benches.Length == 0) return;
        int z = owner.HomeZ;
        bool tower = site.Kind == SiteKind.Tower;
        bool Entrance(int x, int y)
        {
            for (int v = y - 1; v <= y + 1; v++)
                for (int u = x - 1; u <= x + 1; u++)
                    if (g.At(u, v, z).Terrain == Terrain.Door) return true;
            return false;
        }
        var spaces = g.Cells(site, z).Where(c => (tower || c.Tile.Facility == owner.Facility) &&
            c.Tile is { Terrain: Terrain.Floor, ShelfId: 0, BoardId: 0, BandId: 0, FaithAltar: null,
                Up: false, Down: false, Pillar: null, Trap: null, SecretDoor: false, Flood: null } &&
            Heritage.At(g, c.X, c.Y, z) == null && Construction.At(g, c.X, c.Y, z) == null &&
            !g.At(c.X, c.Y, z + 1).Open)
            .OrderBy(c => tower ? owner.Distance(c.X, c.Y) : -owner.Distance(c.X, c.Y));
        int index = 0;
        foreach (var (x, y, _) in spaces)
        {
            if (!tower && Entrance(x, y) || g.Player.Distance(x, y, z) == 0 || g.Occupant(x, y, z) != null ||
                tower && g.Ground.Any(i => i.X == x && i.Y == y && i.Z == z)) continue;
            Install(g, benches[index].Create(g), x, y, z, 0, owner.Id);
            if (++index == benches.Length) break;
        }
    }

    internal static void TransferShop(Game g, int ownerId, int newOwnerId)
    {
        foreach (var furniture in g.Furnishings.Values)
            if (furniture.ShopOwnerId == ownerId) furniture.ShopOwnerId = newOwnerId;
    }
}
