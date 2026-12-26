namespace Resanagia;

public partial class Game
{
    // Keys are tile indices. Only recently picked plants need saved state.
    public Dictionary<long, long> Regrows = [];

    // Player actions normally happen just before their world tick. Currents
    // and NPC actions happen within it. This flag belongs to the call stack.
    internal bool InWorldTick;
}

public static partial class Sim
{

    static readonly int[] Seasons = [0, 6, -3, -11];
    public static int Temperature(Game g, int x, int y) => Temperature(g, x, y, g.Player.Z);
    public static int Temperature(Game g, int x, int y, int z)
    {
        Tile t = g.At(x, y, z);
        int modifier = Liquid(t) ? (t.Terrain == Terrain.Lava ? FlowRules.Lava : FlowRules.Water).Temperature : 0;
        return modifier + Ambient(t, z, g);
    }

    static int Ambient(Tile t, int z, Game g)
    {
        if (t.Facility != Facility.None && t.Terrain == Terrain.Floor) return 19;
        if (z < 0 && t.Aquatic) return Math.Max(3, BiomeData.Of(t.Biome).Temperature - 5 + z / 2);
        if (z < 0 && (t.SiteId != 0 || t.Mine))
            return t.Terrain == Terrain.Lava ? 60 : 12 + Math.Min(4, -z) + (-z / 8) + (z < -50 ? 5 : 0);
        if (z > 0 && t.SiteId != 0) return 18 - z / 8;
        return SurfaceTemperature(t, g.Day, g.Minute);
    }

    internal static int SurfaceTemperature(Tile t, int day, int minute)
    {
        int ground = BiomeData.Of(t.Biome).Temperature - Math.Max(0, t.Height - 6) / 2;
        int diurnal = BiomeData.Of(t.Biome).DaySwing;
        int cycle = (int)Math.Round(diurnal * Math.Cos((minute - 840) * Math.PI / 720.0));
        int bonus = t.Terrain switch { Terrain.Lava => 35, Terrain.Water or Terrain.Oasis => -5, _ => 0 };
        return ground + Seasons[day / 30] + cycle + bonus;
    }

    public static int Radius(Game g)
    {
        var p = g.Player;
        int vision = AnatomyRules.Sight(p);
        if (p.Z < 0 && g.At(p.X, p.Y, p.Z).Aquatic) return Math.Min(4, vision);
        bool underground = p.Z < 0 && g.At(p.X, p.Y, p.Z) is { SiteId: not 0 } or { Mine: true };
        int radius = underground ? 4 : g.Minute switch
        {
            >= 360 and < 1080 => 20,
            >= 300 and < 1140 => 10,
            _ => 4
        };
        if (p.Torch > 0) radius = Math.Max(12, radius);
        if (radius < 16) radius = Math.Max(radius, Wonders.EternalRadius(p));
        return Math.Min(vision, radius);
    }

    // Integer ray excludes its origin and includes the destination. The first
    // opaque cell remains visible, even though nothing behind it is revealed.
    internal static IEnumerable<(int x, int y)> Line(int x, int y, int toX, int toY)
    {
        int dx = Math.Abs(toX - x), dy = -Math.Abs(toY - y), sx = Math.Sign(toX - x), sy = Math.Sign(toY - y);
        int error = dx + dy;
        while (x != toX || y != toY)
        {
            int d = 2 * error;
            if (d >= dy) { error += dy; x += sx; }
            if (d <= dx) { error += dx; y += sy; }
            yield return (x, y);
        }
    }

    internal static bool Clear(Game g, int x, int y, int toX, int toY, int z)
    {
        foreach (var (cx, cy) in Line(x, y, toX, toY))
        {
            if (cx == toX && cy == toY) return true;
            if (g.At(cx, cy, z).Opaque) return false;
        }
        return true;
    }

    public static bool CanSee(Game g, int x, int y) => CanSee(g, x, y, g.Player.Z);
    public static bool CanSee(Game g, int x, int y, int z)
    {
        Actor p = g.Player;
        if (z != p.Z || !g.Inside(x, y, z)) return false;
        int radius = Radius(g);
        int dx = x - p.X, dy = y - p.Y;
        if (Math.Abs(dx) > 20 || Math.Abs(dy) > 20) return false;
        if (radius == 1) return Math.Abs(dx) <= 1 && Math.Abs(dy) <= 1;
        int squared = dx * dx + dy * dy;
        if (squared > 100 && AnatomyRules.Sight(p) < 20) return false;
        return (squared <= radius * radius || squared <= 400 && Construction.Lit(g, x, y, z)) &&
            Clear(g, p.X, p.Y, x, y, z);
    }

    static bool Protected(Tile t) => t.BridgeMaterial != null || t.Terrain is Terrain.Stairs or Terrain.Bridge or Terrain.Road;
    static int Drop(Tile from, Tile to) =>
        Protected(from) || Protected(to) || from.Aquatic || to.Aquatic ? 0 : Math.Max(0, from.Height - to.Height - 2);

    static void Relocate(Game g, Actor a, int x, int y)
    {
        var from = g.At(a.X, a.Y, a.Z);
        a.X = x; a.Y = y;
        ResolveStep(g, a, from, g.At(x, y, a.Z));
    }

    static void ResolveStep(Game g, Actor a, Tile from, Tile tile)
    {
        int fall = Drop(from, tile);
        if (tile.Aquatic || tile.Terrain is Terrain.Oasis or Terrain.Water or Terrain.Sea) Extinguish(g, a);
        FallDamage(g, a, fall);
        if (tile.Aquatic && a.Alive) EnterWater(g, a);
        Arrive(g, a);
    }

    internal static bool CanTradePlaces(Game g, Actor other, Tile from, Tile to)
    {
        if (other.Hostile || other.Sleep > 0 || Immobilized(other) || Perception.Hidden(g, other) ||
            other.CustodyState is Custody.Cage or Custody.Cell or Custody.Escort) return false;
        // A friendly step must not push a bystander into a fall or strand a swimmer.
        if (!to.Walkable || to.Terrain == Terrain.Lava || other.Marine && !to.Aquatic) return false;
        if (Drop(from, to) > 0 && !CanFly(other) && !other.Passives.Contains("Feather")) return false;
        return !to.Aquatic || CanFloat(other) || other.Companion && g.Player.Boat && other.Z == 0;
    }

    // Resolve contact on arrival even if a fast actor can move again before
    // the next world tick, including a landing on a different floor.
    internal static void Arrive(Game g, Actor a)
    {
        var tile = g.At(a.X, a.Y, a.Z);
        if (a.Alive) WaterContact(g, a, tile);
        if (a.Alive && tile is { Terrain: Terrain.Lava, BridgeMaterial: null } lava)
        {
            LavaContact(g, a, lava);
            if (!a.Alive) return;
        }
        if (a.Alive && a.Burning > 0 && g.At(a.X, a.Y, a.Z).Rope is { } rope)
        {
            FlameContact(g, a.X, a.Y, a.Z);
            if (rope.Hanging && g.At(a.X, a.Y, a.Z).Rope == null) return; // LandFall resolved contact.
        }
        if (g.Furnishings.Count != 0) Construction.Enter(g, a);
        if (a == g.Player)
        {
            g.ChartSurroundings();
            CreatureLore.ObserveVisible(g);
            Errands.Arrived(g);
            Flasias.Warn(g);
        }
        else if (a.Distance(g.Player) <= 20) CreatureLore.Observe(g, a);
        if (a.Alive && a.Z == 0 && !g.At(a.X, a.Y).Aquatic) Farming.Contact(g, a);
        if (a.Alive && g.Fields.Count != 0) Discipline.Cross(g, a);
        if (a.Alive) Traps.Step(g, a);
    }

    static void FallDamage(Game g, Actor a, int fall)
    {
        if (fall > 0 && !CanFly(a) && !a.Passives.Contains("Feather"))
        {
            if (Witnessed(g, null, a)) Afflicted(g, a, "Fell");
            ExposeGear(g, a, Hazard.Impact, fall * 4);
            fall = Math.Max(1, (fall * (100 - Talents.Cushion(a)) + 50) / 100);
            Talents.Train(g, a, Talent.受け身);
            Stats.Gain(g, a, Stat.耐久, 4);
            Harm(g, null, a, g.Roll(4, 6), fall * 2, "落下");
            Harm(g, null, a, 1, fall, "落下");
        }
    }

    public static bool Move(Game g, int dx, int dy)
    {
        Actor p = g.Player;
        int x = p.X + dx, y = p.Y + dy;
        if (!p.Alive || p.Unconscious || Math.Max(Math.Abs(dx), Math.Abs(dy)) != 1 || !g.Inside(x, y, p.Z))
            return false;
        if (p.Confusion > 0 && g.Roll(3) == 0)
        {
            // A confused step can change direction, never authorize an attack on a bystander.
            var step = g.Pick(Steps);
            int sx = p.X + step.X, sy = p.Y + step.Y;
            if ((sx != x || sy != y) && g.Inside(sx, sy, p.Z) && g.At(sx, sy, p.Z).Walkable &&
                g.Occupant(sx, sy, p.Z) == null && (p.Z == 0 || WaterPassage(g.At(p.X, p.Y, p.Z), g.At(sx, sy, p.Z))))
            {
                (x, y) = (sx, sy);
                g.Log(Loc.T("Log.SimEnvironment.Move.01"));
            }
        }
        Tile tile = g.At(x, y, p.Z);
        if (p.Z != 0 && !WaterPassage(g.At(p.X, p.Y, p.Z), tile)) return false;
        if (tile.Open) return Fall(g, x, y);
        if (!tile.Walkable) return false;
        if (tile.ClosedDoor) return Doors.Toggle(g, x, y, picking: false);
        int oldX = p.X, oldY = p.Y, oldZ = p.Z;
        Actor? block = g.Occupant(x, y, p.Z);
        if (block is not { Hostile: true } && CharmStalls(g, p)) return true;
        if (block != null)
        {
            if (block.Hostile) return Attack(g, block);
            var previous = g.At(oldX, oldY, oldZ);
            if (!CanTradePlaces(g, block, tile, previous))
            {
                g.Log(Loc.T("Log.SimEnvironment.Move.02", block.DisplayName(g)));
                return false;
            }
            // Publish both positions before either tile can trigger contact effects.
            (p.X, p.Y, block.X, block.Y) = (x, y, oldX, oldY);
            ResolveStep(g, block, tile, previous);
            if (p.Alive && p.Distance(x, y, oldZ) == 0) ResolveStep(g, p, previous, tile);
        }
        else Relocate(g, p, x, y);
        if (p.Alive && p.Z == oldZ && !tile.Aquatic)
            g.Tracks.Add(new Passage(oldX, oldY, oldZ, new Sighting(p.Id, p.X, p.Y, p.Z, g.Turn)));
        // A burning traveller can already have landed and entered a lower tile.
        if (p.Alive && (p.Z == oldZ || tile.Aquatic)) EnterTile(g);
        return true;
    }

    static void EnterTile(Game g)
    {
        Justice.Watch(g);
        Actor p = g.Player;
        Tile tile = g.At(p.X, p.Y, p.Z);
        if (g.Site(tile.SiteId) is { Discovered: false } site)
        {
            site.Discovered = true;
            g.Log(Loc.T("Log.SimEnvironment.EnterTile.01", site.Name));
            if (site.ClanId != "") g.Log(Strongholds.Note(site).TrimEnd());
        }
        if (tile.Up || tile.Down)
            g.Log(Loc.T(tile.Rope != null ? "Daily.RopeHere" :
                tile.Up && tile.Down ? "Log.SimEnvironment.EnterTile.02" :
                tile.Up ? "Log.SimEnvironment.EnterTile.03" : "Log.SimEnvironment.EnterTile.04"));
        if (tile.ShelfId != 0) g.Log(Loc.T("Log.SimEnvironment.EnterTile.05"));
        else if (g.Ground.Find(i => p.Distance(i.X, i.Y, i.Z) == 0) is { } item) g.Log(Loc.T("Log.SimEnvironment.EnterTile.06", item.Label));
        Roads.Notice(g);
    }

    internal static bool Edible(Game g, int x, int y, int z, bool native = false)
    {
        if (!g.Inside(x, y, z) || g.Regrows.GetValueOrDefault(Game.Index(x, y, z)) > g.Turn) return false;
        Tile t = g.At(x, y, z);
        if (t.Tilled || g.Plots.ContainsKey(Game.Index(x, y, z))) return false;
        if (Farming.At(g, x, y, z) is { } plant) return plant.Mature(g);
        // Fire-adapted grazers also feed on sparse lichen in the basalt.
        return t.Terrain is Terrain.Grass or Terrain.Berry or Terrain.Tree or Terrain.Oasis ||
            native && t.Terrain == Terrain.Sea && (x + 2 * y) % 7 == 0 ||
            native && t.Terrain == Terrain.Ground && BiomeData.Of(t.Biome).Magma > -30 && (x + 3 * y) % 7 == 0;
    }

    static void EatPlant(Game g, Actor a)
    {
        if (Farming.Graze(g, a)) return;
        var terrain = g.At(a.X, a.Y, a.Z).Terrain;
        int amount = terrain switch { Terrain.Berry => 26, Terrain.Tree => 10, _ => 7 };
        if (a.Diet == Diet.Herbivore) amount += 30;
        if (a == g.Player) amount += Talents.Harvest(a);
        Nutrition.Forage(g, a, terrain, amount);
        g.Regrows[Game.Index(a.X, a.Y, a.Z)] = g.Turn + Game.TurnsPerDay;
    }

    public static bool Forage(Game g)
    {
        var p = g.Player;
        if (!p.Alive || p.Unconscious) return false;
        if (p.Hunger >= 100) { g.Log(Loc.T("Log.SimEnvironment.Forage.01")); return false; }
        if (!Edible(g, p.X, p.Y, p.Z)) { g.Log(Loc.T("Log.SimEnvironment.Forage.02")); return false; }
        EatPlant(g, p);
        Talents.Train(g, p, Talent.採食);
        Stats.Gain(g, p, Stat.知力, 3);
        return true;
    }

    public static (int Cold, int Heat) ThermalStress(Game g, Actor a)
    {
        int temp = Temperature(g, a.X, a.Y, a.Z);
        int protection = Society.Insulation(a);
        return (a.Passives.Contains("Fur") ? 0 : a.MinTemp - temp - protection - (a.Torch > 0 || Wonders.EternalHeat(a) ? 5 : 0),
            a.Passives.Contains("Heatproof") ? 0 : temp - a.MaxTemp - protection);
    }

    static void Environment(Game g, Actor a)
    {
        Tile tile = g.At(a.X, a.Y, a.Z);
        WaterContact(g, a, tile);
        Breathe(g, a, tile);
        if (a.Alive && a.Z == 0 && g.Turn % Game.TurnsPerHour == 0) Farming.EmitSpores(g, a);
        if (!a.Alive) return;
        if (tile is { Terrain: Terrain.Lava, BridgeMaterial: null })
        {
            LavaContact(g, a, tile);
            return;
        }
        if (a.MaxTemp >= 100 || (!Ally(a) && tile.SiteId == a.SiteId)) return;
        var (cold, heat) = ThermalStress(g, a);
        if (Math.Max(cold, heat) <= 0) { a.Exposure = Math.Max(0, a.Exposure - 3); return; }
        if (a.Exposure == 0 && a == g.Player)
            g.Log(cold > 0 ? Loc.T("Log.SimEnvironment.Environment.01") : Loc.T("Log.SimEnvironment.Environment.02"));
        a.Exposure += Math.Max(cold, heat) >= 15 ? 2 : 1;
        if (a.Exposure >= 16)
        {
            a.Exposure -= 6;
            Harm(g, null, a, 1, 1, cold > 0 ? "低体温症" : "熱中症", cold > 0 ? "氷結" : "火炎", impact: false);
        }
    }

    static void Metabolize(Game g, Actor a, bool inn = false)
    {
        UpdateRest(g, a, inn);
        if (a == g.Player && g.Clouds.Count > 0) AdvanceClouds(g);
        Ailments(g, a);
        if (!a.Alive) return;
        if (a.Cooldown > 0) a.Cooldown--;
        if (a != g.Player && a.GuardTurns > 0) a.GuardTurns = MartialArts.Guarding(a) ? a.GuardTurns - 1 : 0;
        if (a.Alert > 0) a.Alert--;
        if (a.Torch > 0 && --a.Torch == 0 && a == g.Player && Wonders.EternalRadius(a) == 0)
            g.Log(Loc.T("Log.SimEnvironment.Metabolize.01"));
        if (a.Toxins is { Count: > 0 } doses)
        {
            var source = Originator(g, doses[0].Source);
            RemovePoison(ref a.Toxins, 1);
            Harm(g, source, a, 1, 2, "毒", "毒", impact: false);
        }
        if (!a.Alive) return;
        Environment(g, a);
        if (!a.Alive) return;
        if (g.HungerTick && (a.Diet != Diet.None || a == g.Player))
        {
            int before = a.Hunger;
            a.Hunger = Math.Max(0, a.Hunger - 1 - AnatomyRules.MissingPair(a, BodySlot.Stomach, BodySlot.Gut));
            if (before > 20 && a.Hunger <= 20 && a == g.Player) g.Log(Loc.T("Log.SimEnvironment.Metabolize.02"));
            if (before > 0 && a.Hunger == 0 && Ally(a)) Afflicted(g, a, "Starving");
            if (a.Hunger == 0) Harm(g, null, a, 1, 2, "飢餓", impact: false);
            if (a != g.Player && (!a.Companion || Family.Child(a)) && a.Diet == Diet.Omnivore && a.Hunger < 40)
                a.Hunger = a.Role == Role.Captive ? 50 : 100;
        }
        if (!a.Alive) return;
        if (a.Sleep > 0 && a.Hunger > 0)
        {
            if (g.CrossedMinutes(15))
            {
                NaturalHeal(a);
                if (inn || RestingPlace(g, a)) NaturalHeal(a);
            }
            if (g.CrossedMinutes(5)) a.Mp = Math.Min(a.MaxMp, a.Mp + 1);
        }
        else
        {
            if (g.Turn % 10 == 0) a.Mp = Math.Min(a.MaxMp, a.Mp + 1);
            if (g.Turn % (3 * Game.TurnsPerHour) == 0 && a.Hunger >= 20 && a.Alert == 0 && a.Exposure == 0) NaturalHeal(a);
        }
    }

    public static void Tick(Game g) => TickWorld(g, false, false);

    static void TickWorld(Game g, bool plannedSleep, bool inn)
    {
        if (!g.Player.Alive) return;
        bool previous = g.InWorldTick;
        g.InWorldTick = true;
        try { AdvanceWorld(g, plannedSleep, inn); }
        finally { g.InWorldTick = previous; }
    }

    static void AdvanceWorld(Game g, bool plannedSleep, bool inn)
    {
        Farming.Observe(g);
        g.Turn++;
        if (ModHooks.Active) ModHooks.Start(g);
        g.Minute += Game.MinutesPerTurn;
        if (g.Turn % Game.TurnsPerHour == 0) Freshness.Advance(g, 1);
        if (g.Minute >= 1440)
        {
            g.Minute -= 1440;
            if (++g.Day == 120)
            {
                g.Day = 0;
                WorldGen.AdvanceYear(g);
            }
            Family.Day(g);
            Farming.SpreadDay(g);
            Markets.Day(g);
            Roads.Day(g);
            Guilds.Advance(g);
            Flasias.Renew(g);
            Errands.Refresh(g);
            if (ModHooks.Active) ModHooks.Day(g);
            foreach (long id in g.Regrows.Where(p => p.Value <= g.Turn).Select(p => p.Key).ToArray())
                g.Regrows.Remove(id);
            foreach (long id in g.Campfires.Where(p => p.Value <= g.Turn).Select(p => p.Key).ToArray())
                g.Campfires.Remove(id);
        }
        Flasias.Warn(g);
        AdvanceFlow(g);
        Sim.TickEchoes(g);
        Discipline.Tick(g);
        if (g.Player.Alive) Metabolize(g, g.Player, inn);
        if (g.Player.Alive)
        {
            Wonders.Tick(g);
            VisitHabitat(g);
            Roads.Tick(g);
            Detention.Tick(g);
            Justice.Tick(g);
            new Neighborhood(g).Act();
            Justice.ResolveRaids(g);
            if (g.Turn % 64 == 0) g.TrimTerrain();
        }
        if (g.Player.GuardTurns > 0) g.Player.GuardTurns = MartialArts.Guarding(g.Player) ? g.Player.GuardTurns - 1 : 0;
        if (g.Player.DivineWrath > 0 && --g.Player.DivineWrath == 0) g.Log(Loc.T("Faith.End"));
        Doors.StoreHours(g);
        if (ModHooks.Active) ModHooks.End(g);
        if (!plannedSleep && g.Player.Rest == Actor.MaxRest) g.Player.Sleep = 0;
    }

    public static void Sleep(Game g, int hours) => Sleep(g, hours, false);

    public static void Sleep(Game g, int hours, bool inn)
    {
        Actor p = g.Player;
        if (!p.Alive || p.Unconscious || hours <= 0) return;
        p.Sleep = 1;
        long start = g.Turn;
        for (int i = 0; i < hours * Game.TurnsPerHour && p.Sleep > 0 && p.Alive; i++) TickWorld(g, true, inn);
        if (p.Alive && !p.Unconscious)
            g.Log(p.Sleep > 0 ? Loc.T("Log.SimEnvironment.Sleep.01", (g.Turn - start) * Game.MinutesPerTurn) : Loc.T("Log.SimEnvironment.Sleep.02"));
        p.Sleep = 0;
    }
}
