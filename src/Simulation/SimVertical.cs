namespace Resanagia;

public static partial class Sim
{
    // A landing or follower slot must be connected to the stairs on foot.
    // Occupants consume a slot, but do not split an otherwise open corridor.
    static IEnumerable<(int X, int Y)> LandingArea(Game g, int x, int y, int z, int limit, bool leaveHazard = false)
    {
        var frontier = new Queue<(int X, int Y, int Depth)>();
        var seen = new HashSet<(int, int)> { (x, y) };
        frontier.Enqueue((x, y, 0));
        while (frontier.TryDequeue(out var pos))
        {
            var t = g.At(pos.X, pos.Y, z);
            if ((!leaveHazard || pos.Depth > 0) && (!t.Passable || t.Terrain == Terrain.Lava)) continue;
            yield return (pos.X, pos.Y);
            if (pos.Depth == limit) continue;
            for (int dx = -1; dx <= 1; dx++)
                for (int dy = -1; dy <= 1; dy++)
                {
                    int nx = pos.X + dx, ny = pos.Y + dy;
                    if (seen.Add((nx, ny))) frontier.Enqueue((nx, ny, pos.Depth + 1));
                }
        }
    }

    public static bool Climb(Game g, int dz)
    {
        Actor p = g.Player;
        if (!p.Alive || p.Unconscious || dz is not (-1 or 1)) return false;
        Tile here = g.At(p.X, p.Y, p.Z);
        if (here.Aquatic) return Swim(g, dz, here);
        int destZ = p.Z + dz;
        Tile there = g.At(p.X, p.Y, destZ);
        if (!(dz > 0 ? here.Up && there.Down : here.Down && there.Up) || !there.Passable)
        {
            g.Log(dz > 0 ? Loc.T("Log.SimVertical.Climb.01") : Loc.T("Log.SimVertical.Climb.02"));
            return false;
        }
        var slots = LandingArea(g, p.X, p.Y, destZ, 4)
            .Where(cell => g.Occupant(cell.X, cell.Y, destZ) == null).ToArray();
        if (slots.Length == 0)
        {
            g.Log(Loc.T("Log.SimVertical.Climb.03"));
            return false;
        }
        var nearStair = LandingArea(g, p.X, p.Y, p.Z, 4).ToHashSet();
        int origin = p.Z, x = p.X, y = p.Y;
        (p.X, p.Y, p.Z) = (slots[0].X, slots[0].Y, destZ);
        WitnessTransition(g, x, y, origin);
        string path = here.Rope?.Connects(destZ) == true ? "Daily.RopeClimb" : "Log.SimVertical.Climb.06";
        g.Log(Loc.T(path, Loc.T(dz > 0 ? "Log.SimVertical.Climb.04" : "Log.SimVertical.Climb.05"), Game.LevelName(destZ)));
        if (p.Distance(x, y) > 0) g.Log(Loc.T("Log.SimVertical.Climb.07"));
        int next = 1;
        foreach (var ally in g.Actors.Where(a => a.Alive && a.Companion && a.Z == origin))
        {
            if (ally.Unconscious || next == slots.Length || !nearStair.Contains((ally.X, ally.Y)))
            {
                g.Log(Loc.T("Log.SimVertical.Climb.08", ally.DisplayName(g), Game.LevelName(origin)));
                continue;
            }
            (ally.X, ally.Y, ally.Z) = (slots[next].X, slots[next].Y, destZ);
            next++;
        }
        Arrive(g, p);
        for (int i = 1; i < next; ++i)
            if (g.Occupant(slots[i].X, slots[i].Y, destZ) is { } follower) Arrive(g, follower);
        if (p.Alive && p.Z == destZ) EnterTile(g);
        return true;
    }

    static bool Fall(Game g, int x, int y)
    {
        Actor p = g.Player;
        int edgeX = x, edgeY = y, origin = p.Z;
        string edge = g.At(x, y, p.Z).Terrain == Terrain.Cliff ? "崖" : "吹き抜け";
        int levels = g.DropDepth(x, y, p.Z);
        int z = p.Z - levels;
        if (!g.At(x, y, z).Passable)
        {
            g.Log(Loc.T("Log.SimVertical.Fall.01"));
            return false;
        }
        if (g.Occupant(x, y, z) != null)
        {
            var space = LandingArea(g, x, y, z, 2)
                .FirstOrDefault(cell => g.Occupant(cell.X, cell.Y, z) == null, (X: -1, Y: -1));
            if (space.X < 0)
            {
                g.Log(Loc.T("Log.SimVertical.Fall.02"));
                return false;
            }
            (x, y) = space;
        }
        // Consequences must be resolved on the landing floor, including a
        // lethal impact dropping the player's belongings exactly once there.
        (p.X, p.Y, p.Z) = (x, y, z);
        WitnessTransition(g, edgeX, edgeY, origin);
        g.Log(Loc.T("Log.SimVertical.Fall.03", edge, levels, Game.LevelName(z)));
        LandFall(g, p, levels);
        return true;
    }

    static void LandFall(Game g, Actor a, int levels)
    {
        FallDamage(g, a, levels * 4 - 2);
        if (g.At(a.X, a.Y, a.Z).Aquatic) EnterWater(g, a);
        Arrive(g, a);
        if (a == g.Player && a.Alive) EnterTile(g);
    }
}
