using static Resanagia.Ink;
using DoorActions = Resanagia.Doors;

namespace Resanagia;

internal sealed partial class Adventure
{
    static string SearchHint => Loc.T("UI.Traps.SearchHint.01", Traps.Radius);

    string TrapInfo(Trap trap) =>
        Loc.T("UI.Traps.TrapInfo.01", trap.Name, trap.Description) + "\n" +
        Loc.T("UI.Traps.DisarmMenu.06", Traps.Chance(g, trap));

    bool HasDoorOrTrap() => DoorActions.Nearby(g).Any() || Traps.Nearby(g).Any();

    string DoorAction(Tile tile) => tile.DoorOpen ? "Close" : !DoorActions.LockedFor(g, tile, P) ? "Open" :
        tile.DoorShopId != 0 ? "Shop" : "Pick";

    string DoorDetails(string action) => action == "Pick"
        ? Loc.T("UI.Doors.Pick.Info", DoorActions.LockChance(P))
        : Loc.T($"UI.Doors.{action}.Info");

    Row DoorRow(int x, int y, Tile tile)
    {
        string place = Bearing(x, y);
        string action = DoorAction(tile);
        string name = Loc.T($"UI.Doors.{action}");
        return new Row(Column(place, 12) + name, place + "\n" + DoorDetails(action),
            () => Act(() => DoorActions.Toggle(g, x, y)), action is "Shop" or "Pick" ? Gold : Aqua);
    }

    IEnumerable<Row> DoorAndTrapRows(int x, int y)
    {
        foreach (var t in Traps.At(g, x, y))
        {
            bool carried = t.Box != null && P.Bag.Contains(t.Box);
            string place = carried ? Loc.T("UI.Traps.DisarmMenu.02") :
                P.Distance(x, y) == 0 ? Loc.T("UI.Traps.DisarmMenu.03") : Bearing(x, y);
            string source = t.Box?.Label ?? Loc.T("UI.Traps.DisarmMenu.04");
            string details = Loc.T("UI.Traps.DisarmMenu.05", place, source, t.Trap.Name, t.Trap.Description) +
                Loc.T("UI.Traps.DisarmMenu.06", Traps.Chance(g, t.Trap));
            yield return new Row($"{Column(place, 12)}{t.Trap.Name}    {source}", details,
                () => Act(() => Traps.Disarm(g, t)), t.Box == null ? Coral : Gold);
        }
        if (P.Distance(x, y) == 1 && g.Inside(x, y, P.Z) && g.At(x, y, P.Z) is { Terrain: Terrain.Door } tile)
            yield return DoorRow(x, y, tile);
    }

    void DisarmMenu() => ChooseSquare(Loc.T("UI.Shortcuts.Actions.14"), (x, y) =>
        ResolveSquare(Loc.T("UI.Traps.DisarmMenu.01", Talents.Level(P, Talent.探知), Stats.Value(P, Stat.器用),
            Talents.Level(P, Talent.窃盗)), DoorAndTrapRows(x, y), DisarmMenu));
}
