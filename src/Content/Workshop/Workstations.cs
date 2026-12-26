namespace Resanagia;

internal static partial class Workstations
{
    // One physical item moves between the pack and a fixture. It never also
    // appears in Ground, where pickup would bypass shop ownership.
    internal static Furnishing Install(Game g, Item item, int x, int y, int z, int builderId, int shopOwnerId)
    {
        var tile = z == 0 ? g.Pin(x, y) : g.At(x, y, z);
        var f = new Furnishing
        {
            PlanId = item.BaseId, MaterialId = item.MaterialId, X = x, Y = y, Z = z,
            Original = tile.Terrain, BuilderId = builderId, ShopOwnerId = shopOwnerId, StationItem = item
        };
        g.Furnishings.Add(Game.Index(x, y, z), f);
        (item.X, item.Y, item.Z) = (x, y, z);
        tile.Terrain = Terrain.Floor;
        if (f.Plan.Behavior is { } handler) WorldMod.Notify(g, handler, () => handler.OnBuilt(g, f));
        return f;
    }

    internal static bool Place(Game g, Item item, int x, int y)
    {
        var p = g.Player;
        if (!p.Bag.Contains(item) || !Smithing.IsBench(item) || Markets.Unpaid(item) || item.Durability <= 0) return false;
        var plan = Construction.Plans[item.BaseId];
        string reason = Construction.Obstruction(g, plan, x, y);
        if (reason.Length != 0) { g.Log(reason); return false; }
        BaseKnowledge.Learn(p, item);
        p.Bag.Remove(item);
        Install(g, item, x, y, p.Z, p.Id, 0);
        g.Log(Loc.T("Log.Construction.Build.02", item.Label));
        return true;
    }

    internal static bool CanUse(Game g, Furnishing f)
    {
        var p = g.Player;
        if (f.Z != p.Z || f.StationItem is not { Durability: > 0 } || Construction.At(g, f.X, f.Y, f.Z) != f)
            return false;
        if (f.ShopOwnerId == 0) return p.Distance(f.X, f.Y) <= 1;
        if (g.At(p.X, p.Y, p.Z).SiteId != g.At(f.X, f.Y, f.Z).SiteId) return false;
        var owner = g.Actors.Find(a => a.Id == f.ShopOwnerId);
        return owner != null && Smithing.Working(owner) && !Doors.ShopClosed(g, owner) && !Justice.Refuses(g, owner) &&
            (Markets.InsideShop(g, owner) || owner.Distance(p) <= 1 || p.Distance(f.X, f.Y) <= 1);
    }

    internal static bool Take(Game g, Furnishing f)
    {
        if (!g.Player.Alive || g.Player.Distance(f.X, f.Y, f.Z) > 1 || f.StationItem == null ||
            Construction.At(g, f.X, f.Y, f.Z) != f) return false;
        g.Furnishings.Remove(Game.Index(f.X, f.Y, f.Z));
        var tile = g.At(f.X, f.Y, f.Z);
        if (tile.Flood == null || tile.BridgeMaterial != null) tile.Terrain = f.Original;
        Construction.Removed(g, f, false);
        return true;
    }

    internal static bool Recover(Game g, Furnishing f)
    {
        if (f.ShopOwnerId != 0 || f.StationItem is not { } item) return false;
        if (!Society.CanCarry(g.Player, [item])) { g.Log(Inventory.Full); return false; }
        if (!Take(g, f)) return false;
        g.Player.ReceiveItem(ItemKnowledge.Track(g, item));
        BaseKnowledge.Learn(g.Player, item);
        g.Log(Loc.T("Log.SocietyEquipment.Pickup.03", item.Label));
        return true;
    }
}
