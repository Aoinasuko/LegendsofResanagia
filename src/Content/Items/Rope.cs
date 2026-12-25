namespace Resanagia;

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
        if (!g.Inside(x, y, z) || !Item_Expedition.Dry(g.At(x, y, z)) || g.Occupant(x, y, z) != null)
            return Fail("Daily.NoLanding");

        // Leave the rope behind before resolving traps, so a lethal landing
        // cannot create a second rope in the dead traveller's belongings.
        p.Bag.Remove(rope);
        int origin = p.Z;
        (p.X, p.Y, p.Z) = (x, y, z);
        WitnessTransition(g, x, y, origin);
        g.Log(Loc.T("Daily.Descent", Game.LevelName(z)));
        Arrive(g, p);
        if (p.Alive) EnterTile(g);
        return true;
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
