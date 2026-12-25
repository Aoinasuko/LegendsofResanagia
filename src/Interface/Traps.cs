using static Resanagia.Ink;

namespace Resanagia;

internal sealed partial class Adventure
{
    static string SearchHint => Loc.T("UI.Traps.SearchHint.01", Traps.Radius);

    static string TrapInfo(Trap trap) =>
        Loc.T("UI.Traps.TrapInfo.01", trap.Name, trap.Description);

    void DisarmMenu()
    {
        var targets = Traps.Nearby(g).OrderBy(t => P.Distance(t.X, t.Y)).ToArray();
        if (targets.Length == 0)
        {
            CloseMenu();
            g.Log(Loc.T("Log.Traps.DisarmMenu.01"));
            return;
        }
        Open(Loc.T("UI.Traps.DisarmMenu.01", Talents.Level(P, Talent.探知), Stats.Value(P, Stat.器用)),
            targets.Select(t =>
            {
                bool carried = t.Box != null && P.Bag.Contains(t.Box);
                string place = carried ? Loc.T("UI.Traps.DisarmMenu.02") : P.Distance(t.X, t.Y) == 0 ? Loc.T("UI.Traps.DisarmMenu.03") : Bearing(t.X, t.Y);
                string source = t.Box?.Label ?? Loc.T("UI.Traps.DisarmMenu.04");
                string details = Loc.T("UI.Traps.DisarmMenu.05", place, source, t.Trap.Name, t.Trap.Description) +
                    Loc.T("UI.Traps.DisarmMenu.06", Traps.Chance(g, t.Trap));
                return new Row($"{Column(place, 12)}{t.Trap.Name}    {source}", details,
                    () => Act(() => Traps.Disarm(g, t)), t.Box == null ? Coral : Gold);
            }), null, 0, Loc.T("UI.Traps.DisarmMenu.07"));
    }
}
