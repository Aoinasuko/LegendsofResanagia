namespace Resanagia;

public sealed record Sighting(int Hero, int X, int Y, int Z, long Turn);
public sealed record Passage(int X, int Y, int Z, Sighting Landing);
public partial class Actor
{
    public Sighting? Pursuit;
}

public partial class Game
{
    public List<Passage> Tracks = [];
    public uint DistantState;
    internal bool PositionsChanged;
}

public static partial class Sim
{
    const int MemoryTurns = 32;
    static readonly (int X, int Y)[] Steps =
        [(0, 1), (1, 0), (0, -1), (-1, 0), (-1, -1), (1, -1), (1, 1), (-1, 1)];
    static int Detection(Actor a) => Math.Max(Gear.Range(a.Weapon),
        a.Role switch { Role.Guard => 15, _ when a.Schools != null => 10, Role.Monster => 6, _ => 8 });

    // A witness must see both the actor and the object being handled.
    internal static bool SeesAction(Game g, Actor witness, Actor actor, int x, int y)
    {
        if (!witness.Alive || witness.Sleep > 0 || Immobilized(witness) || witness.Z != actor.Z) return false;
        int range = Math.Min(Detection(witness), AnatomyRules.Sight(witness));
        return witness.Distance(actor) <= range && witness.Distance(x, y) <= range &&
            !Perception.Hidden(witness, actor) && Clear(g, witness.X, witness.Y, actor.X, actor.Y, actor.Z) &&
            (actor.X == x && actor.Y == y || Clear(g, witness.X, witness.Y, x, y, actor.Z));
    }

    // Only a witness remembers which floor a fleeing traveller reached. A
    // pursuer rounding a corner later can also pick up fresh tracks locally.
    static void WitnessTransition(Game g, int x, int y, int z)
    {
        var p = g.Player;
        var landing = new Sighting(p.Id, p.X, p.Y, p.Z, g.Turn);
        g.Tracks.Add(new Passage(x, y, z, landing));
        foreach (var a in g.Actors)
        {
            if (!a.Alive || !a.Hostile || a.Companion || a.Z != z || a.Sleep > 0) continue;
            // The traveller has already moved to the landing, so evaluate the
            // witness's senses at the old stair rather than across floors.
            int distance = a.Distance(x, y);
            if (distance <= Detection(a) && !Perception.Hidden(a, p, distance) && Clear(g, a.X, a.Y, x, y, z))
                a.Pursuit = landing;
        }
    }

    // All levels advance together. Search only occupied nearby sectors at the
    // actor's own Z. Keep occupancy current as turns are resolved in list order.
    sealed partial class Neighborhood
    {
        readonly Game g;
        readonly Actor p;
        readonly bool night;
        readonly Dictionary<long, Actor> occupied;
        readonly Dictionary<(int X, int Y, int Z), List<Actor>> sectors = [];
        readonly Dictionary<int, Site> towns = [];
        bool hasParty;
        static int Distance(int x, int y, int tx, int ty) => Math.Max(Math.Abs(tx - x), Math.Abs(ty - y));
        static (int X, int Y, int Z) Sector(Actor a) => (a.X >> 4, a.Y >> 4, a.Z);
        static bool Indexed(Actor a) => a.Hostile || a.Companion || a.Role is Role.Monster or Role.Animal or Role.Beast or Role.Resident or Role.Guard or Role.Merchant or Role.Recruit or Role.Captive;

        public Neighborhood(Game game)
        {
            g = game;
            stores = Sharing.Sources(g).ToList();
            p = g.Player;
            night = g.Minute < 360 || g.Minute >= 1080;
            g.Tracks.RemoveAll(t => t.Landing.Hero != p.Id || g.Turn - t.Landing.Turn > MemoryTurns);
            occupied = new(g.Actors.Count + 1);
            foreach (var s in g.Sites)
            {
                if (!s.IsTown) continue;
                towns[s.Id] = s;
                if (s.Dispute != null || s.MurdererId != 0) ReviewDispute(s);
            }
            if (g.Minute < Game.MinutesPerTurn && towns.Count > 0) PlanRaids();
            IndexActors();
        }

        // One ignition can move several actors outside Step in the same tick.
        void IndexActors()
        {
            g.PositionsChanged = false;
            occupied.Clear();
            sectors.Clear();
            herds.Clear();
            parties.Clear();
            hasParty = false;
            occupied[Game.Index(p.X, p.Y, p.Z)] = p;
            foreach (var a in g.Actors)
            {
                if (!a.Alive) continue;
                if (a.Distance(p) <= 20) CreatureLore.Observe(g, a);
                occupied[Game.Index(a.X, a.Y, a.Z)] = a;
                if (a.Companion) hasParty = true;
                if (Indexed(a)) AddToSector(a);
                if (a.Raid is { Party: > 0 } raid)
                {
                    if (a.Companion || !a.Hostile || a.Detained || a.Role != Role.Monster) a.Raid = null;
                    else
                    {
                        if (!parties.TryGetValue(raid.Party, out var party)) parties[raid.Party] = party = [];
                        party.Add(a);
                    }
                }
                if (a.Lifestyle == BeastLifestyle.Herd && a.BeastHerdId != 0)
                {
                    if (!herds.TryGetValue(a.BeastHerdId, out var herd)) herds[a.BeastHerdId] = herd = [];
                    herd.Add(a);
                }
            }
        }

        void AddToSector(Actor a)
        {
            var key = Sector(a);
            if (!sectors.TryGetValue(key, out var group)) sectors[key] = group = [];
            group.Add(a);
        }

        bool OffDuty(Actor a)
        {
            if (a.Tireless) return false;
            if (a.Raid is { Party: > 0 }) return !night;
            if (a.Role == Role.Guard && a.CaravanId == 0) return night != a.NightShift;
            if (Markets.Fixed(a)) return Doors.AfterHours(g);
            bool nocturnal = a.Cycle == ActivityCycle.Nocturnal;
            if (a.CaravanId != 0 || a.Role is Role.Resident or Role.Merchant or Role.Recruit or Role.Captive)
                return nocturnal ? g.Minute is >= 600 and < 1080 : g.Minute is >= 1320 or < 360;
            return nocturnal != night;
        }

        // Decisions cost actions, but the gauge is always updated by the world clock.
        // Companions camp with the player. Guards keep their watch rotation.
        bool RestAction(Actor a)
        {
            if (a.Tireless) return false;
            if (a.Rest == 0) return true;
            bool sleeping = a.Sleep > 0;
            bool inactive = a.Companion ? p.Sleep > 0 : OffDuty(a);
            bool foraging = !a.Companion && a.Role is Role.Animal or Role.Beast && a.Hunger < 55;
            if (sleeping && a.Rest < Actor.MaxRest / 4) return true;
            bool tracking = a.Pursuit is { } last && last.Hero == p.Id && g.Turn - last.Turn <= MemoryTurns;
            if (a.Alert > 0 || a.Flight != null || a.Quarry != 0 || a.ChargingSkill != null || tracking ||
                (!inactive || foraging) && a.Rest > Game.TurnsPerHour)
            {
                a.Sleep = 0;
                return false;
            }
            if (sleeping) return true;
            if ((a.Detained || ReachBed(a)) && a.Alive && !Immobilized(a) && a.Alert == 0)
                a.Sleep = 1;
            return true;
        }

        bool Open(Actor a, int x, int y, int z)
        {
            if (!g.Inside(x, y, z)) return false;
            var tile = g.At(x, y, z);
            if (!tile.Walkable || tile.Terrain == Terrain.Lava || tile.ClosedDoor && !Doors.CanOpen(g, a, tile)) return false;
            if (a.Marine && !tile.Aquatic) return false;
            if (tile.Aquatic && !CanFloat(a) && !(a.Companion && p.Boat && z == 0)) return false;
            if (z != 0 && !WaterPassage(g.At(a.X, a.Y, a.Z), tile)) return false;
            return !occupied.TryGetValue(Game.Index(x, y, z), out var other) || !other.Alive;
        }

        void Step(Actor a, int x, int y, int z)
        {
            if (CharmStalls(g, a)) return;
            if (a.Confusion > 0 && a.Z == z && a.Distance(x, y) == 1 && g.Roll(3) == 0)
            {
                var delta = g.Pick(Steps);
                if (Open(a, a.X + delta.X, a.Y + delta.Y, z)) (x, y) = (a.X + delta.X, a.Y + delta.Y);
            }
            if (a.Z == z && g.At(x, y, z) is { ClosedDoor: true } door)
            {
                Doors.OpenFor(g, a, x, y, door);
                return;
            }
            var oldSector = Sector(a);
            long oldCell = Game.Index(a.X, a.Y, a.Z);
            // An effect can move an actor outside Step between two actions.
            // Remove its indexed position without evicting a new occupant.
            bool displaced = occupied.GetValueOrDefault(oldCell) != a;
            if (displaced)
            {
                foreach (var (cell, actor) in occupied)
                    if (actor == a) { occupied.Remove(cell); break; }
            }
            else occupied.Remove(oldCell);
            if (a.Z == z) Relocate(g, a, x, y);
            else
            {
                (a.X, a.Y, a.Z) = (x, y, z);
                Arrive(g, a);
            }
            occupied[Game.Index(a.X, a.Y, a.Z)] = a;
            if (displaced || oldSector != Sector(a))
            {
                if (displaced)
                {
                    foreach (var group in sectors.Values)
                        if (group.Remove(a)) break;
                }
                else sectors.GetValueOrDefault(oldSector)?.Remove(a);
                if (Indexed(a)) AddToSector(a);
            }
        }

        bool ConnectedStair(int x, int y, int z, int dz)
        {
            Tile here = g.At(x, y, z);
            if (!(dz > 0 ? here.Up : here.Down)) return false;
            Tile there = g.At(x, y, z + dz);
            return there.Walkable && (dz > 0 ? there.Down : there.Up);
        }

        bool StraightPath(Actor a, int tx, int ty, int reach)
        {
            // Sight extends across a shaft or lava, but a direct walking
            // shortcut must not drag a pursuer back into a dead end.
            int dx = Math.Sign(tx - a.X), dy = Math.Sign(ty - a.Y);
            int distance = a.Distance(tx, ty) - reach;
            if (distance > 32) return false;
            var prior = g.At(a.X, a.Y, a.Z);
            for (int i = 1; i <= distance; i++)
            {
                int x = a.X + i * dx, y = a.Y + i * dy;
                if (!Open(a, x, y, a.Z)) return false;
                var next = g.At(x, y, a.Z);
                if (Drop(prior, next) > 0) return false;
                prior = next;
            }
            return true;
        }

        void UseStair(Actor a, int dz)
        {
            int z = a.Z + dz;
            foreach (var slot in LandingArea(g, a.X, a.Y, z, 1))
            {
                if (!Open(a, slot.X, slot.Y, z)) continue;
                bool visible = CanSee(g, a);
                bool rope = g.At(a.X, a.Y, a.Z).Rope?.Connects(z) == true;
                Step(a, slot.X, slot.Y, z);
                if (a.Z == z && (visible || CanSee(g, a)))
                    g.Log(Loc.T(rope ? "Daily.RopeActor" : "Log.SimAi.UseStair.03", a.DisplayName(g),
                        Loc.T(dz > 0 ? "Log.SimAi.UseStair.01" : "Log.SimAi.UseStair.02")));
                return;
            }
        }

        readonly PriorityQueue<(int X, int Y, int FirstX, int FirstY, int Cost), int> frontier = new();
        readonly Dictionary<(int X, int Y), int> best = [];
        // Search one floor per decision. A stair is a goal only if both ends
        // exist. Replan on the next turn, including when another creature moves.
        void Approach(Actor a, int tx, int ty, int? targetZ = null)
        {
            int z = a.Z, dz = Math.Sign((targetZ ?? z) - z);
            if (dz == 0 && (a.Distance(tx, ty) == 0 || !g.Inside(tx, ty, z))) return;
            if (dz != 0 && ConnectedStair(a.X, a.Y, z, dz)) { UseStair(a, dz); return; }
            int reach = dz == 0 && !Open(a, tx, ty, z) ? 1 : 0;
            if (dz == 0 && a.Distance(tx, ty) <= reach) return;
            if (dz == 0 && (a.X == tx || a.Y == ty || Math.Abs(a.X - tx) == Math.Abs(a.Y - ty)))
            {
                int nx = a.X + Math.Sign(tx - a.X), ny = a.Y + Math.Sign(ty - a.Y);
                if (StraightPath(a, tx, ty, reach))
                {
                    Step(a, nx, ny, z);
                    return;
                }
            }
            frontier.Clear();
            best.Clear();
            best[(a.X, a.Y)] = 0;
            frontier.Enqueue((a.X, a.Y, a.X, a.Y, 0), 0);
            int budget = dz != 0 || a.Companion ? 512 : 160;
            while (--budget >= 0 && frontier.TryDequeue(out var pos, out _))
            {
                if (best[(pos.X, pos.Y)] < pos.Cost) continue;
                if (dz != 0 ? ConnectedStair(pos.X, pos.Y, z, dz) : Distance(pos.X, pos.Y, tx, ty) <= reach)
                {
                    Step(a, pos.FirstX, pos.FirstY, z);
                    return;
                }
                var from = g.At(pos.X, pos.Y, z);
                foreach (var move in Steps)
                {
                    int x = pos.X + move.X, y = pos.Y + move.Y;
                    if (best.TryGetValue((x, y), out int oldCost) && oldCost <= pos.Cost + 1) continue;
                    if (!Open(a, x, y, z)) continue;
                    int cost = pos.Cost + 1 + Drop(from, g.At(x, y, z)) * 3;
                    if (cost >= best.GetValueOrDefault((x, y), int.MaxValue)) continue;
                    best[(x, y)] = cost;
                    frontier.Enqueue((x, y, pos.Cost == 0 ? x : pos.FirstX, pos.Cost == 0 ? y : pos.FirstY, cost),
                        cost + Distance(x, y, tx, ty));
                }
            }
        }

        void Wander(Actor a, int radius)
        {
            var delta = g.Pick(Steps);
            int x = a.X + delta.X, y = a.Y + delta.Y;
            if (Distance(x, y, a.HomeX, a.HomeY) > radius || !Open(a, x, y, a.Z)) return;
            Tile dest = g.At(x, y, a.Z);
            if (Drop(g.At(a.X, a.Y, a.Z), dest) == 0 && dest.Terrain != Terrain.Stairs &&
                (dest.Terrain != Terrain.Door || a.Role is Role.Monster or Role.Demon or Role.Giant or Role.Beast))
                Step(a, x, y, a.Z);
        }

        Actor? Nearest(Actor a, int limit, Func<Actor, bool> valid)
        {
            Actor? nearest = null;
            int minX = (a.X - limit) >> 4, maxX = (a.X + limit) >> 4, minY = (a.Y - limit) >> 4, maxY = (a.Y + limit) >> 4;
            for (int y = minY; y <= maxY; y++)
                for (int x = minX; x <= maxX; x++)
                {
                    if (!sectors.TryGetValue((x, y, a.Z), out var group)) continue;
                    foreach (var other in group)
                    {
                        if (!other.Alive || a == other || !valid(other)) continue;
                        int d = a.Distance(other);
                        if (d <= limit && !Perception.Hidden(a, other) && Clear(g, a.X, a.Y, other.X, other.Y, a.Z))
                        {
                            nearest = other;
                            limit = d - 1;
                        }
                    }
                }
            return nearest;
        }

        void Fight(Actor a, Actor target)
        {
            if (Perception.Hidden(a, target)) return;
            if (target == p) a.Pursuit = new Sighting(p.Id, p.X, p.Y, p.Z, g.Turn);
            if (NpcActions.Act(g, a, target) || Tactics.Act(g, a, target) ||
                MartialArts.TryNpcArt(g, a, target) || Skill(g, a, target)) return;
            if (Gear.Range(a.Weapon) > 1 && Shoot(g, a, target)) return;
            if (a.Distance(target) <= 1) Strike(g, a, target);
            else Approach(a, target.X, target.Y);
        }

        void Companion(Actor a)
        {
            if (a.Hunger <= 20 && g.HungerTick)
            {
                if (a.Diet == Diet.Herbivore && Edible(g, a.X, a.Y, a.Z, true)) EatPlant(g, a);
                else if (a.Hunger == 20) g.Log(Loc.T("Log.SimAi.Companion.01", a.DisplayName(g)));
            }
            if (!Family.Child(a) && (a.Distance(p) <= 4 || a.Z != p.Z))
            {
                int reach = EnemySkills.Reach(a, 3);
                var foe = Nearest(a, Math.Max(reach, Gear.Range(a.Weapon)), other => other.Hostile && !other.Companion);
                if (foe != null) { Fight(a, foe); return; }
            }
            if (VisitStorage(a)) return;
            if (a.Z == p.Z && a.Distance(p) is > 1 and <= 32) Approach(a, p.X, p.Y);
        }

        void Citizen(Actor a)
        {
            if (DisputeAction(a)) return;
            if (a.Role == Role.Guard)
            {
                int range = Math.Clamp(7 + Personality.Change(a, TraitEffect.Intervention), 1, 12);
                var foe = Nearest(a, range, other => other.Hostile && !other.Companion &&
                    other.Role is Role.Monster or Role.Beast or Role.Animal or Role.Giant or Role.Demon);
                if (foe != null) { Fight(a, foe); return; }
                if (VisitStorage(a)) return;
                if ((g.Turn + a.Id) % 2 == 0 && towns.TryGetValue(a.SiteId, out var s)) Patrol(a, s);
            }
            else WorkNearHome(a);
        }

        bool Hunt(Actor a)
        {
            var prey = Nearest(a, 9, other => other.Role == Role.Animal && other.Diet != Diet.Carnivore &&
                !other.Companion && !RelatedBeast(a, other));
            bool canAmbush = a.Distance(p) <= (p.Sleep > 0 ? 10 : 4) && !Perception.Hidden(a, p) && Clear(g, a.X, a.Y, p.X, p.Y, a.Z);
            if (canAmbush && (prey == null || a.Distance(p) < a.Distance(prey)))
            {
                a.Hostile = true;
                a.Alert = 8;
                if (CanSee(g, a)) g.Log(Loc.T("Log.SimAi.Hunt.01", a.DisplayName(g)));
                Fight(a, p);
                return true;
            }
            if (prey == null) return false;
            Fight(a, prey);
            return true;
        }

        bool Graze(Actor a)
        {
            if (Edible(g, a.X, a.Y, a.Z, true)) { EatPlant(g, a); return true; }
            for (int r = 1; r <= 6; r++)
                for (int x = a.X - r; x <= a.X + r; x++)
                    for (int y = a.Y - r; y <= a.Y + r; y++)
                    {
                        if (a.Distance(x, y) == r && Edible(g, x, y, a.Z, true) && Open(a, x, y, a.Z))
                        {
                            Approach(a, x, y);
                            return true;
                        }
                    }
            return false;
        }

        void WildlifeTurn(Actor a)
        {
            if (a.Territorial && a.Distance(p) <= 2 && !Perception.Hidden(a, p) && Clear(g, a.X, a.Y, p.X, p.Y, a.Z))
            {
                a.Sleep = 0;
                a.Hostile = true;
                a.Alert = 6;
                g.Log(Loc.T("Log.SimAi.WildlifeTurn.01", a.DisplayName(g)));
                Fight(a, p);
                return;
            }
            if (a.Diet == Diet.Herbivore && a.Alert > 0 &&
                Nearest(a, 4, c => c.Diet == Diet.Carnivore && !c.Companion && !RelatedBeast(a, c)) is { } predator)
            {
                if (a.Territorial) Fight(a, predator);
                else
                {
                    int x = a.X + Math.Sign(a.X - predator.X), y = a.Y + Math.Sign(a.Y - predator.Y);
                    if (Open(a, x, y, a.Z) && Drop(g.At(a.X, a.Y, a.Z), g.At(x, y, a.Z)) == 0 && g.Roll(4) != 0)
                        Step(a, x, y, a.Z);
                }
                return;
            }
            if (FeedBeast(a)) return;
            if (RoamingBeast(a)) { Migrate(a); return; }
            if (a.Role == Role.Beast && a.Z == a.HomeZ && a.Distance(a.HomeX, a.HomeY) > 24)
            {
                TravelStep(a, Math.Sign(a.HomeX - a.X), Math.Sign(a.HomeY - a.Y));
                return;
            }
            if (a.Distance(a.HomeX, a.HomeY, a.HomeZ) > 8) Approach(a, a.HomeX, a.HomeY, a.HomeZ);
            else if (g.Roll(4) == 0) Wander(a, 8);
        }

        bool FollowTracks(Actor a)
        {
            if (a.Pursuit is not { } last || last.Hero != p.Id || g.Turn - last.Turn > MemoryTurns)
            {
                a.Pursuit = null;
                return false;
            }
            // Follow local footprints across rooms and stairs. A visible
            // print or one reachable in four steps can extend the chase.
            for (int j = g.Tracks.Count - 1; j >= 0; j--)
            {
                var t = g.Tracks[j];
                if (t.Landing.Turn <= last.Turn) break;
                if (t.Z == a.Z && a.Distance(t.X, t.Y) <= 4 &&
                    (Clear(g, a.X, a.Y, t.X, t.Y, a.Z) || LandingArea(g, a.X, a.Y, a.Z, 4).Contains((t.X, t.Y))))
                {
                    last = t.Landing;
                    a.Pursuit = last;
                    break;
                }
            }
            if (a.Distance(last.X, last.Y, last.Z) == 0)
            {
                a.Pursuit = null;
                return false;
            }
            Approach(a, last.X, last.Y, last.Z);
            return true;
        }

        void Hostile(Actor a)
        {
            int d = Perception.Hidden(a, p) ? int.MaxValue : a.Distance(p);
            int range = EnemySkills.Reach(a, Detection(a));
            if (a.Wits == Intellect.無し && a.Role == Role.Monster && d > 1)
            {
                // A mindless creature responds to contact, but cannot track an unseen foe.
                var neighbor = Nearest(a, 1, other => other.Companion);
                if (neighbor != null) Fight(a, neighbor);
                else if (d <= range && Gear.Range(a.Weapon) > 1 && Shoot(g, a, p)) return;
                else if (d <= range && a.Skills.Count > 0 && g.Roll(3) == 0) Skill(g, a, p);
                else if (!SpeciesAction(a)) Wander(a, 5);
                return;
            }
            if (a.Role is Role.Animal or Role.Beast && a.Alert == 0 && d > 4 && a.Affinity > -100)
            {
                a.Hostile = false;
                a.Pursuit = null;
                return;
            }
            Actor? target = hasParty && !a.Rebel ? Nearest(a, Math.Min(range, d - 1), c => c.Companion) : null;
            if (target == null && d <= range && Clear(g, a.X, a.Y, p.X, p.Y, a.Z)) target = p;
            if (target != null)
            {
                a.Sleep = 0;
                Fight(a, target);
                return;
            }
            if (a.Pursuit != null && FollowTracks(a)) return;
            if (a.Role == Role.Monster && SpeciesAction(a)) return;
            if (RoamingBeast(a)) { WildlifeTurn(a); return; }
            if (a.Distance(a.HomeX, a.HomeY, a.HomeZ) > 0) Approach(a, a.HomeX, a.HomeY, a.HomeZ);
            else if (a.Role == Role.Monster && (g.Turn + a.Id) % 16 == 0) Wander(a, 2);
        }

        public void Act()
        {
            // Keep unseen wildlife and patrols from altering local combat rolls.
            if (g.DistantState == 0) g.DistantState = (uint)g.Seed | 1u;
            // A settlement can fall during an action and spawn new actors at a memorial.
            for (int i = 0, count = g.Actors.Count; i < count; i++)
            {
                var a = g.Actors[i];
                if (!a.Alive) continue;
                bool distant = !a.Companion && a.Distance(p) > 24;
                uint local = g.State;
                if (distant) g.State = g.DistantState;
                Metabolize(g, a);
                a.ActionCredit += Speed(a);
                int actions = a.SweptAt == g.Turn ? 0 : a.ActionCredit / 100;
                a.ActionCredit %= 100;
                for (int action = 0; action < actions && a.Alive && p.Alive && !Immobilized(a); action++)
                {
                    if (g.PositionsChanged) IndexActors();
                    if (RestAction(a)) continue;
                    if (a.Detained && !a.Companion) continue;
                    if (Controlled(a) && CharmedAction(a)) continue;
                    if (JusticeAction(a)) continue;
                    if (a.ChargingSkill is { } pending && EnemySkills.Resume(g, a, pending)) continue;
                    if (a.BornOn >= 0 && !a.Companion && a.CaravanId == 0 && a.Role is Role.Animal or Role.Monster &&
                        a.Alert == 0 && !Family.Adult(a)) { FollowParent(a); continue; }
                    if (NpcActions.Active && NpcActions.Act(g, a, null)) continue;
                    if ((a.Bag.Count > 0 || a.Wits == Intellect.高い && a.Schools != null) && Tactics.Act(g, a)) continue;
                    if (RoadAction(a)) continue;
                    if (BeastRaid(a)) continue;
                    if (a.Companion) Companion(a);
                    else if (a.Hostile) Hostile(a);
                    else if (a.Role is Role.Animal or Role.Beast) WildlifeTurn(a);
                    else if (a.Role == Role.Monster && SpeciesAction(a)) continue;
                    else if (a.Role != Role.Captive) Citizen(a);
                }
                if (distant) { g.DistantState = g.State; g.State = local; }
                if (!p.Alive) return;
            }
        }
    }
}

