namespace Resanagia;

public sealed record Colony(int X, int Y, string PlantId, long Ready, int FromX, int FromY);
public sealed record PlantChange(int X, int Y, string PlantId, string Text, int FromX, int FromY);

public partial class Game
{
    // Only regions entered by a traveller recruit new wild parent populations.
    public Dictionary<long, long[]> GardenSectors = [];
    public Dictionary<long, Colony> Colonies = [];
    public List<PlantChange> PlantChanges = [];
    public long LastSpread = -1;
}

internal static partial class Farming
{
    public const int SectorLimit = 24;
    const int ProtectionDays = 3;
    static long Sector(int x, int y) => Game.Index(x >> 4, y >> 4, 0);
    static readonly (int X, int Y)[] Compass = [(0, -1), (1, -1), (1, 0), (1, 1), (0, 1), (-1, 1), (-1, 0), (-1, -1)];

    public static void Observe(Game g)
    {
        var p = g.Player;
        if (p.Z != 0 || g.Plants.Count == 0 || g.GardenSectors.ContainsKey(Sector(p.X, p.Y))) return;
        int x0 = p.X & ~15, y0 = p.Y & ~15;
        List<long> parents = [];
        for (int y = y0; y < y0 + 16; ++y)
            for (int x = x0; x < x0 + 16; ++x)
            {
                if (Potential(g, x, y, g.At(x, y), out _)) parents.Add(Game.Index(x, y, 0));
            }
        g.GardenSectors[Sector(p.X, p.Y)] = parents.ToArray();
    }

    static bool Potential(Game g, int x, int y, Tile tile, out uint n)
    {
        n = WorldGen.Sample(g.Seed ^ 0x313472f, x, y);
        if (tile.Tilled || !Soil(tile)) return false;
        bool town = tile.SiteId != 0 && g.Site(tile.SiteId) is { IsTown: true };
        int chance = tile.Terrain == Terrain.Grass ? (town ? 25 : 14) : town ? 12 : 5;
        return n % 100 < chance;
    }

    public static bool Tend(Game g)
    {
        var beds = Nearby(g).Where(c => !g.At(c.X, c.Y).Tilled).Select(c => Game.Index(c.X, c.Y, 0))
            .Where(k => g.Plots.TryGetValue(k, out var plot) && plot.ProtectedUntil <= g.Turn + 2 * Day).ToArray();
        if (!g.Player.Alive || beds.Length == 0) return Fail(g, Loc.T("Log.PlantSpread.Tend.01"));
        foreach (long key in beds)
            g.Plots[key] = g.Plots[key] with { ProtectedUntil = g.Turn + ProtectionDays * Day };
        g.Log(Loc.T("Log.PlantSpread.Tend.02", beds.Length, ProtectionDays));
        return true;
    }

    public static bool Weed(Game g, Stand stand)
    {
        if (!Reach(g, stand) || stand.Plot != null) return false;
        if (stand.Mature(g) && stand.Species.Touch > 0) Flora.Touch(g, g.Player, stand.Species);
        if (!g.Player.Alive) return true;
        long key = Game.Index(stand.X, stand.Y, 0);
        g.Colonies.Remove(key);
        g.Regrows[key] = g.Turn + ProtectionDays * Day;
        g.Log(Loc.T("Log.PlantSpread.Weed.01", stand.Species.Name));
        return true;
    }

    public static void SpreadDay(Game g) => Propagate(g, g.Turn, g.Day);

    // Replay successive midnights at their own dates, including changes to
    // climate, crop maturity, suppression after harvest and barrier expiry.
    public static void CatchUp(Game g)
    {
        long midnight = g.Turn - g.Minute / Game.MinutesPerTurn;
        for (int daysAgo = 239; daysAgo >= 0; --daysAgo)
            Propagate(g, midnight - daysAgo * Day, (g.Day + 240 - daysAgo) % 120);
    }

    static bool Fresh(Tile t) => t.Terrain is Terrain.Water or Terrain.Oasis;
    static bool Damp(Game g, int x, int y) =>
        BiomeData.Of(g.At(x, y).Biome).Wet ||
        Compass.Any(d => Fresh(g.At(x + d.X, y + d.Y)) || g.At(x + d.X, y + d.Y).Terrain == Terrain.Tree);

    // A floating seed follows connected fresh water from its bank, never
    // jumping between streams or through a retaining wall.
    static IEnumerable<(int X, int Y)> Banks(Game g, Stand s)
    {
        var seen = new HashSet<(int, int)>();
        Queue<(int X, int Y, int Length)> next = new();
        next.Enqueue((s.X, s.Y, 0));
        while (next.TryDequeue(out var node))
        {
            foreach (var (dx, dy) in Compass)
            {
                int x = node.X + dx, y = node.Y + dy;
                if (!g.Inside(x, y) || !seen.Add((x, y))) continue;
                var t = g.At(x, y);
                if (Fresh(t) && node.Length + 1 < s.Species.Range)
                    next.Enqueue((x, y, node.Length + 1));
                else if (node.Length > 0 && Soil(t)) yield return (x, y);
            }
        }
    }

    static IEnumerable<(int X, int Y)> Targets(Game g, Stand s, int day, uint roll)
    {
        var species = s.Species;
        int radius = species.Range;
        int start = (int)(roll % 8);
        switch (species.Spread)
        {
            case Spread.Animal:
                // Encounter rate depends on real wildlife and pack animals.
                foreach (var animal in g.Actors.Where(a => a.Alive && a.Role == Role.Animal && a.Distance(s.X, s.Y, 0) <= radius))
                    yield return (animal.X, animal.Y);
                break;
            case Spread.Water:
                foreach (var bank in Banks(g, s).OrderByDescending(c => Math.Max(Math.Abs(c.X - s.X), Math.Abs(c.Y - s.Y))))
                    yield return bank;
                break;
            case Spread.Wind:
                // Each day's prevailing wind is shared by nearby sources.
                var (wx, wy) = Compass[(int)(WorldGen.Sample(g.Seed, day, 713) % 8)];
                int drift = radius - (int)(roll % (radius / 2 + 1));
                for (int offset = -1; offset <= 1; ++offset)
                    yield return (s.X + wx * drift + (wx == 0 ? offset : 0), s.Y + wy * drift + (wy == 0 ? offset : 0));
                break;
            case Spread.Runner:
                // Rhizomes first compete for the space already held by
                // neighbours. Other sprouting methods require vacant soil.
                var ring = Enumerable.Range(0, 8).Select(i => Compass[(start + i) % 8])
                    .Select(d => (X: s.X + d.X, Y: s.Y + d.Y));
                foreach (var c in ring.OrderByDescending(c => g.Plots.ContainsKey(Game.Index(c.X, c.Y, 0))))
                    yield return c;
                break;
            default:
                int attempts = species.Spread == Spread.Spore ? 8 : species.Spread == Spread.Burst ? 5 : 2;
                for (int i = 0; i < attempts; ++i)
                {
                    var (dx, dy) = Compass[(start + 3 * i) % 8];
                    int reach = species.Spread == Spread.Burst ? radius : 1 + (int)(WorldGen.Sample((int)roll, i, day) % radius);
                    int x = s.X + dx * reach, y = s.Y + dy * reach;
                    if (species.Spread != Spread.Spore || Damp(g, x, y)) yield return (x, y);
                }
                break;
        }
    }

    static void Propagate(Game g, long now, int day)
    {
        if (g.Plants.Count == 0 || g.LastSpread >= now) return;
        g.LastSpread = now;
        var counts = new Dictionary<long, int>();
        foreach (var (key, patch) in g.Colonies.ToArray())
        {
            int lifetime = PlantHabitat.All.GetValueOrDefault(patch.PlantId)?.Lifetime ?? 12;
            if (patch.Ready + Day * lifetime <= now || !Soil(g.At(patch.X, patch.Y))) { g.Colonies.Remove(key); continue; }
            long sector = Sector(patch.X, patch.Y);
            counts[sector] = counts.GetValueOrDefault(sector) + 1;
        }

        // Copy the current generation. Newly rooted plants never disperse
        // on this same step. Distant light seeds may land beyond explored
        // regions, but cannot start an unbounded cascade across the world.
        var sources = g.Plots.Keys.Concat(g.GardenSectors.Values.SelectMany(sector => sector))
            .Concat(g.Colonies.Where(kv => g.GardenSectors.ContainsKey(Sector(kv.Value.X, kv.Value.Y))).Select(kv => kv.Key))
            .Distinct().Order().ToArray();
        foreach (long key in sources)
        {
            int x = (int)(key % Game.W), y = (int)(key / Game.W);
            const int afternoon = 14 * 60;
            if (AtTime(g, x, y, now, day, afternoon) is not { } source || source.Ready > now) continue;
            var plant = source.Species;
            if (!Suitable(plant, Sim.SurfaceTemperature(g.At(x, y), day, afternoon)) ||
                !PlantHabitat.Accepts(g, plant, x, y, day)) continue;
            uint roll = WorldGen.Sample(g.Seed ^ (int)(now / Day), x, y);
            if (plant.Spread != Spread.Runner && roll % 100 >= 15 + 6 * plant.Vigor) continue;
            var habit = PlantHabitat.All.GetValueOrDefault(plant.Id);
            int offspring = habit?.Offspring ?? (plant.Spread is Spread.Runner or Spread.Burst or Spread.Spore ? 2 : 1);
            foreach (var target in Targets(g, source, day, roll / 100))
            {
                int tx = target.X, ty = target.Y;
                if ((tx == x && ty == y) || !g.Inside(tx, ty)) continue;
                var dest = g.At(tx, ty);
                long next = Game.Index(tx, ty, 0), region = Sector(tx, ty);
                if (dest.Tilled || !Soil(dest) || !plant.Biomes.Contains(dest.Biome) || !Suitable(plant, Sim.SurfaceTemperature(dest, day, afternoon)) ||
                    g.Regrows.GetValueOrDefault(next) > now || g.Campfires.GetValueOrDefault(next) > now ||
                    source.Dangerous && dest.SiteId != 0 && g.Site(dest.SiteId) is { IsTown: true }) continue;
                if (!PlantHabitat.Accepts(g, plant, tx, ty, day)) continue;
                var prior = AtTime(g, tx, ty, now, day, afternoon);
                if (prior is { } other)
                {
                    if (plant.Spread != Spread.Runner || plant.Id == other.Species.Id || plant.Vigor <= other.Species.Vigor) continue;
                    if (other.Plot is { } farm && (farm.ProtectedUntil > now || farm.Sown + Day > now)) continue;
                }
                if (!g.Colonies.ContainsKey(next))
                {
                    int population = counts.GetValueOrDefault(region);
                    if (population >= SectorLimit) continue;
                    counts[region] = population + 1;
                }
                if (g.Plots.Remove(next) && !g.AwaitingHeir)
                {
                    string location = g.Site(dest.SiteId)?.Name ?? Game.BearingFrom(g.Player.X, g.Player.Y, tx, ty);
                    g.Log(Loc.T("Log.PlantSpread.Propagate.01", location, plant.Name));
                }
                g.Colonies[next] = new(tx, ty, plant.Id, now + Day * plant.Days, x, y);
                if (habit?.Behavior is { } behavior)
                    WorldMod.Notify(g, behavior, () => behavior.OnRooted(g, plant, tx, ty, day));
                string result = prior.HasValue ? $"{prior.Value.Species.Name}の区画に侵食" : "新たに定着";
                string date = $"{"春夏秋冬"[day / 30]}節 {day % 30 + 1}日";
                g.PlantChanges.Add(new(tx, ty, plant.Id, $"{date}    {result}", x, y));
                if (g.PlantChanges.Count > 24) g.PlantChanges.RemoveAt(0);
                if (--offspring == 0) break;
            }
        }
    }
}
