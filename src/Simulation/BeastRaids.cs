using System.Text.Json.Serialization;

namespace Resanagia;

public sealed class BeastRaidRoute
{
    public int Town, Nearest = int.MaxValue, Stalled;
    public long Retry;
    public HashSet<int>? Blocked;
    // Wild raiding beasts pick another settlement. A squad keeps its common
    // destination until it is time to return through the same entrance.
    public int Party, RallyX, RallyY, Minimum;
    public bool Departed;
    public long LeaveBy;

    internal void Abandon()
    {
        (Blocked ??= []).Add(Town);
        Town = 0;
    }

    internal bool Pursue(int remaining)
    {
        if (remaining < Nearest)
        {
            Nearest = remaining;
            Stalled = 0;
        }
        else if (++Stalled >= Game.TurnsPerHour)
        {
            Abandon();
            return false;
        }
        return true;
    }
}

public partial class Actor
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public BeastRaidRoute? Raid;
}

public static partial class Sim
{
    sealed partial class Neighborhood
    {
        // Built at most once per turn, only on departure or inside a settlement.
        Dictionary<int, List<Actor>>? inhabitants;

        static bool RaidVictim(Actor local) => local.Alive && local.Z == 0 && !local.Companion &&
            local.CaravanId == 0 && local.Role is Role.Resident or Role.Merchant or Role.Recruit or Role.Guard;

        Dictionary<int, List<Actor>> Inhabitants()
        {
            if (inhabitants != null) return inhabitants;
            inhabitants = [];
            foreach (var local in g.Actors)
            {
                if (!RaidVictim(local) || !towns.TryGetValue(local.SiteId, out var site) ||
                    local.Distance(site.X, site.Y) > Math.Max(site.RadiusX, site.RadiusY) + 12) continue;
                if (!inhabitants.TryGetValue(site.Id, out var group)) inhabitants[site.Id] = group = [];
                group.Add(local);
            }
            return inhabitants;
        }

        bool BeastRaid(Actor a)
        {
            if (a.Role != Role.Beast || a.Lifestyle != BeastLifestyle.Raider) return false;
            if (!RoamingBeast(a))
            {
                a.Raid = null;
                return false;
            }
            if (a.Z != 0) { Migrate(a); return true; }
            var route = a.Raid ??= new();
            if (route.Town == 0 || !towns.TryGetValue(route.Town, out var town) || !town.IsTown)
            {
                if (g.Turn < route.Retry) return false;
                town = Inhabitants().Where(e => route.Blocked?.Contains(e.Key) != true &&
                        towns[e.Key].IsTown && e.Value.Exists(RaidVictim))
                    .Select(e => towns[e.Key]).MinBy(s => a.Distance(s.X, s.Y));
                if (town == null)
                {
                    route.Town = 0;
                    route.Blocked = null;
                    route.Retry = g.Turn + Game.TurnsPerHour;
                    if (a.Alert == 0) a.Hostile = false;
                    return false;
                }
                route.Town = town.Id;
                route.Nearest = int.MaxValue;
                route.Stalled = 0;
            }

            return AttackSettlement(a, town, route);
        }

        bool AttackSettlement(Actor a, Site town, BeastRaidRoute route)
        {
            int distance = a.Distance(town.X, town.Y);
            bool nearby = distance <= Math.Max(town.RadiusX, town.RadiusY) + 12;
            if (nearby) a.Hostile = true; // Normal patrols and caravan guards can now intercept it.
            else if (route.Party == 0 && a.Alert == 0) a.Hostile = false;
            if (a.Hostile)
            {
                int range = EnemySkills.Reach(a, Detection(a));
                var victim = Nearest(a, range, other => other.Companion || RaidVictim(other) && other.SiteId == town.Id);
                if (a.Distance(p) <= range && (victim == null || a.Distance(p) < a.Distance(victim)) &&
                    !Perception.Hidden(a, p) && Clear(g, a.X, a.Y, p.X, p.Y, 0)) victim = p;
                if (victim != null)
                {
                    // A visible villager can still be across a ravine. Do not
                    // spend the rest of the beast's life waiting for a bridge.
                    if (!route.Pursue(a.Distance(victim))) return true;
                    int hp = victim.Hp.Sum();
                    Fight(a, victim);
                    if (a.Distance(victim) <= 1 || victim.Hp.Sum() < hp) route.Stalled = 0;
                    return true;
                }
            }
            if (route.Party == 0 && FeedBeast(a)) return true;
            int tx = town.X, ty = town.Y;
            if (nearby)
            {
                var local = Inhabitants().GetValueOrDefault(town.Id)?.Where(RaidVictim)
                    .Where(c => !Perception.Hidden(a, c)).MinBy(a.Distance);
                if (local == null)
                {
                    route.Abandon();
                    return true;
                }
                (tx, ty) = (local.X, local.Y);
            }

            // Faraway towns are thousands of tiles apart. Keep walking one tile
            // per action and ask the local pathfinder only about nearby barriers.
            int remaining = a.Distance(tx, ty);
            if (!route.Pursue(remaining)) return true;
            March(a, tx, ty, route.Stalled);
            return true;
        }

        void March(Actor a, int tx, int ty, int stalled)
        {
            int dx = Math.Sign(tx - a.X), dy = Math.Sign(ty - a.Y);
            if (a.Distance(tx, ty) <= 10)
                Approach(a, tx, ty);
            else if (Open(a, a.X + dx, a.Y + dy, 0) && Drop(g.At(a.X, a.Y), g.At(a.X + dx, a.Y + dy)) == 0)
                Step(a, a.X + dx, a.Y + dy, 0);
            else if (stalled < 2)
                Approach(a, a.X + Math.Clamp(tx - a.X, -6, 6), a.Y + Math.Clamp(ty - a.Y, -6, 6));
            else
                TravelStep(a, -dy, dx);
        }
    }
}
