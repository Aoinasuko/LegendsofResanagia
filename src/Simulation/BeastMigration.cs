namespace Resanagia;

public static partial class Sim
{
    sealed partial class Neighborhood
    {
        readonly Dictionary<int, List<Actor>> herds = [];

        static bool RoamingBeast(Actor a) =>
            a.Role == Role.Beast && a.Lifestyle != BeastLifestyle.Nest && !a.Companion && !a.Detained;

        static bool RelatedBeast(Actor a, Actor b) =>
            a.BeastHerdId != 0 && a.BeastHerdId == b.BeastHerdId ||
            a.BeastSpeciesId != 0 && a.BeastSpeciesId == b.BeastSpeciesId;

        bool FeedBeast(Actor a)
        {
            if (a.Hunger >= 55) return false;
            if (a.Diet == Diet.Carnivore ? Hunt(a) : Graze(a)) return true;
            // Small game and sparse vegetation are not individually spawned
            // on distant tiles. First try the actual local prey or plants.
            if (a.Role != Role.Beast || a.Hunger >= 35 || a.Distance(p) <= 24) return false;
            var tile = g.At(a.X, a.Y, a.Z);
            bool inLair = a.Lifestyle == BeastLifestyle.Nest && a.Z != 0 && a.SiteId != 0 &&
                tile.SiteId == a.SiteId && tile.Terrain == Terrain.Floor;
            if (tile.Tilled || !(inLair || a.Marine && tile.Aquatic || tile.Terrain is
                Terrain.Ground or Terrain.Grass or Terrain.Tree or Terrain.Berry or Terrain.Oasis)) return false;
            if (g.Roll(8) != 0) return false;
            if (a.Diet == Diet.Carnivore) Nutrition.Hunt(g, a);
            else Nutrition.Forage(g, a, tile.Terrain, 20);
            return true;
        }

        // A herd's ID outlives its founder. Recheck the members at action time:
        // a death or taming earlier this turn need not rebuild the map index.
        void Migrate(Actor a)
        {
            if (a.Z != 0)
            {
                Approach(a, a.X, a.Y, 0);
                return;
            }
            if (a.Lifestyle == BeastLifestyle.Herd && herds.TryGetValue(a.BeastHerdId, out var herd))
                FollowHerd(a, herd);
            else Roam(a, a.Id, false);
        }

        void FollowHerd(Actor a, List<Actor> herd)
        {
            var leader = a;
            bool lagging = false, resting = false;
            foreach (var other in herd)
            {
                if (a == other || !other.Alive || !RoamingBeast(other) || other.Z != 0) continue;
                if (other.Id == a.BeastHerdId || leader.Id != a.BeastHerdId && other.Id < leader.Id) leader = other;
                int gap = a.Distance(other);
                if (gap > 5) lagging = true;
                if (gap <= 6 && other.Sleep > 0) resting = true;
            }
            if (a != leader)
            {
                int gap = a.Distance(leader);
                if (gap > 2)
                {
                    if (gap <= 24) Approach(a, leader.X, leader.Y);
                    else TravelStep(a, Math.Sign(leader.X - a.X), Math.Sign(leader.Y - a.Y));
                }
                return;
            }
            if (!resting) Roam(a, a.BeastHerdId, lagging);
        }

        void Roam(Actor a, int id, bool lagging)
        {
            // Slow down for stragglers without anchoring the group forever
            // when a follower is stranded on the other side of a river.
            if (g.Roll(lagging ? 8 : 2) != 0) return;
            int stretch = (int)(g.Turn / (3 * Game.TurnsPerHour));
            var heading = Steps[WorldGen.Sample(g.Seed, id, stretch) % 8];
            TravelStep(a, heading.X, heading.Y);
        }

        // Prefer forward progress and swerve along obstacles. Use the normal
        // occupancy and movement path even when the entire group is offscreen.
        void TravelStep(Actor a, int dx, int dy)
        {
            var from = g.At(a.X, a.Y, a.Z);
            int bestScore = int.MinValue, tx = a.X, ty = a.Y;
            foreach (var step in Steps)
            {
                int score = 4 * (dx * step.X + dy * step.Y) - Math.Abs(dx - step.X) - Math.Abs(dy - step.Y);
                if (score <= bestScore) continue;
                int x = a.X + step.X, y = a.Y + step.Y;
                if (!Open(a, x, y, a.Z)) continue;
                var next = g.At(x, y, a.Z);
                if (next.Up || next.Down || next.ClosedDoor || next.Trap != null || Drop(from, next) > 0) continue;
                (bestScore, tx, ty) = (score, x, y);
                if (step == (dx, dy)) break;
            }
            if (bestScore != int.MinValue) Step(a, tx, ty, a.Z);
        }
    }
}
