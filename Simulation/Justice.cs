namespace Resanagia;

public static partial class Sim
{
    sealed partial class Neighborhood
    {
        // Walk close to both destinations so the player can encounter or
        // intercept travellers. Cross the wilds by the same timed passage
        // as the player. A traveller remains vulnerable while preparing it.
        bool PassageTo(Actor a, int tx, int ty)
        {
            if (a.PassageAt == 0)
            {
                int range = Talents.TravelRange(a);
                int turns = (a.Distance(tx, ty) + range - 1) / range;
                a.PassageAt = g.Turn + 12 + turns;
                if (CanSee(g, a)) g.Log(Loc.T("Log.Justice.PassageTo.01", a.Name));
                return false;
            }
            if (g.Turn < a.PassageAt) return false;
            int start = g.Roll(Steps.Length);
            for (int radius = 15; radius <= 20; radius++)
            {
                for (int j = 0; j < Steps.Length; j++)
                {
                    var (dx, dy) = Steps[(start + j) % Steps.Length];
                    int x = tx + dx * radius, y = ty + dy * radius;
                    if (!Open(a, x, y, 0) || g.At(x, y).SiteId != 0) continue;
                    a.PassageAt = 0;
                    Step(a, x, y, 0, passage: true);
                    if (a.Alive && CanSee(g, a)) g.Log(Loc.T("Log.Justice.PassageTo.02", a.Name));
                    return true;
                }
            }
            return false;
        }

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
                int distance = a.Distance(town.X, town.Y);
                if (g.At(a.X, a.Y).SiteId != town.Id)
                {
                    if (distance < flight.Best) { flight.Best = distance; flight.Stalled = 0; }
                    else flight.Stalled++;
                    if (a.PassageAt > 0 || flight.Stalled >= 24 || distance > 40 && a.Distance(p) > 24)
                    {
                        if (PassageTo(a, town.X, town.Y))
                        {
                            flight.Best = int.MaxValue;
                            flight.Stalled = 0;
                        }
                    }
                    else March(a, town.X, town.Y);
                }
                Justice.Arrived(g, a, town);
                return true;
            }
            if (a.Quarry == 0 || a.Quarry != p.Id) return false;
            a.Sleep = 0;
            if (a.Z == 0 && a.Distance(p.X, p.Y) > 40)
            {
                PassageTo(a, p.X, p.Y);
                return true;
            }
            a.PassageAt = 0;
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
