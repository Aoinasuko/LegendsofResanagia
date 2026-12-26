namespace Resanagia;

public static partial class Society
{
    // A settlement follows up its current lead before starting another. Keep
    // the original landmark even if the player travels before hearing more.
    static Rumor? LocationLead(Game g, Actor npc, bool introduce)
    {
        if (npc.Role is not (Role.Resident or Role.Merchant or Role.Guard or Role.Recruit) ||
            g.Site(npc.SiteId) is not { IsTown: true } town) return null;
        var open = g.Rumors.Find(r => r.LocationAnchorId == town.Id && !r.Obsolete && r.Level < 3);
        if (open != null) return open.Sources.Contains(npc.Id) ? null : open;
        if (!introduce) return null;

        // Draw from the closest occupied travel band, independent of the
        // much larger collection of historical reports and item legends.
        var known = g.KnownSites().Select(s => s.Id).ToHashSet();
        var nearby = ModApi.NearbyRequestTargets(town, g.Sites.Where(s =>
            s.Kind != SiteKind.Lair && !s.IsFlasia && !known.Contains(s.Id)));
        if (nearby.Length == 0) return null;
        var site = g.Pick(nearby);
        var existing = g.Rumors.Find(r => r.IsLocation && r.SiteId == site.Id);
        if (existing != null) return existing.Obsolete || existing.Sources.Contains(npc.Id) ? null : existing;
        var lead = new Rumor
        {
            LocationAnchorId = town.Id, SiteId = site.Id, Name = site.Name, X = site.X, Y = site.Y
        };
        g.Rumors.Add(lead);
        return lead;
    }

    internal static string LocationTitle(Game g, Rumor r)
    {
        if (r.Level >= 2) return Loc.T("Rumor.Place.Named", r.Name);
        var town = g.Site(r.LocationAnchorId)!;
        return Loc.T("Rumor.Place.Unknown", town.Name, Direction(r.X - town.X, r.Y - town.Y),
            Loc.T("UI.Field.Places." + g.Site(r.SiteId)!.Kind));
    }

    static string LocationText(Game g, Rumor r)
    {
        var town = g.Site(r.LocationAnchorId)!;
        int dx = r.X - town.X, dy = r.Y - town.Y;
        string bearing = Direction(dx, dy);
        int distance = Math.Max(Math.Abs(dx), Math.Abs(dy));
        if (r.Level == 1)
            return Loc.T("Rumor.Place.Vague", town.Name, bearing, Loc.T("UI.Field.Places." + g.Site(r.SiteId)!.Kind));
        if (r.Level == 2)
            return Loc.T("Rumor.Place.Clear", town.Name, bearing, Math.Max(50, (distance + 25) / 50 * 50), r.Name);
        // An eight-way bearing alone would miss a site off the main axes.
        if (dx != 0 && dy != 0 && Math.Abs(dx) != Math.Abs(dy))
            return Loc.T("Rumor.Place.Offset", town.Name, Direction(dx, 0), Math.Abs(dx),
                Direction(0, dy), Math.Abs(dy), r.Name);
        return Loc.T("Rumor.Place.Certain", town.Name, bearing, distance, r.Name);
    }
}
