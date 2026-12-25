namespace Resanagia;

public static partial class WorldGen
{

    internal static void ArmTreasure(Game g, Site site, Item item, int z)
    {
        uint sample = Sample(g.Seed ^ 0x1d9f91c7, site.Id, item.Id);
        if (sample % 100 < TrapDefinitions.BoxChance) item.Trap = TrapDefinitions.Roll(sample >> 8, z, TrapDefinitions.Placement.Box);
    }

    static void PlaceMechanisms(Game g, Site site, int z)
    {
        int seed = unchecked((int)Sample(g.Seed ^ 0x6817ace, site.Id, z));
        bool trap = z == -1 && TrapDefinitions.FirstFloor || (uint)seed % 100 < TrapDefinitions.FloorChance;
        bool door = z == -1 && TrapDefinitions.FirstFloor || ((uint)seed >> 10) % 100 < TrapDefinitions.DoorChance;
        if (!trap && !door) return;

        Tile? wall = null, floor = null;
        uint wallScore = 0, floorScore = 0;
        bool Passage(int x, int y)
        {
            var t = g.At(x, y, z);
            return t.SiteId == site.Id && t.Walkable && t.Terrain is not (Terrain.Lava or Terrain.Water);
        }

        foreach (var (x, y, t) in g.Cells(site, z))
        {
            uint score = Sample(seed, x, y);
            if (trap && score >= floorScore && t.Terrain == Terrain.Floor && t.Pillar == null &&
                !t.Down && !t.Up && !g.At(x, y, z + 1).Open &&
                !Neighbors.Any(d => g.At(x + d.X, y + d.Y, z).Terrain == Terrain.Stairs))
            {
                floor = t;
                floorScore = score;
            }
            // Only existing partitions between two accessible passages are
            // eligible. The undetected map is exactly the original maze.
            if (door && score >= wallScore && t.Terrain is Terrain.Wall or Terrain.Rock &&
                (Passage(x - 1, y) && Passage(x + 1, y) || Passage(x, y - 1) && Passage(x, y + 1)))
            {
                wall = t;
                wallScore = score;
            }
        }
        if (wall != null) wall.SecretDoor = true;
        if (floor != null) floor.Trap = TrapDefinitions.Roll(Sample(seed, site.X, site.Y), z, TrapDefinitions.Placement.Floor);
    }
}
