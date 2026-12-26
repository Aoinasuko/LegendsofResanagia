namespace Resanagia;

public static partial class WorldGen
{
    // Furnish after spawning so a closed door never starts under a creature
    // or a pile of loot, and does not change the order of history or loot rolls.
    internal static void DungeonDoors(Game g, Site? newlyBuilt = null)
    {
        if (StructureCatalog.DungeonDoorChance == 0 || newlyBuilt is { Kind: not SiteKind.Dungeon }) return;
        PlaceDungeonDoors(g, newlyBuilt == null ? g.Sites : [newlyBuilt]);
    }

    static void PlaceDungeonDoors(Game g, IEnumerable<Site> sites)
    {
        var occupied = g.Actors.Where(a => a.Z < 0).Select(a => Game.Index(a.X, a.Y, a.Z))
            .Concat(g.Ground.Where(i => i.Z < 0).Select(i => Game.Index(i.X, i.Y, i.Z))).ToHashSet();
        occupied.Add(Game.Index(g.Player.X, g.Player.Y, g.Player.Z));
        foreach (var site in sites.Where(s => s.Kind == SiteKind.Dungeon))
        for (int z = -1; z >= site.MinZ; z--)
        {
            uint roll = Sample(g.Seed ^ 0x162dc035, site.Id, z);
            if (roll % 100 >= StructureCatalog.DungeonDoorChance) continue;
            bool locked = (roll >> 12) % 100 < StructureCatalog.LockedDoorChance;
            PlaceDungeonDoor(g, site, z, locked, roll, occupied);
        }
    }

    static void PlaceDungeonDoor(Game g, Site site, int z, bool locked, uint roll, HashSet<long> occupied)
    {
        // A lock only creates a shortcut through a partition. Unlocked doors
        // occupy existing passages. Solid jambs on both sides preserve support.
        static bool Wall(Tile t) => !t.SecretDoor && t.Terrain is Terrain.Wall or Terrain.Rock;
        static bool Frame(Tile a, Tile b, Tile c, Tile d) =>
            a.Terrain == Terrain.Floor && b.Terrain == Terrain.Floor && Wall(c) && Wall(d);

        int width = 2 * site.RadiusX - 1, height = 2 * site.RadiusY - 1;
        int count = width * height;
        int start = (int)((roll >> 6) % count);
        for (int n = 0; n < count; n++)
        {
            int offset = (start + n) % count;
            int x = site.X - site.RadiusX + 1 + offset % width;
            int y = site.Y - site.RadiusY + 1 + offset / width;
            var t = g.At(x, y, z);
            if (locked ? !Wall(t) : t.Terrain != Terrain.Floor) continue;
            if (t.SiteId != site.Id || t.Trap != null || t.Pillar != null || t.FaithAltar != null ||
                t.Up || t.Down || t.Facility != Facility.None) continue;
            var left = g.At(x - 1, y, z);
            var right = g.At(x + 1, y, z);
            var up = g.At(x, y - 1, z);
            var down = g.At(x, y + 1, z);
            if (!Frame(left, right, up, down) && !Frame(up, down, left, right)) continue;
            long key = Game.Index(x, y, z);
            if (occupied.Contains(key) || g.Furnishings.ContainsKey(key) || g.At(x, y, z + 1).Open) continue;
            t.Terrain = Terrain.Door;
            t.DoorOpen = false;
            t.DoorLocked = locked;
            return;
        }
    }
}
