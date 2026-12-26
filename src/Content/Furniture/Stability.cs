using System.Text.Json.Serialization;

namespace Resanagia;

public partial class Tile
{
    // Natural pillars share their walkable tile with the floor. Constructed
    // pillars live in Furnishings so materials and dismantling work as usual.
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Pillar;
}

internal static partial class Stability
{
    internal static int Radius = 7;

    static bool Supports(Game g, int x, int y, int z)
    {
        if (!g.Inside(x, y)) return true;
        if (z > 0 && !g.Inside(x, y, z)) return false; // sky, not the fallback rock
        var t = g.At(x, y, z);
        return t.Terrain is Terrain.Rock or Terrain.Wall || t.Pillar != null || t.StairAbove != null ||
            Construction.At(g, x, y, z)?.Plan.Bearing == true;
    }

    // Use the same distance as movement. Scan rings outwards so a solid face
    // stops the search immediately, even on the boundary of an unloaded mine.
    internal static int Distance(Game g, int x, int y, int z, int omitX = -1, int omitY = -1)
    {
        bool Solid(int xx, int yy) => (xx != omitX || yy != omitY) && Supports(g, xx, yy, z);
        if (Solid(x, y)) return 0;
        for (int d = 1; d < Radius; d++)
            for (int i = -d; i < d; i++)
                if (Solid(x + i, y - d) || Solid(x - i, y + d) ||
                    Solid(x - d, y - i) || Solid(x + d, y + i)) return d;
        return Radius;
    }

    // Test the first storey that would lose support without changing the map.
    internal static bool RisksCollapse(Game g, int x, int y, int z)
    {
        if (z >= Game.MaxZ || !Supports(g, x, y, z)) return false;
        for (int yy = y - Radius + 1; yy < y + Radius; yy++)
            for (int xx = x - Radius + 1; xx < x + Radius; xx++)
                if (g.Inside(xx, yy, z) && Ceiling(g, xx, yy, z + 1) &&
                    Distance(g, xx, yy, z, x, y) >= Radius) return true;
        return false;
    }

    internal static string PillarName(string material, int z) =>
        z < 0 ? Loc.T("Text.Stability.PillarName.01", MaterialDefinitions.All[material].Name) : MaterialDefinitions.All[material].Name + Loc.T("Text.Stability.PillarName.02");

    internal static string Summary(Game g, int x, int y, int z)
    {
        var t = g.At(x, y, z);
        if (t.Pillar is { } id)
        {
            var m = MaterialDefinitions.All[id];
            string name = PillarName(id, z);
            return Loc.T("Text.Stability.Summary.03", name, (m.Group == "wood" ? Loc.T("Text.Stability.Summary.01") : Loc.T("Text.Stability.Summary.02")));
        }
        if (Construction.At(g, x, y, z)?.Plan.Bearing == true) return Loc.T("Text.Stability.Summary.04");
        if (!t.Mine || t.Open || t.Rope?.Hanging == true || !t.Walkable || z >= 0) return "";
        int d = Distance(g, x, y, z);
        return d == Radius ? Loc.T("Text.Stability.Summary.05") : Loc.T("Text.Stability.Summary.07", d, (d == Radius - 1 ? Loc.T("Text.Stability.Summary.06") : ""));
    }

    static bool Ceiling(Game g, int x, int y, int z)
    {
        if (z > 0 && !g.Inside(x, y, z)) return false;
        var tile = g.At(x, y, z);
        if (tile.Rope?.Hanging == true) return false;
        // A bridge spans the opening on its own bearings. A liquid drains
        // through an opening instead of becoming a falling solid.
        if (tile.Flood != null && tile.BridgeMaterial == null)
            return tile.Flood.Bed is not (Terrain.Chasm or Terrain.Cliff);
        return !tile.Open && tile.BridgeMaterial == null &&
            tile.Terrain is not (Terrain.Water or Terrain.Sea or Terrain.Fall or Terrain.Oasis or Terrain.Lava or Terrain.Bridge);
    }

    static string RemoveCeiling(Game g, int x, int y, int z)
    {
        long key = Game.Index(x, y, z);
        if (!g.Inside(x, y, z))
        {
            // Only unexposed underground rock reaches here. Never write to
            // Game.At's shared fallback tile.
            g.Levels[key] = new Tile { Terrain = Terrain.Rock, Mine = true, Biome = g.At(x, y).Biome, Height = 4 * z };
            long column = Game.Index(x, y, 0);
            g.MineDepth[column] = Math.Min(g.MineDepth.GetValueOrDefault(column), z);
        }
        var t = z == 0 ? g.Pin(x, y) : g.At(x, y, z);
        if (t.Rope != null) Sim.DetachRope(g, x, y, z);
        var f = Construction.At(g, x, y, z);
        var original = t.Terrain;
        string material = (f?.Support ?? f)?.MaterialId ?? t.Pillar ?? t.StairAbove ?? t.StairBelow ?? t.FloorMaterial ??
            (t.WoodFence || t.Terrain is Terrain.Door or Terrain.Tree ? "cedar" : z > 0 ? "granite" : Mining.Stone(g, x, y, z).Part.Material.Id);
        t.WoodFence = false;
        t.Tilled = false;
        t.VillageCrop = null;
        Construction.DestroyAt(g, x, y, z);
        Storeys.Detach(g, x, y, z);
        g.Interiors.Remove(key);
        g.Campfires.Remove(key);
        g.Plots.Remove(key);
        g.Colonies.Remove(key);
        g.Regrows.Remove(key);
        void Disconnect(int other)
        {
            if (!g.Inside(x, y, other)) return;
            var end = other == 0 ? g.Pin(x, y) : g.At(x, y, other);
            if (end.Rope != null) Sim.DetachRope(g, x, y, other);
            if (other > z) end.Down = false; else end.Up = false;
            if (!end.Down && !end.Up && end.Terrain == Terrain.Stairs) end.Terrain = Terrain.Floor;
        }
        if (t.Down) Disconnect(z - 1);
        if (t.Up) Disconnect(z + 1);
        t.Pillar = null;
        t.FaithAltar = null;
        t.SecretDoor = t.DoorOpen = t.DoorLocked = false;
        t.DoorShopId = 0;
        t.Trap = null;
        t.Up = t.Down = false;
        if (t.Flood != null)
        {
            t.Terrain = original;
            t.Flood = t.Flood with { Bed = Terrain.Chasm };
        }
        else t.Terrain = Terrain.Chasm;
        t.Facility = Facility.None;
        t.ShelfId = t.BoardId = 0;
        return material;
    }

    // A changed support can affect only a 13x13 square on the floor above.
    // Resolve a whole storey together, then propagate upwards, never recursively.
    internal static void Changed(Game g, int x, int y, int z)
    {
        Sim.FlowChanged(g, x, y, z, g.Player);
        HashSet<(int X, int Y)> changed = [(x, y)];
        Dictionary<(int X, int Y, int Z), string> broken = [];
        while (changed.Count > 0 && z < Game.MaxZ)
        {
            HashSet<(int X, int Y)> candidates = [];
            foreach (var p in changed)
                for (int yy = p.Y - Radius + 1; yy < p.Y + Radius; yy++)
                    for (int xx = p.X - Radius + 1; xx < p.X + Radius; xx++)
                        if (g.Inside(xx, yy, z) && Ceiling(g, xx, yy, z + 1)) candidates.Add((xx, yy));
            changed.Clear();
            foreach (var p in candidates)
            {
                if (Distance(g, p.X, p.Y, z) < Radius) continue;
                broken[(p.X, p.Y, z + 1)] = RemoveCeiling(g, p.X, p.Y, z + 1);
                changed.Add(p);
            }
            z++;
        }
        if (broken.Count == 0) return;
        int levels = broken.Keys.Select(k => k.Z).Distinct().Count();
        g.Log(Loc.T("Log.Stability.Changed.03", (levels > 1 ? Loc.T("Log.Stability.Changed.01") : Loc.T("Log.Stability.Changed.02")), levels, broken.Count));
        HashSet<Actor> struck = [];
        foreach (var (cell, material) in broken)
        {
            Impact(g, cell.X, cell.Y, cell.Z, material, struck);
            Sim.FlowChanged(g, cell.X, cell.Y, cell.Z, g.Player);
        }
    }

    internal static void Impact(Game g, int x, int y, int z, string materialId, HashSet<Actor>? struck = null)
    {
        int start = g.At(x, y, z).Flood?.Bed == Terrain.Chasm && z > Game.MinZ ? z - 1 : z;
        int bottom = start - g.DropDepth(x, y, start);
        if (bottom < z)
        {
            foreach (var i in g.Ground)
                if (i.X == x && i.Y == y && i.Z == z) i.Z = bottom;
            for (int n = 0; n < g.Corpses.Count; n++)
            {
                var c = g.Corpses[n];
                if ((c.X, c.Y, c.Z) == (x, y, z)) g.Corpses[n] = c with { Z = bottom };
            }
        }
        // Clear the landing before anyone falls onto it.
        void Strike(int level)
        {
            var a = g.Player.Alive && g.Player.Distance(x, y, level) == 0 ? g.Player : g.Occupant(x, y, level);
            if (a != null && (struck == null || struck.Add(a)))
                Sim.CollapseHit(g, a, MaterialDefinitions.All[materialId], bottom);
        }
        Strike(bottom);
        if (bottom != z) Strike(z);
    }
}

public static partial class Sim
{
    internal static void CollapseHit(Game g, Actor a, MaterialDef debris, int bottom, bool natural = false)
    {
        int x = a.X, y = a.Y, z = a.Z;
        bool Vacant(int xx, int yy, int zz) =>
            (!g.Player.Alive || g.Player.Distance(xx, yy, zz) != 0) && g.Occupant(xx, yy, zz) == null;
        // A bridge may have just exposed a waterfall or lava at the origin.
        // Step out of that cell, but never push through a solid neighbour.
        bool Push(int level)
        {
            var space = LandingArea(g, x, y, level, Stability.Radius, leaveHazard: true)
                .Where(p => p.X != x || p.Y != y)
                .OrderBy(p => g.At(p.X, p.Y, level).Aquatic)
                .FirstOrDefault(p => Vacant(p.X, p.Y, level), (X: -1, Y: -1));
            if (space.X < 0) return false;
            (a.X, a.Y, a.Z) = (space.X, space.Y, level);
            return true;
        }
        if (!Push(bottom) && z != bottom)
        {
            if (g.At(x, y, bottom).Passable && Vacant(x, y, bottom)) a.Z = bottom;
            else Push(z);
        }
        if (a == g.Player && z != a.Z) WitnessTransition(g, x, y, z);
        var source = natural ? null : g.Player;
        if (a.Distance(x, y) != 0 && Witnessed(g, source, a))
            g.Log(Loc.T("Log.Stability.CollapseHit.01", Who(g, a), Game.LevelName(a.Z)));
        int amount = debris.CollapseDamage +
            Math.Clamp(debris.WeightPercent / 20, 1, 10);
        string cause = debris.Name + "の崩落";
        Harm(g, source, a, 1, amount * 2 / 3, cause, "物理", "打撲");
        Harm(g, source, a, g.Roll(4, 6), amount - amount * 2 / 3, cause, "物理", "打撲");
        if (g.At(a.X, a.Y, a.Z).Aquatic) EnterWater(g, a);
        Arrive(g, a);
        if (a == g.Player && a.Alive) EnterTile(g);
    }
}
