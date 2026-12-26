namespace Resanagia;

// All gardens live on the surface. The absolute maturity turn also handles
// travelling out of the loaded region and skipping two years on succession.
public sealed record FarmPlot(int X, int Y, string PlantId, long Sown, long Ready,
    int Hours, int Amount, bool Watered, bool Stolen, long ProtectedUntil = 0, int Sower = 0);

public partial class Game
{
    public Dictionary<long, FarmPlot> Plots = [];
}

internal static partial class Farming
{
    public readonly record struct Stand(int X, int Y, Plant Species, FarmPlot? Plot, Colony? Patch = null)
    {
        public long Ready => Plot?.Ready ?? Patch?.Ready ?? 0;
        public bool Mature(Game g) => g.Turn >= Ready;
        public bool Dangerous => Species.Touch > 0 || Species.Airborne;
    }

    public const int Day = Game.TurnsPerDay;
    const int Hour = Game.TurnsPerHour;
    public static int GrowthHours(Plant species, int level) =>
        (species.Days * 24 * (100 - (level - 1) / 2) + 99) / 100;
    public static int Yield(Plant species, int level) => species.Yield + (level - 1) / 25;

    public static void Stock(Game g, Actor merchant, Random rng)
    {
        if (merchant.Facility != Facility.Market || g.Plants.Count == 0) return;
        var biome = g.At(merchant.HomeX, merchant.HomeY).Biome;
        var always = g.Plants.Where(f => f.Id is "healleaf" or "wheat" or "puffcap").ToList();
        foreach (var plant in always)
            for (int i = 0; i < 2; ++i) merchant.Bag.Add(Flora.Seed(g, plant));
        var local = g.Plants.Except(always).Where(p => p.Biomes.Contains(biome)).OrderBy(_ => rng.Next()).Take(4).ToList();
        foreach (var plant in local.Concat(g.Plants.Except(always).Except(local).OrderBy(_ => rng.Next()).Take(2)))
            merchant.Bag.Add(Flora.Seed(g, plant));
    }

    static bool Soil(Tile tile) => tile.Terrain is Terrain.Grass or Terrain.Ground &&
        tile.Facility == Facility.None && tile.ShelfId == 0 && tile.BandId == 0 && !tile.Up && !tile.Down;
    static bool Suitable(Plant species, int temperature) => temperature >= species.MinTemp && temperature <= species.MaxTemp;

    // Recover the natural species from the coordinates and world seed.
    // The save holds cultivation, spreading colonies and harvest cooldowns.
    // Dormant wild plants return when the temperature is suitable again.
    public static Stand? At(Game g, int x, int y, int z) => z == 0 ? AtTime(g, x, y, g.Turn, g.Day, g.Minute) : null;

    static Stand? AtTime(Game g, int x, int y, long now, int day, int minute)
    {
        if (g.Plants.Count == 0 || !g.Inside(x, y)) return null;
        var tile = g.At(x, y);
        if (!Soil(tile)) return null;
        long key = Game.Index(x, y, 0);
        if ((tile.VillageCrop ?? g.Plots.GetValueOrDefault(key)) is { } plot)
            return g.Plants.Find(p => p.Id == plot.PlantId) is { } crop ? new Stand(x, y, crop, plot) : null;
        if (tile.Tilled || g.Regrows.GetValueOrDefault(key) > now || g.Campfires.GetValueOrDefault(key) > now) return null;
        if (g.Colonies.TryGetValue(key, out var patch))
            return g.Plants.Find(p => p.Id == patch.PlantId) is { } wild ? new Stand(x, y, wild, null, patch) : null;
        if (!Potential(g, x, y, tile, out uint n)) return null;
        bool settlement = tile.SiteId != 0 && g.Site(tile.SiteId) is { IsTown: true };
        int start = (int)((n / 100) % g.Plants.Count);
        for (int i = 0; i < g.Plants.Count; i++)
        {
            var plant = g.Plants[(start + i) % g.Plants.Count];
            if (!plant.Biomes.Contains(tile.Biome) || settlement && (plant.Touch > 0 || plant.Airborne)) continue;
            if (!PlantHabitat.Accepts(g, plant, x, y, day)) continue;
            if (!Suitable(plant, Sim.SurfaceTemperature(tile, day, minute))) return null;
            return new Stand(x, y, plant, null);
        }
        return null;
    }

    public static IEnumerable<(int X, int Y)> Nearby(Game g)
    {
        var p = g.Player;
        if (p.Z != 0) yield break;
        yield return (p.X, p.Y);
        for (int y = p.Y - 1; y <= p.Y + 1; ++y)
            for (int x = p.X - 1; x <= p.X + 1; ++x)
                if ((x != p.X || y != p.Y) && Society.CanReachGround(g, x, y, 0)) yield return (x, y);
    }

    public static bool Clear(Game g, int x, int y) =>
        Society.CanReachGround(g, x, y, 0) && Soil(g.At(x, y)) &&
        !Cooking.Burning(g, x, y, 0) && !g.Plots.ContainsKey(Game.Index(x, y, 0)) &&
        At(g, x, y, 0) == null;

    public static Plant? FromSeed(Game g, Item seed) =>
        seed.Kind == Kind.Seed && seed.Identified && seed.Rarity != Rarity.Unique && !Markets.Unpaid(seed) &&
        g.Player.Bag.Contains(seed) ? g.Plants.Find(p => p.Id == seed.PlantId) : null;

    public static bool CanGrow(Game g, Plant species, int x, int y) =>
        species.Biomes.Contains(g.At(x, y).Biome) && Suitable(species, Sim.Temperature(g, x, y)) &&
        PlantHabitat.Accepts(g, species, x, y, g.Day);

    // Forecast once on sowing and once on watering. Hourly growth is counted
    // only in suitable weather. The same seasonal and daytime function is used
    // by the actors. A watered hour earns four units instead of three.
    internal static long Forecast(Game g, Plant species, int x, int y, long sown, int hours, bool water)
    {
        const int year = 120 * 1440;
        var tile = g.At(x, y);
        long end = sown;
        int target = hours * 3;
        int start = g.Day * 1440 + g.Minute;
        int previous = target;
        while (target > 0)
        {
            end += Hour;
            int moment = (int)((start + (end - g.Turn) * Game.MinutesPerTurn) % year);
            if (moment < 0) moment += year;
            if (Suitable(species, Sim.SurfaceTemperature(tile, moment / 1440, moment % 1440)) &&
                PlantHabitat.Accepts(g, species, x, y, moment / 1440))
                target -= water && end > g.Turn ? 4 : 3;
            if (target > 0 && (end - sown) % (120 * Day) == 0)
            {
                int gain = previous - target;
                if (gain == 0) return long.MaxValue;
                // Once irrigation is constant, annual progress repeats.
                if (!water || end - 120 * Day >= g.Turn)
                {
                    int years = (target - 1) / gain;
                    target -= years * gain;
                    end += years * 120L * Day;
                }
                previous = target;
            }
        }
        return end;
    }

    static bool Fail(Game g, string reason) { g.Log(reason); return false; }
    public static bool Sow(Game g, Item seed, int x, int y)
    {
        if (!g.Player.Alive || FromSeed(g, seed) is not { } plant) return Fail(g, Loc.T("Log.Farming.Sow.01"));
        if (!Clear(g, x, y)) return Fail(g, Loc.T("Log.Farming.Sow.02"));
        if (!CanGrow(g, plant, x, y)) return Fail(g, Loc.T("Log.Farming.Sow.03"));
        int level = Talents.Level(g.Player, Talent.農業);
        int hours = GrowthHours(plant, level);
        long ready = Forecast(g, plant, x, y, g.Turn, hours, false);
        if (ready == long.MaxValue) return Fail(g, Loc.T("Log.Farming.Sow.04"));
        g.Player.Bag.Remove(seed);
        long key = Game.Index(x, y, 0);
        g.Regrows.Remove(key);
        g.Plots.Add(key, new(x, y, plant.Id, g.Turn, ready, hours, Yield(plant, level), false, seed.Stolen, Sower: g.Player.Id));
        Observe(g);
        Talents.Train(g, g.Player, Talent.農業);
        g.Log(Loc.T("Log.Farming.Sow.05", seed.Name));
        return true;
    }

    static bool Reach(Game g, Stand stand) => g.Player.Alive && Society.CanReachGround(g, stand.X, stand.Y, 0) &&
        At(g, stand.X, stand.Y, 0) == stand;

    public static bool LocalWater(Game g) => Nearby(g).Any(c =>
        g.At(c.X, c.Y).Terrain is Terrain.Water or Terrain.Oasis || g.Site(g.At(c.X, c.Y).SiteId) is { IsTown: true });
    public static Item? Flask(Game g) => Workshop.Parts.TryGetValue("water", out var water)
        ? Smithing.Supply(g.Player, water).FirstOrDefault() : null;

    public static bool Water(Game g, Stand stand)
    {
        if (!Reach(g, stand) || stand.Plot is not { Watered: false } plot || stand.Mature(g)) return false;
        bool nearby = LocalWater(g);
        Item? flask = nearby ? null : Flask(g);
        if (flask == null && !nearby) return Fail(g, Loc.T("Log.Farming.Water.01"));
        long ready = Forecast(g, stand.Species, plot.X, plot.Y, plot.Sown, plot.Hours, true);
        if (ready >= plot.Ready) return Fail(g, Loc.T("Log.Farming.Water.02"));
        if (flask != null) g.Player.Bag.Remove(flask);
        g.Plots[Game.Index(plot.X, plot.Y, 0)] = plot with
        {
            Ready = ready,
            Watered = true,
            Stolen = plot.Stolen || flask?.Stolen == true
        };
        g.Log(Loc.T("Log.Farming.Water.03", stand.Species.Name, (plot.Ready - ready) / Hour));
        return true;
    }

    public static bool Reap(Game g, Stand stand)
    {
        if (!Reach(g, stand) || !stand.Mature(g)) return Fail(g, Loc.T("Log.Farming.Reap.01"));
        var plant = stand.Species;
        int count = stand.Plot is { } cultivated ? cultivated.Amount + Faiths.Gift(g.Player).ExtraCrops : 1;
        int seeds = stand.Plot == null ? 1 : 2;
        var food = Flora.Harvest(g, plant, preview: true);
        var seed = Flora.Seed(g, plant, preview: true);
        var p = g.Player;
        if (!Society.CanCarry(p, [food, seed])) return Fail(g, Inventory.Full);
        if (stand.Plot == null && !Faiths.Gather(g)) return true;
        if (plant.Touch > 0) Flora.Touch(g, p, plant);
        if (!p.Alive) return true;
        long key = Game.Index(stand.X, stand.Y, 0);
        var tile = g.At(stand.X, stand.Y);
        var owner = HarvestOwner(g, stand);
        g.Plots.Remove(key);
        g.Colonies.Remove(key);
        if (tile.VillageCrop is { } crop)
        {
            // Residents replant their rows. Ruins keep just the last harvest.
            tile.VillageCrop = g.Site(tile.SiteId)?.IsTown == true
                ? crop with { Sown = g.Turn, Ready = g.Turn + plant.Days * Day } : null;
        }
        else if (!tile.Tilled) g.Regrows[key] = g.Turn + Math.Max(1, plant.Days) * Day;
        for (int i = 0; i < count + seeds; ++i)
        {
            var item = i < count ? Flora.Harvest(g, plant) : Flora.Seed(g, plant);
            item.Stolen = owner != null || stand.Plot?.Stolen == true;
            p.ReceiveItem(item);
        }
        Talents.Train(g, p, stand.Plot == null ? Talent.採食 : Talent.農業);
        g.Log(Loc.T("Log.Farming.Reap.02", plant.Name, count, seed.Name, seeds));
        if (owner != null) Society.WitnessHarvest(g, owner, stand.X, stand.Y);
        return true;
    }

    public static void Contact(Game g, Actor a)
    {
        if (At(g, a.X, a.Y, a.Z) is { Species.Touch: > 0 } stand && stand.Mature(g))
            Flora.Touch(g, a, stand.Species, Family.Member(g, stand.Plot?.Sower ?? 0));
    }

    public static bool Graze(Game g, Actor a)
    {
        if (At(g, a.X, a.Y, a.Z) is not { Plot: null } stand || !stand.Mature(g)) return false;
        g.Colonies.Remove(Game.Index(a.X, a.Y, a.Z));
        Nutrition.Eat(g, a, Flora.Harvest(g, stand.Species, preview: true));
        g.Regrows[Game.Index(a.X, a.Y, a.Z)] = g.Turn + stand.Species.Days * Day;
        return true;
    }

    // A release is determined by the source, world and hour. Everyone in
    // reach is affected together, including distant actors and those asleep.
    public static void EmitSpores(Game g, Actor actor)
    {
        if (g.Plants.Count == 0 || actor.Z != 0) return;
        for (int y = actor.Y - 1; y <= actor.Y + 1; ++y)
            for (int x = actor.X - 1; x <= actor.X + 1; ++x)
            {
                if (WorldGen.Sample(g.Seed ^ (int)(g.Turn / Hour), x, y) % 4 != 0) continue;
                if (At(g, x, y, 0) is not { Species.Airborne: true } source || !source.Mature(g)) continue;
                Flora.Spores(g, actor, source.Species, Family.Member(g, source.Plot?.Sower ?? 0));
                if (!actor.Alive) return;
            }
    }
}
