using System.Text.Json.Serialization;

namespace Resanagia;

public partial class Tile
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public bool DoorOpen;
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public bool DoorLocked;
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public int DoorShopId;

    // Walkable describes the route after opening a door. Displacement and sight
    // must instead consider whether the passage is clear at this instant.
    [JsonIgnore] public bool ClosedDoor => Terrain == Terrain.Door && !DoorOpen;
    [JsonIgnore] public bool Passable => Walkable && !ClosedDoor;
    [JsonIgnore] public bool Opaque => Terrain is Terrain.Wall or Terrain.Rock || ClosedDoor;
}

internal static partial class Doors
{
    internal static int LockChance(Actor a) =>
        Math.Clamp(30 + Talents.Level(a, Talent.窃盗) + 2 * Stats.Delta(a, Stat.器用), 5, 100);

    static bool Inside(Game g, Tile tile, Actor actor) => tile.DoorShopId != 0 &&
        g.Actors.Find(a => a.Id == tile.DoorShopId) is { } owner &&
        (actor == owner || Markets.InsideShop(g, owner, actor.X, actor.Y, actor.Z));

    internal static bool LockedFor(Game g, Tile tile, Actor actor) => tile.DoorLocked && !Inside(g, tile, actor);

    static void OpenPassage(Game g, Tile tile, Actor opener)
    {
        tile.DoorLocked = false;
        tile.DoorOpen = true;
        if (tile.DoorShopId != 0) RequestLock(g, tile, opener);
    }

    internal static bool Toggle(Game g, int x, int y, bool picking = true)
    {
        var p = g.Player;
        bool Reject(string key) { g.Log(Loc.T(key)); return false; }
        if (p.Distance(x, y) != 1 || !g.Inside(x, y, p.Z) || g.At(x, y, p.Z) is not { Terrain: Terrain.Door } tile)
            return Reject("DoorState.Absent");
        if (tile.DoorOpen)
        {
            if (g.Occupant(x, y, p.Z) != null) return Reject("DoorState.Occupied");
            tile.DoorOpen = false;
            g.Log(Loc.T("DoorState.Close"));
            return true;
        }
        bool pick = LockedFor(g, tile, p);
        if (pick)
        {
            if (tile.DoorShopId != 0) return Reject("DoorState.LockedShop");
            if (!picking) return Reject("DoorState.Locked");
            bool unlocked = g.Roll(100) < LockChance(p);
            Talents.Train(g, p, Talent.窃盗);
            Stats.Gain(g, p, Stat.器用, 2);
            if (!unlocked) { g.Log(Loc.T("DoorState.Fail")); return true; }
        }
        OpenPassage(g, tile, p);
        g.Log(Loc.T(pick ? "DoorState.Pick" : "DoorState.Open"));
        return true;
    }

    internal static bool CanOpen(Game g, Actor actor, Tile tile) =>
        actor.Wits != Intellect.無し && !LockedFor(g, tile, actor);

    // A closed door costs the actor a whole action, so opening it can reveal
    // an enemy before either side is able to cross the threshold.
    internal static void OpenFor(Game g, Actor actor, int x, int y, Tile tile)
    {
        if (!CanOpen(g, actor, tile) || actor.Distance(x, y) != 1) return;
        if (actor.Wits == Intellect.低い && g.Roll(3) != 0) return;
        OpenPassage(g, tile, actor);
        if (g.Player.Distance(x, y, actor.Z) > 20) return;
        if (Sim.CanSee(g, actor)) g.Log(Loc.T("DoorState.Actor", actor.DisplayName(g)));
        else if (g.Player.Distance(x, y) <= 6 && Sim.CanSee(g, x, y, actor.Z)) g.Log(Loc.T("DoorState.Sound"));
    }

    internal static IEnumerable<(int X, int Y, Tile Tile)> Nearby(Game g)
    {
        var p = g.Player;
        for (int y = p.Y - 1; y <= p.Y + 1; y++)
        for (int x = p.X - 1; x <= p.X + 1; x++)
            if ((x != p.X || y != p.Y) && g.Inside(x, y, p.Z) && g.At(x, y, p.Z) is { Terrain: Terrain.Door } t)
                yield return (x, y, t);
    }
}
