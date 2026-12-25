namespace Resanagia;

public static partial class Sim
{
    sealed partial class Neighborhood
    {
        // Keep the next waypoint inside one floor's pathfinding budget.
        void March(Actor a, int x, int y)
        {
            if (a.Distance(x, y) > 20)
            {
                x = a.X + Math.Clamp(x - a.X, -7, 7);
                y = a.Y + Math.Clamp(y - a.Y, -7, 7);
            }
            Approach(a, x, y);
        }

        bool JusticeAction(Actor a)
        {
            if (a.Companion || a.Detained) return false;
            if (a.Flight is { } flight)
            {
                if (Justice.Destination(g, a, flight) is not { } town) return true;
                a.Sleep = 0;
                if (a.Z != 0) { Approach(a, town.X, town.Y, 0); return true; }
                if (g.At(a.X, a.Y).SiteId != town.Id) March(a, town.X, town.Y);
                Justice.Arrived(g, a, town);
                return true;
            }
            if (a.Quarry == 0 || a.Quarry != p.Id) return false;
            a.Sleep = 0;
            if (a.Distance(p) <= Detection(a) && Clear(g, a.X, a.Y, p.X, p.Y, a.Z))
                Hostile(a);
            else if (a.Pursuit == null || !FollowTracks(a))
            {
                var target = g.Site(g.At(p.X, p.Y, p.Z).SiteId);
                if (a.Z != 0)
                {
                    bool sameDungeon = target != null && g.At(a.X, a.Y, a.Z).SiteId == target.Id;
                    Approach(a, p.X, p.Y, sameDungeon ? p.Z : 0);
                }
                else if (p.Z != 0 && target != null)
                {
                    // Find the surface entrance first, then follow the stairs.
                    if (a.Distance(target.X, target.Y) > 8) March(a, target.X, target.Y);
                    else Approach(a, p.X, p.Y, p.Z);
                }
                else March(a, p.X, p.Y);
            }
            return true;
        }
    }
}
