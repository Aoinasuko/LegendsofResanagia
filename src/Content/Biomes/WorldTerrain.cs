using static Resanagia.Game;

namespace Resanagia;

public record Island(int X, int Y, int RadiusX, int RadiusY);
public record Highway(int X1, int Y1, int X2, int Y2)
{
    public bool Contains(int x, int y) => x >= X1 && x <= X2 && y >= Y1 && y <= Y2;
}

public partial class Game
{
    public List<Island> Islands = [];
    public List<Highway> Roads = [];

    // Index only the regions crossed by a road. The segments alone are saved.
    readonly Dictionary<int, List<Highway>> roadGrid = [];
    int indexedRoads;
    internal Highway? RoadAt(int x, int y, bool wide)
    {
        const int span = 512;
        static int Cell(int x, int y) => (y << 8) + x;
        while (indexedRoads < Roads.Count)
        {
            var road = Roads[indexedRoads++];
            // Include the outer lanes of a bridge when indexing a segment
            // along the boundary between two 512-tile sectors.
            for (int v = (road.Y1 - 1) / span; v <= (road.Y2 + 1) / span; v++)
                for (int u = (road.X1 - 1) / span; u <= (road.X2 + 1) / span; u++)
                {
                    if (!roadGrid.TryGetValue(Cell(u, v), out var list)) roadGrid[Cell(u, v)] = list = [];
                    list.Add(road);
                }
        }
        if (roadGrid.TryGetValue(Cell(x / span, y / span), out var candidates))
            foreach (var road in candidates)
                if (road.Contains(x, y) || wide && x >= road.X1 - 1 && x <= road.X2 + 1 &&
                    y >= road.Y1 - 1 && y <= road.Y2 + 1) return road;
        return null;
    }
}

public static partial class WorldGen
{
    const int Cx = W / 2, Cy = H / 2;

    // Sampling a tile must never advance the history, combat or creature RNG.
    internal static uint Sample(int seed, int x, int y)
    {
        uint n = unchecked((uint)seed * 0x9e3779b9u + (uint)x * 0x27d4eb2du + (uint)y * 0x85ebca6bu);
        n ^= n >> 16;
        n *= 0x7feb352du;
        n ^= n >> 15;
        n *= 0x846ca68bu;
        return n ^ (n >> 16);
    }

    static double Phase(Game g, int key) => (Sample(g.Seed, key, 193) & 65535) * (Math.Tau / 65536);

    static void Landscape(Game g)
    {
        // The inward edges of the small islands stay beyond radius 40,000.
        // The outward edges leave an unbroken margin of sea on all four sides.
        var config = LandscapeSettings.Current;
        for (int i = 0; i < config.Islands; i++)
        {
            double angle = (i + .5 + g.Roll(-14, 15) / 100.0) * Math.Tau / config.Islands;
            double u = Math.Cos(angle), v = Math.Sin(angle);
            int extent = g.Roll(43_500, 45_300);
            double radius = extent / Math.Max(Math.Abs(u), Math.Abs(v));
            int limit = (int)Math.Min((radius - 40_000) / 1.25, (49_500 - extent) / 1.25);
            limit = Math.Min(limit, config.MaxRadius + 1);
            g.Islands.Add(new(Cx + (int)(u * radius), Cy + (int)(v * radius),
                g.Roll(config.MinRadius, limit), g.Roll(config.MinRadius, limit)));
        }
    }

    // Positive margin is dry land, negative margin measures the distance
    // offshore along a radius, used to form a shallow continental shelf.
    static int Coast(Game g, int x, int y, out double margin)
    {
        double dx = x - Cx, dy = y - Cy;
        double r = Math.Sqrt(dx * dx + dy * dy);
        if (r < 23_000) { margin = 4000; return 0; }
        margin = 39_000 - r;
        if (r < 40_500)
        {
            double a = Math.Atan2(dy, dx);
            double radius = 33_500 + 3070 * Math.Sin(3 * a + Phase(g, 1)) + 2140 * Math.Cos(5 * a + Phase(g, 2))
                + 1670 * Math.Sin(8 * a + Phase(g, 3)) + 925 * Math.Sin(19 * a + Phase(g, 4))
                + 415 * Math.Cos(41 * a + Phase(g, 5)) + 195 * Math.Sin(103 * a + Phase(g, 6))
                + 88 * Math.Cos(257 * a + Phase(g, 7)) + 38 * Math.Sin(611 * a + Phase(g, 8));
            margin = Math.Min(radius, 39_000) - r;
            if (margin >= 0) return 0;
        }
        if (r >= 38_000)
            for (int i = 0; i < g.Islands.Count; i++)
            {
                var a = g.Islands[i];
                double u = (x - a.X) / (double)a.RadiusX, v = (y - a.Y) / (double)a.RadiusY;
                if (Math.Abs(u) > 2.5 || Math.Abs(v) > 2.5) continue;
                double t = Math.Atan2(v, u);
                double edge = 1 + .13 * Math.Sin(3 * t + i) + .07 * Math.Cos(7 * t - i) + .04 * Math.Sin(15 * t + i);
                double d = (edge - Math.Sqrt(u * u + v * v)) * Math.Min(a.RadiusX, a.RadiusY);
                margin = Math.Max(margin, d);
                if (d >= 0) return i + 1;
            }
        return -1;
    }

    public static int Landmass(Game g, int x, int y) => !g.Inside(x, y) ? -1 : Coast(g, x, y, out _);
    public static bool IsMainland(Game g, int x, int y) => Landmass(g, x, y) == 0;
    public static bool IsLand(Game g, int x, int y)
    {
        int area = Landmass(g, x, y);
        return area > 0 || area == 0 && RiverDepth(g, x, y) == 0;
    }

    // Meandering basins. Narrow river crossings change depth by one
    // level per step, down to a channel several floors below the bank.
    static int RiverX(Game g, int i, int y)
    {
        double dy = y - Cy;
        int mid = Cx + 110 + i * LandscapeSettings.Current.Spacing;
        double a = Phase(g, i + 17);
        return mid + (int)(1180 * (Math.Sin(a + dy / 3150) - Math.Sin(a))
            + 178 * Math.Sin(dy / 465) + 17 * Math.Sin(dy / 41) + 2 * Math.Sin(dy / 5));
    }
    static int HalfWidth(int i, int y) => (i == 0 ? LandscapeSettings.Current.CentralWidth : LandscapeSettings.Current.OuterWidth) + (int)(3 * Math.Sin(i + (y - Cy) / 220.0));
    static int RiverDepth(Game g, int x, int y)
    {
        int col = x - Cx - 110;
        int i = LandscapeSettings.Basin(col);
        if (Math.Abs(i) > LandscapeSettings.Current.Pairs || Math.Abs(col - LandscapeSettings.Current.Spacing * i) > 2620) return 0;
        return Math.Clamp(1 + HalfWidth(i, y) - Math.Abs(x - RiverX(g, i, y)), 0, LandscapeSettings.Current.Depth);
    }

    // A river may be much narrower than one map cell. Sample its centreline
    // over the cell rather than hoping to hit one water tile at its centre.
    public static bool RiverCrosses(Game g, int x, int y, int size)
    {
        if (size < 1) return false;
        for (int i = -LandscapeSettings.Current.Pairs; i <= LandscapeSettings.Current.Pairs; i++)
        {
            int mid = Cx + 110 + i * LandscapeSettings.Current.Spacing;
            if (mid < x - 2620 || mid >= x + size + 2620) continue;
            int bottom = Math.Min(H - 1, y + size - 1);
            int last = RiverX(g, i, y);
            for (int row = y; row <= bottom; row += Math.Min(64, bottom - row))
            {
                int centre = RiverX(g, i, row), width = HalfWidth(i, row);
                if (Math.Max(centre, last) + width >= x && Math.Min(centre, last) - width < x + size &&
                    IsMainland(g, centre, row)) return true;
                last = centre;
                if (row == bottom) break;
            }
        }
        return false;
    }

    static Biome Climate(Game g, int x, int y)
    {
        double u = x - Cx + 3400 * Math.Sin(y / 6400.0 + Phase(g, 9))
            + 1230 * Math.Sin(x / 1950.0 + y / 1100.0) + 125 * Math.Cos((x - y) / 73.0);
        double v = y - Cy + 3650 * Math.Cos(x / 5960.0 + Phase(g, 10))
            + 1340 * Math.Cos(y / 1640.0 - x / 1210.0) + 115 * Math.Sin((x + y) / 62.0);
        if ((g.Seed & 1) != 0) u = -u;
        if ((g.Seed & 2) != 0) v = -v;
        static int Zone(double d) => d < -10_000 ? 0 : d < 10_000 ? 1 : 2;
        return BiomeData.Select(g.Seed, 3 * Zone(v) + Zone(u), x, y);
    }

    public static Tile Natural(Game g, int x, int y)
    {
        int area = Coast(g, x, y, out double margin);
        if (area < 0)
            return new Tile { Biome = Biome.Ocean, Terrain = Terrain.Sea, Depth = Math.Clamp(1 + (int)(-margin / LandscapeSettings.Current.SeaSlope), 1, -MinZ) };

        var biome = Climate(g, x, y);
        var region = BiomeData.Of(biome);
        bool steep = region.Steep;
        double ridge = Math.Sin(x / 50.0 - y / 31.0 + Phase(g, 11)) + Math.Sin(y / 28.0 + x / 59.0 + Phase(g, 12))
            + .45 * Math.Cos(x * .39 + y * .41);
        int height = (int)Math.Max(0, region.Elevation + (steep ? 1.6 : .8) * ridge + (steep && ridge > 1 ? 5 : 0));
        int depth = area == 0 ? RiverDepth(g, x, y) : 0;
        int r = (int)(Sample(g.Seed, x, y) % 100);
        Terrain terrain = region.Cover[r];
        if (terrain == Terrain.Ground && ridge < region.Magma / 10.0) terrain = Terrain.Lava;
        if (LandscapeSettings.Current.Handler != null)
            LandscapeSettings.Sample(g, new(g.Seed, x, y, region.Id, area), ref terrain, ref height);
        if (region.Oasis)
        {
            uint oasis = Sample(g.Seed, x >> 7, y >> 7);
            int u = (x & 127) - (int)(oasis % 93) - 16;
            int v = (y & 127) - (int)((oasis >> 8) % 93) - 16;
            int distance = u * u + 2 * v * v;
            if (distance < 74) terrain = distance <= 20 ? Terrain.Oasis : r < 47 ? Terrain.Berry : Terrain.Grass;
        }
        else if (Fishing.IsPond(g.Seed, biome, x, y)) terrain = Terrain.Oasis;
        if (margin < 12) terrain = Terrain.Ground;
        if (depth > 0)
        {
            int period = LandscapeSettings.Current.FallPeriod;
            bool fall = steep && (y + g.Seed % period) % period == 0;
            terrain = fall ? Terrain.Fall : Terrain.Water;
            if (fall) depth = 0;
        }
        var tile = new Tile { Biome = biome, Terrain = terrain, Height = Math.Min(height, (int)(margin / 4)), Depth = depth };
        bool river = terrain is Terrain.Water or Terrain.Fall;
        if (g.RoadAt(x, y, river) is { } road)
        {
            if (river)
            {
                // Key the draw by river and road, never by the individual
                // square. Every lane of a crossing uses the same material.
                int basin = LandscapeSettings.Basin(x - Cx - 110);
                bool wood = (Sample(g.Seed ^ basin, road.X1, road.Y1) & 1) == 0;
                Bridges.Cover(tile, wood ? "cedar" : "slate");
            }
            else if (terrain == Terrain.Lava) Bridges.Cover(tile, "slate");
            else tile.Terrain = Terrain.Road;
        }
        return tile;
    }


    static int Distance(Site a, Site b) => Math.Abs(a.X - b.X) + Math.Abs(a.Y - b.Y);

    // A settlement or ruin may be the last surviving port on a volcanic
    // island. If all four gates are blocked, cut a short way out through
    // the rock or bridge the lava. Never alter a river, sea or other site.
    static void OpenTownGate(Game g, Site s)
    {
        int rx = s.RadiusX, ry = s.RadiusY;
        if (s.Primitive)
        {
            foreach (var road in g.Roads) OpenPalisade(g, s, road);
        }
        else foreach (var (dx, dy) in Directions)
        {
            var exit = g.At(s.X + dx * (rx + 1), s.Y + dy * (ry + 1));
            if (exit.Walkable && exit.Terrain != Terrain.Lava && !exit.Aquatic) return;
        }
        foreach (var (dx, dy) in Directions)
        {
            for (int i = 1; i <= 128; i++)
            {
                int x = s.X + dx * (rx + i), y = s.Y + dy * (ry + i);
                if (!g.Inside(x, y)) break;
                var t = g.At(x, y);
                if (t.SiteId != 0 || t.Open || t.Aquatic || t.Terrain == Terrain.Fall) break;
                if (!t.Walkable || t.Terrain == Terrain.Lava) continue;
                for (int step = 1; step < i; step++)
                {
                    var bridge = g.Pin(s.X + dx * (rx + step), s.Y + dy * (ry + step));
                    if (bridge.Terrain == Terrain.Lava) Bridges.Cover(bridge, "slate");
                    else bridge.Terrain = Terrain.Road;
                }
                if (!s.Primitive) return;
                break;
            }
        }
    }

    // A village may predate a highway or grow around one. Open only the
    // posts that a road crosses, never the entire side of a parallel road.
    static void OpenPalisade(Game g, Site village, Highway road)
    {
        bool vertical = road.X1 == road.X2;
        int offset = vertical ? road.X1 - village.X : road.Y1 - village.Y;
        if (Math.Abs(offset) >= (vertical ? village.RadiusX : village.RadiusY)) return;
        int centre = vertical ? village.Y : village.X, radius = vertical ? village.RadiusY : village.RadiusX;
        int start = Math.Max(centre - radius, vertical ? road.Y1 : road.X1);
        int end = Math.Min(centre + radius, vertical ? road.Y2 : road.X2);
        Tile Along(int u) => vertical ? g.At(road.X1, u) : g.At(u, road.Y1);
        for (int u = start; u <= end; u++)
        {
            var gate = Along(u);
            if (!gate.WoodFence || gate.SiteId != village.Id) continue;
            // The same highway may cross more than two arms of an E.
            var before = Along(u - 1);
            var after = Along(u + 1);
            if (before.WoodFence || after.WoodFence ||
                (before.SiteId == village.Id) == (after.SiteId == village.Id)) continue;
            gate.WoodFence = false;
            gate.Terrain = Terrain.Road;
        }
    }

    // A crossing can outlive either of its founders. Record the construction
    // year now, then enter it in the chronicle when the land survey is complete.
    static void SurveyTradeRoute(Game g)
    {
        if (g.Year != 1 && g.Year % 13 != 0) return;
        if (g.Year == 1) Road(g, g.Sites[0], g.Sites[1]);
        var rng = new Random(unchecked(g.Seed * 314159 + g.Year));
        var towns = g.Sites.Where(s => s.IsTown).ToArray();
        if (towns.Length < 2) return;
        var a = towns[rng.Next(towns.Length)];
        var b = towns.Where(s => s != a && Landmass(g, a.X, a.Y) == Landmass(g, s.X, s.Y)
            && !g.Ways.Any(w => w.Connects(a.Id, s.Id))).OrderBy(s => Distance(a, s)).Take(2).ToArray();
        if (b.Length == 0) return;
        Road(g, a, b[rng.Next(b.Length)]);
        if (g.Year > g.HistoryYears) g.CommitTerrain();
    }

    // Every settlement has a link within its own landmass. Only short river
    // crossings are bridged. No road can fill in the sea between two islands.
    static void Highways(Game g)
    {
        Road(g, g.Sites[0], g.Sites[1]);
        foreach (var group in g.Sites.Where(s => s.IsTown).GroupBy(s => Landmass(g, s.X, s.Y)))
        {
            var towns = group.ToList();
            var connected = new List<Site> { towns[0] };
            towns.RemoveAt(0);
            while (towns.Count > 0)
            {
                var edge = (from a in connected from b in towns orderby Distance(a, b) select (a, b)).First();
                Road(g, edge.a, edge.b);
                connected.Add(edge.b);
                towns.Remove(edge.b);
            }
        }
    }

    static void Road(Game g, Site a, Site b)
    {
        if (g.Ways.Any(w => w.Connects(a.Id, b.Id))) return;
        int area = Landmass(g, a.X, a.Y);
        if (area < 0 || area != Landmass(g, b.X, b.Y)) return;
        static Highway Line(int x, int y, int u, int v)
            => new(Math.Min(x, u), Math.Min(y, v), Math.Max(x, u), Math.Max(y, v));
        bool Clear(Highway road)
        {
            if (g.Player.Z < 0 && road.Contains(g.Player.X, g.Player.Y)) return false;
            if (g.Furnishings.Values.Any(f => f.Z == 0 && road.Contains(f.X, f.Y))) return false;
            if (g.BuiltHeight.Keys.Any(k => road.Contains((int)(k % Game.W), (int)(k / Game.W)))) return false;
            if (g.MineDepth.Keys.Any(k => road.Contains((int)(k % Game.W), (int)(k / Game.W)))) return false;
            // Keep the riverbed downstream of the capital bridge available for
            // diving. New streets may cross at the bridge itself or farther off.
            if (road.Y1 <= Cy + 3 && road.Y2 >= Cy + 1 && road.X1 <= Cx + 145 && road.X2 >= Cx + 75)
                return false;
            // Survey at most every 64 tiles for a headland on long roads.
            // Ocean is also checked at tile resolution in Natural.
            int span = road.X2 - road.X1 + road.Y2 - road.Y1;
            for (int i = 0; i <= span; i += 64)
                if (Landmass(g, road.X1 == road.X2 ? road.X1 : road.X1 + i,
                                road.Y1 == road.Y2 ? road.Y1 : road.Y1 + i) != area) return false;
            return true;
        }
        int cx = area == 0 ? Cx : g.Islands[area - 1].X;
        int cy = area == 0 ? Cy : g.Islands[area - 1].Y;
        bool TryPath(params Highway[] path)
        {
            if (!path.All(Clear)) return false;
            foreach (var r in path)
            {
                if (r.X1 == r.X2 && r.Y1 == r.Y2 || g.Roads.Contains(r)) continue;
                g.Roads.Add(r);
                foreach (var village in g.Sites)
                    if (village.Primitive) OpenPalisade(g, village, r);
            }
            Roads.Link(g, a, b, path);
            return true;
        }
        if (TryPath(Line(a.X, a.Y, b.X, a.Y), Line(b.X, a.Y, b.X, b.Y))) return;
        if (TryPath(Line(a.X, a.Y, a.X, b.Y), Line(a.X, b.Y, b.X, b.Y))) return;
        if (TryPath(Line(a.X, a.Y, cx, a.Y), Line(cx, a.Y, cx, b.Y), Line(cx, b.Y, b.X, b.Y))) return;
        TryPath(Line(a.X, a.Y, a.X, cy), Line(a.X, cy, b.X, cy), Line(b.X, cy, b.X, b.Y));
    }
}
