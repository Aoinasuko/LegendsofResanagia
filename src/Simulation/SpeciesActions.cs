namespace Resanagia;

public static partial class Sim
{
    sealed partial class Neighborhood
    {
        readonly Dictionary<int, List<Actor>> parties = [];

        void FollowParent(Actor a)
        {
            // Youngsters left at home do not trail raiders to a distant town.
            bool Guardian(Actor other) => other.Raid == null && !other.Detained && !other.Companion &&
                (a.Parents is { } family
                    ? other.Id == family.Mother || other.Id == family.Father
                    : other.RaceId == a.RaceId && Family.Adult(other));
            var parent = Nearest(a, 12, Guardian);
            if (a.Hunger < 55 && a.Diet == Diet.Herbivore && Graze(a)) return;
            if (parent == null)
            {
                if (a.Distance(a.HomeX, a.HomeY, a.HomeZ) > 2) Approach(a, a.HomeX, a.HomeY, a.HomeZ);
                else if ((g.Turn + a.Id) % 6 == 0) Wander(a, 2);
                return;
            }
            if (a.Distance(parent) > 1) Approach(a, parent.X, parent.Y);
            else if (a.Hunger < 40 && parent.Hunger > 55)
            {
                parent.Hunger -= 10;
                a.Hunger += 10;
            }
        }

        // One roll per home and species, independent of the population of the
        // cave and of the random sequence used for combat near the player.
        void PlanRaids()
        {
            var groups = g.Actors.Where(a => a.Alive && a.Role == Role.Monster && a.Hostile &&
                    !a.IsBoss && !a.Companion && !a.Detained && a.BandId == 0 && a.CaravanId == 0 &&
                    a.Raid == null && a.Pursuit == null && a.Distance(a.HomeX, a.HomeY, a.HomeZ) <= 8 &&
                    Ecology.Of(a) is { RaidChance: > 0 } && Family.Adult(a))
                .GroupBy(a => (a.SiteId, Race: Family.RaceId(a), Area: a.SiteId == 0 ? Sector(a) : default));
            foreach (var group in groups)
            {
                var home = g.Site(group.Key.SiteId);
                var recruits = group.Where(a => a.Id != home?.FlasiaGuardianId)
                    .OrderBy(a => Math.Abs(a.HomeZ)).ToList();
                if (recruits.Count == 0) continue;
                var first = recruits[0];
                var rule = Ecology.Of(first)!;
                if (recruits.Count < rule.RaidMin) continue;
                var rng = ModApi.RandomFor(g, "Core.SpeciesRaid", first.Id, Markets.Date(g));
                if (rng.Next(100) >= rule.RaidChance) continue;
                var target = Inhabitants().Keys.Select(id => towns[id]).MinBy(t => first.Distance(t.X, t.Y));
                if (target == null || first.Distance(target.X, target.Y) > rule.RaidRadius) continue;

                int x = first.HomeX, y = first.HomeY;
                if (home != null && first.HomeZ != 0)
                {
                    var stair = g.Cells(home, 0).FirstOrDefault(c => ConnectedStair(c.X, c.Y, 0, Math.Sign(first.HomeZ)));
                    if (stair.Tile == null) continue;
                    (x, y) = (stair.X, stair.Y);
                }
                int party = g.Id();
                long timeout = g.Turn + 2 * Game.TurnsPerDay + 4 * first.Distance(target.X, target.Y);
                foreach (var fighter in recruits.Take(rng.Next(rule.RaidMin, rule.RaidMax + 1)))
                    fighter.Raid = new()
                    {
                        Party = party, Town = target.Id, RallyX = x, RallyY = y, Minimum = rule.RaidMin,
                        Retry = g.Turn + 4 * Game.TurnsPerHour, LeaveBy = timeout
                    };
            }
        }

        bool SpeciesAction(Actor a)
        {
            if (a.Raid is { Party: > 0 } raid) return SquadAction(a, raid);
            var rule = Ecology.Of(a);
            if (rule == null || !rule.Hunt && !rule.NestEggs && rule.PatrolChance == 0 || !Family.Adult(a))
                return false;
            bool laying = rule.NestEggs && (Eggs.Due(a, Markets.Date(g)) ||
                g.Minute >= 1380 && Eggs.Due(a, Markets.Date(g) + 1));
            if (!laying && rule.Hunt && a.Hunger < 85 &&
                Nearest(a, 9, other => other.Role == Role.Animal && !other.Companion && !other.Detained &&
                    other.CaravanId == 0) is { } prey)
            {
                Fight(a, prey);
                return true;
            }
            if (!rule.NestEggs && rule.PatrolChance == 0) return false;
            // Make a short excursion once per successful hourly roll. Leave
            // the remainder of the hour free to return along walkable ground.
            long phase = g.Turn + a.Id;
            if (!laying && a.Distance(a.HomeX, a.HomeY, a.HomeZ) <= rule.NestRadius &&
                phase % Game.TurnsPerHour < 12 &&
                WorldGen.Sample(g.Seed ^ 0x2A5D, a.Id, (int)(phase / Game.TurnsPerHour)) % 100 < rule.PatrolChance)
                Wander(a, rule.NestRadius);
            else if (a.Distance(a.HomeX, a.HomeY, a.HomeZ) > 0)
                Approach(a, a.HomeX, a.HomeY, a.HomeZ);
            return true;
        }

        bool SquadAction(Actor a, BeastRaidRoute route)
        {
            var party = parties[route.Party];
            if (g.Turn >= route.LeaveBy || !towns.TryGetValue(route.Town, out var town) || !town.IsTown)
            {
                route.Town = 0;
                int remaining = a.Distance(route.RallyX, route.RallyY);
                if (a.Z == 0 && remaining > 3)
                {
                    int x = a.X, y = a.Y;
                    March(a, route.RallyX, route.RallyY, route.Stalled);
                    if (a.Distance(route.RallyX, route.RallyY) < remaining) route.Stalled = 0;
                    else if (a.Distance(x, y) == 0) route.Stalled++;
                }
                else if (a.Distance(a.HomeX, a.HomeY, a.HomeZ) > 1)
                    Approach(a, a.HomeX, a.HomeY, a.HomeZ);
                else a.Raid = null;
                return true;
            }
            if (!route.Departed)
            {
                // Each member has to reach the surface via ordinary stairs.
                // The group leaves latecomers behind only if it has a quorum.
                bool Ready(Actor c) => c.Alive && c.Sleep == 0 && !Immobilized(c) &&
                    c.Distance(route.RallyX, route.RallyY, 0) <= 3;
                int ready = party.Count(Ready);
                if (ready == party.Count || g.Turn >= route.Retry)
                    foreach (var c in party)
                    {
                        if (c.Raid == null) continue;
                        if (ready >= route.Minimum && Ready(c)) c.Raid.Departed = true;
                        else c.Raid.Town = 0;
                    }
                if (!route.Departed)
                {
                    if (route.Town != 0 && !Ready(a)) Approach(a, route.RallyX, route.RallyY, 0);
                    return true;
                }
            }
            if (a.Z != 0)
            {
                Approach(a, route.RallyX, route.RallyY, 0);
                return true;
            }
            // Fall in behind the nearest surviving member to the destination.
            // Once in town, each fighter is free to engage a different target.
            if (a.Distance(town.X, town.Y) > Math.Max(town.RadiusX, town.RadiusY) + 12)
            {
                bool Marching(Actor c) => c.Alive && c.Z == 0 && c.Raid?.Town == town.Id && !Immobilized(c);
                var leader = party.Where(Marching).MinBy(c => c.Distance(town.X, town.Y))!;
                if (a.Distance(leader) > 2)
                {
                    if (route.Pursue(a.Distance(town.X, town.Y))) March(a, leader.X, leader.Y, route.Stalled);
                    return true;
                }
                if (party.Exists(c => Marching(c) && c.Distance(leader) > 4)) return true;
            }
            return AttackSettlement(a, town, route);
        }
    }
}
