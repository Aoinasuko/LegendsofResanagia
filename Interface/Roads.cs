using static Resanagia.Ink;

namespace Resanagia;

internal sealed partial class Adventure
{
    void RoadActions(Actor a, List<Row> menu)
    {
        if (a.BandId != 0 && g.Camps.Find(c => c.Id == a.BandId) is { } camp)
            menu.Add(new(Loc.T("UI.Roads.RoadActions.01"), Loc.T("UI.Roads.RoadActions.02", camp.Name, camp.Year, camp.Origin, Bearing(camp.X, camp.Y)) +
                Loc.T("UI.Roads.RoadActions.03"), () => Atlas(camp.X, camp.Y, camp.Name + Loc.T("UI.Roads.RoadActions.04")), Coral));
        if (a.CaravanId == 0 || a.Hostile || g.Caravans.Find(c => c.Id == a.CaravanId) is not { } party) return;
        var way = g.Ways[party.Way];
        string goal = g.Site(party.Direction > 0 ? way.B : way.A)!.Name;
        string text = Loc.T("UI.Roads.RoadActions.05", way.Name, goal, party.Visits);
        if (a.Id == party.MerchantId)
            menu.Add(new(Loc.T("UI.Roads.RoadActions.06"), text + Loc.T("UI.Roads.RoadActions.07"),
                () => Act(() => Roads.Discuss(g, a)), Gold));
        else
            menu.Add(new(Loc.T("UI.Roads.RoadActions.08"), text + Loc.T("UI.Roads.RoadActions.09"), null, Dim));
    }

    bool CampMenu()
    {
        var c = g.Camps.Find(c => !c.Destroyed && P.Distance(c.X, c.Y, 0) <= 1);
        if (c == null) return false;
        int guards = g.Actors.Count(a => a.Alive && !a.Detained && a.BandId == c.Id && a.Distance(c.X, c.Y, 0) <= 12);
        string text = Loc.T("UI.Roads.CampMenu.01", c.Year, c.Origin, guards, c.Spoils.Count) +
            Loc.T("UI.Roads.CampMenu.02");
        Open(c.Name + Loc.T("UI.Roads.CampMenu.03"), [
            new(Loc.T("UI.Roads.CampMenu.04"), text, () => Confirm(Loc.T("UI.Roads.CampMenu.04"), text, () => Act(() => Roads.Destroy(g, c))), Coral),
            new(Loc.T("UI.Roads.CampMenu.05"), text, CloseMenu)
        ]);
        return true;
    }
}
