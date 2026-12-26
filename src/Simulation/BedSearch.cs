namespace Resanagia;

public static partial class Sim
{
    sealed partial class Neighborhood
    {
        bool RestSpot(Actor a, int x, int y)
        {
            if (a.Distance(x, y) != 0 && !Open(a, x, y, a.Z)) return false;
            var t = g.At(x, y, a.Z);
            if (t.Trap != null || t.Up || t.Down || t.ShelfId != 0 ||
                t.Terrain is Terrain.Door or Terrain.Stairs || Cooking.Burning(g, x, y, a.Z)) return false;
            if (g.Fields.Count != 0 && Discipline.At(g, x, y, a.Z)?.Formula.Offensive == true) return false;
            return a.Marine ? t.Aquatic : Item_Expedition.Dry(t);
        }

        // Look up actual bed coordinates before sampling terrain. Six tiles span
        // the largest room. A travelling party only uses beds near its camp.
        (int X, int Y)? FreeBed(Actor a, int cx, int cy, int radius, bool atHome)
        {
            var room = atHome ? g.At(cx, cy, a.Z).Facility : Facility.None;
            (int X, int Y)? bestBed = null;
            int nearest = int.MaxValue;
            for (int y = cy - radius; y <= cy + radius; y++)
                for (int x = cx - radius; x <= cx + radius; x++)
                {
                    if (!Construction.BedAt(g, x, y, a.Z)) continue;
                    if (room != Facility.None && g.At(x, y, a.Z).Facility != room) continue;
                    int distance = Distance(cx, cy, x, y);
                    if (distance >= nearest || !RestSpot(a, x, y) || !Clear(g, cx, cy, x, y, a.Z)) continue;
                    nearest = distance;
                    bestBed = (x, y);
                }
            return bestBed;
        }

        // Called in place of an ordinary action. Approach and Step update the
        // same occupancy index used for combat, including arrivals on stairs.
        bool ReachBed(Actor a)
        {
            if (a.Role == Role.Captive && !a.Companion)
                return RestSpot(a, a.X, a.Y);
            bool returnHome = !a.Companion && a.CaravanId == 0 && !RoamingBeast(a) && a.Raid is not { Party: > 0 } &&
                a.Distance(a.HomeX, a.HomeY) <= 32 && Math.Abs(a.Z - a.HomeZ) <= 1;
            int x = returnHome ? a.HomeX : a.X, y = returnHome ? a.HomeY : a.Y;
            int z = returnHome ? a.HomeZ : a.Z;
            if (z == a.Z && (a.Companion || a.Role is Role.Resident or Role.Merchant or Role.Recruit or Role.Guard))
            {
                if (Construction.BedAt(g, a.X, a.Y, a.Z) && RestSpot(a, a.X, a.Y) &&
                    (!returnHome || a.Distance(x, y) <= 6 && Clear(g, x, y, a.X, a.Y, z))) return true;
                var bed = FreeBed(a, x, y, returnHome ? 6 : a.CaravanId != 0 ? 2 : 4, returnHome);
                if (bed.HasValue) (x, y) = bed.Value;
            }

            // Wildlife returns to its own den. A missing stair, blocked room
            // or occupied nest should not leave a creature pacing all night.
            int distance = a.Distance(x, y, z);
            if (distance > 1 || distance == 1 && RestSpot(a, x, y) &&
                Drop(g.At(a.X, a.Y, a.Z), g.At(x, y, z)) == 0)
            {
                var start = (a.X, a.Y, a.Z);
                Approach(a, x, y, z);
                if ((a.X, a.Y, a.Z) != start)
                    return a.Distance(x, y, z) == 0 && RestSpot(a, x, y);
            }
            if (RestSpot(a, a.X, a.Y)) return true;
            var here = g.At(a.X, a.Y, a.Z);
            foreach (var d in Steps)
            {
                int nx = a.X + d.X, ny = a.Y + d.Y;
                if (!RestSpot(a, nx, ny) || Drop(here, g.At(nx, ny, a.Z)) > 0) continue;
                Step(a, nx, ny, a.Z);
                return RestSpot(a, a.X, a.Y);
            }
            return false;
        }
    }
}
