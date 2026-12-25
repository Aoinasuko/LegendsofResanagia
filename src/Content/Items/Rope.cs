using System.Text.Json.Serialization;

namespace Resanagia;

public sealed record RopeSegment(int Top, int Bottom, Terrain Bed, bool Up, bool Down)
{
    internal bool Hanging => Bed is Terrain.Chasm or Terrain.Cliff;
    internal bool Connects(int z) => z >= Bottom && z <= Top;
}

public partial class Tile
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public RopeSegment? Rope;
}

public partial class Item
{
    // The menu can aim a specific shaft without changing the shared XML handler.
    internal (int X, int Y)? RopeAim;
}

public static partial class Sim
{
    internal static IEnumerable<(int X, int Y, int Depth)> RopeEdges(Game g)
    {
        Actor p = g.Player;
        foreach (var (dx, dy) in Steps)
        {
            int x = p.X + dx, y = p.Y + dy;
            if (g.Inside(x, y, p.Z) && g.At(x, y, p.Z).Open && Sim.CanSee(g, x, y))
                yield return (x, y, g.DropDepth(x, y, p.Z));
        }
    }

    internal static bool DescendRope(Game g, Item rope)
    {
        bool Fail(string key) { g.Log(Loc.T(key)); return false; }
        var p = g.Player;
        if (!p.Alive || Immobilized(p) || !Hands.Left(p) && !Hands.Right(p) ||
            !Item_Expedition.Dry(g.At(p.X, p.Y, p.Z))) return Fail("Daily.Anchor");
        var edges = RopeEdges(g).Where(e => rope.RopeAim == null || rope.RopeAim == (e.X, e.Y)).Take(2).ToArray();
        if (edges.Length != 1) return Fail(edges.Length == 0 ? "Daily.NoHole" : "Daily.ChooseHole");
        var (x, y, depth) = edges[0];
        if (depth < 1 || depth > rope.EffectivePower) return Fail("Daily.TooDeep");
        int z = p.Z - depth;
        if (!g.Inside(x, y, z) || !Item_Expedition.Dry(g.At(x, y, z)) || g.At(x, y, z).Rope != null)
            return Fail("Daily.NoLanding");
        int origin = p.Z;
        if (p.Burning > 0) return Fail("Daily.RopeFire");
        for (int level = z; level <= origin; ++level)
        {
            if (g.Occupant(x, y, level) != null) return Fail("Daily.NoLanding");
            if (FireAt(g, x, y, level)) return Fail("Daily.RopeFire");
        }

        // Publish the whole flight before a landing trap can ignite it.
        p.Bag.Remove(rope);
        for (int level = z; level <= origin; ++level)
        {
            var tile = level == 0 ? g.Pin(x, y) : g.At(x, y, level);
            tile.Rope = new(origin, z, tile.Terrain, tile.Up, tile.Down);
            tile.Terrain = Terrain.Stairs;
            tile.Up |= level < origin;
            tile.Down |= level > z;
        }
        (p.X, p.Y, p.Z) = (x, y, z);
        WitnessTransition(g, x, y, origin);
        g.Log(Loc.T("Daily.Descent", Game.LevelName(z)));
        Arrive(g, p);
        if (p.Alive) EnterTile(g);
        return true;
    }

    internal static bool BurnRope(Game g, int x, int y, int z) => DetachRope(g, x, y, z, true);

    internal static bool DetachRope(Game g, int x, int y, int z, bool burned = false)
    {
        if (g.At(x, y, z).Rope is not { } rope) return false;
        var p = g.Player;
        if (rope.Connects(p.Z) && CanSee(g, x, y))
            g.Log(Loc.T(burned ? "Daily.RopeBurned" : "Daily.RopeTorn"));

        // Restore every segment before a fall can trigger another effect.
        // A staircase under the foot of the rope keeps its own connections.
        for (int level = rope.Bottom; level <= rope.Top; ++level)
        {
            var tile = g.At(x, y, level);
            if (tile.Rope is not { } s || s.Top != rope.Top || s.Bottom != rope.Bottom) continue;
            tile.Rope = null;
            (tile.Up, tile.Down) = (s.Up, s.Down);
            if (tile.Flood is { } flood) tile.Flood = flood with { Bed = s.Bed };
            else tile.Terrain = s.Bed;
        }
        for (int level = rope.Bottom; level <= rope.Top; ++level)
            FlowChanged(g, x, y, level);

        // Resolve the lowest climber first, reserving its landing for the next.
        // The foot is solid ground, so its occupant stays where it is.
        for (int level = rope.Bottom + 1; level <= rope.Top; ++level)
        {
            var a = p.Alive && p.Distance(x, y, level) == 0 ? p : g.Occupant(x, y, level);
            if (a != null) FallFromRope(g, a, rope);
        }
        return true;
    }

    static void FallFromRope(Game g, Actor a, RopeSegment rope)
    {
        int x = a.X, y = a.Y, origin = a.Z;
        bool seen = Witnessed(g, null, a);
        // In a one-cell shaft even the lower ledges may be occupied. Try
        // the rim last rather than leaving a stranded climber in midair.
        for (int level = rope.Bottom; level <= rope.Top; ++level)
        {
            var space = LandingArea(g, x, y, level, Stability.Radius, leaveHazard: true)
                .FirstOrDefault(c => g.At(c.X, c.Y, level).Walkable &&
                    (!g.Player.Alive || g.Player.Distance(c.X, c.Y, level) != 0) &&
                    g.Occupant(c.X, c.Y, level) == null, (X: -1, Y: -1));
            if (space.X < 0) continue;
            (a.X, a.Y, a.Z) = (space.X, space.Y, level);
            g.PositionsChanged = true;
            break;
        }
        if (a == g.Player && origin != a.Z) WitnessTransition(g, x, y, origin);
        if (seen || Witnessed(g, null, a))
            g.Log(Loc.T(a.Z < origin ? "Daily.RopeFall" : "Daily.RopeLedge", Who(g, a), Game.LevelName(a.Z)));
        LandFall(g, a, Math.Max(0, origin - a.Z));
    }
}

internal sealed partial class Adventure
{
    void RopeActions(Item item, List<Row> actions, string details)
    {
        bool Descend(int x, int y)
        {
            item.RopeAim = (x, y);
            try { return Society.Use(g, item); }
            finally { item.RopeAim = null; }
        }

        foreach (var (x, y, depth) in Sim.RopeEdges(g))
            actions.Add(new(Loc.T("Daily.Lower", Game.BearingFrom(P.X, P.Y, x, y), depth),
                details, () => Act(() => Descend(x, y)), Ink.Aqua));
        if (actions.Count == 0)
            actions.Add(new(Loc.T("Daily.NoHole"), details, null, Ink.Dim));
    }
}
