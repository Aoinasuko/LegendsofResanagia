namespace Resanagia;

public static partial class Sim
{
    sealed partial class Neighborhood
    {
        Dictionary<int, Actor>? travellers;

        Actor? Member(int id)
        {
            travellers ??= g.Actors.Where(a => a.CaravanId != 0).ToDictionary(a => a.Id);
            var a = travellers.GetValueOrDefault(id);
            return a is { Alive: true, Detained: false, Companion: false, CaravanId: not 0 } ? a : null;
        }

        bool RoadAction(Actor a)
        {
            if (a.Detained || a.Companion) return false;
            if (a.BandId != 0 && g.Camps.Find(c => c.Id == a.BandId && !c.Destroyed) is { } camp)
            {
                Rob(a, camp);
                return true;
            }
            if (a.CaravanId == 0 || a.Hostile) return false;
            if (g.Caravans.Find(c => c.Id == a.CaravanId) is not { } party || Member(party.MerchantId) is not { } leader)
            {
                a.CaravanId = 0;
                a.HomeX = a.X;
                a.HomeY = a.Y;
                if (a.Role == Role.Animal) a.Description = "隊商とはぐれた荷馬。";
                return false;
            }
            if (a == leader) TravelRoad(a, party);
            else Escort(a, party, leader);
            return true;
        }

        void Rob(Actor a, BandCamp camp)
        {
            if (a.Bag.Any(i => i.Kind is Kind.Weapon or Kind.Armor))
            {
                if (a.Distance(camp.X, camp.Y, 0) <= 1) Roads.Bury(g, a, camp);
                else Approach(a, camp.X, camp.Y, 0);
                return;
            }
            if (a.Z != 0 || a.Distance(camp.X, camp.Y) > 36)
            {
                Approach(a, camp.X, camp.Y, 0);
                return;
            }

            // Bodies have priority over new victims, including fallen caravan guards.
            var body = g.Corpses.Where(b => b.Items.Count > 0 && a.Distance(b.X, b.Y, b.Z) <= 8 &&
                Clear(g, a.X, a.Y, b.X, b.Y, b.Z)).MinBy(b => a.Distance(b.X, b.Y));
            if (body != null)
            {
                if (!Roads.Recover(g, a, body) && body.Items.Count > 0) Approach(a, body.X, body.Y);
                return;
            }
            int hero = Perception.Hidden(a, p) ? int.MaxValue : a.Distance(p);
            var victim = Nearest(a, Math.Min(8, hero - 1), other => other.BandId == 0 && (other.CaravanId != 0 ||
                other.Companion || other.Role is Role.Resident or Role.Recruit or Role.Guard or Role.Merchant or Role.Captive));
            if (victim == null && hero <= 8 && Clear(g, a.X, a.Y, p.X, p.Y, 0)) victim = p;
            if (victim != null)
            {
                Fight(a, victim);
                return;
            }
            if (a.Pursuit != null && FollowTracks(a)) return;
            bool watch = (g.Turn / 30 + a.Id) % 2 == 0;
            int x = watch ? camp.WatchX : a.HomeX;
            int y = watch ? camp.WatchY : a.HomeY;
            if (a.Distance(x, y) > 0) Approach(a, x, y);
        }

        void Escort(Actor a, Caravan party, Actor leader)
        {
            if (a.Id == party.GuardId)
            {
                if (leader.Hostile)
                {
                    a.Hostile = true;
                    Fight(a, p);
                    return;
                }
                var foe = Nearest(a, 6, other => other.Hostile && other.CaravanId != party.Id &&
                    (other.BandId != 0 || other.Role is Role.Monster or Role.Beast or Role.Animal));
                if (foe != null) { Fight(a, foe); return; }
            }
            else if (a.Hunger < 40)
            {
                if (Edible(g, a.X, a.Y, a.Z, true)) EatPlant(g, a);
                else a.Hunger = 100; // The merchant carries fodder for long crossings.
            }
            var follow = a.Id == party.HorseId ? Member(party.GuardId) ?? leader : leader;
            if (a.Distance(follow) > 1) Approach(a, follow.X, follow.Y);
        }

        void TravelRoad(Actor a, Caravan party)
        {
            if (party.RestUntil > g.Turn) return;
            var way = g.Ways[party.Way];
            var destination = g.Site(party.Direction > 0 ? way.B : way.A)!;
            var horse = Member(party.HorseId);
            var guard = Member(party.GuardId);
            if (horse != null && a.Distance(horse) > 4 || guard != null && a.Distance(guard) > 4) return;
            if (a.Distance(destination.X, destination.Y, 0) <= 5)
            {
                if (horse != null && a.Distance(horse) > 2) return;
                Roads.Exchange(g, party, a, horse, destination);
                party.Direction = -party.Direction;
                party.Next = party.Direction > 0 ? 1 : way.Points.Count - 2;
                party.RestUntil = g.Turn + 2 * Game.TurnsPerHour;
                return;
            }
            if (!destination.IsTown)
            {
                if (!g.Site(party.Direction > 0 ? way.A : way.B)!.IsTown)
                {
                    a.CaravanId = 0;
                    a.HomeX = a.X;
                    a.HomeY = a.Y;
                    return;
                }
                party.Direction = -party.Direction;
                party.Next = Math.Clamp(party.Next + party.Direction, 0, way.Points.Count - 1);
            }
            var goal = way.Points[party.Next];
            if (a.Distance(goal.X, goal.Y) <= 1 && party.Next > 0 && party.Next < way.Points.Count - 1)
                goal = way.Points[party.Next += party.Direction];

            // Move one step along a surveyed segment. At a blocked crossing,
            // the same local pathfinder as townsfolk detours toward a near goal.
            int dx = Math.Sign(goal.X - a.X), dy = Math.Sign(goal.Y - a.Y);
            if (Open(a, a.X + dx, a.Y + dy, 0) && Drop(g.At(a.X, a.Y), g.At(a.X + dx, a.Y + dy)) == 0)
            {
                Step(a, a.X + dx, a.Y + dy, 0);
                return;
            }
            int tx = a.X + Math.Clamp(goal.X - a.X, -8, 8);
            int ty = a.Y + Math.Clamp(goal.Y - a.Y, -8, 8);
            Approach(a, tx, ty);
        }
    }
}
