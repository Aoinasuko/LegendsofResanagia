namespace Resanagia;

public partial class Game
{
    // A column on each of the 201 planes has its own signed 64-bit key.
    public static long Index(int x, int y, int z) => ((long)z * H + y) * W + x;

    internal static string BearingFrom(int x, int y, int goalX, int goalY)
    {
        int dx = goalX - x, dy = goalY - y;
        if (dx == 0 && dy == 0) return Loc.T("Text.Geography.BearingFrom.01");
        string direction = (dy > 0 ? Loc.T("Text.Geography.BearingFrom.02") : dy < 0 ? Loc.T("Text.Geography.BearingFrom.03") : "") + (dx > 0 ? Loc.T("Text.Geography.BearingFrom.04") : dx < 0 ? Loc.T("Text.Geography.BearingFrom.05") : "");
        return Loc.T("Text.Geography.BearingFrom.06", direction, Math.Max(Math.Abs(dx), Math.Abs(dy)));
    }

    public static string Stratum(int z) => z switch
    {
        < -50 => Loc.T("Text.Geography.Stratum.01"),
        < -30 => Loc.T("Text.Geography.Stratum.02"),
        < 0 => Loc.T("Text.Geography.Stratum.03"),
        0 => Loc.T("Text.Geography.Stratum.04"),
        _ => Loc.T("Text.Geography.Stratum.05")
    };

    // Only authored or modified cells are saved. Unmodified countryside and
    // water are reproducible samples. Each explored 32x32 block costs 128 bytes.
    public Dictionary<long, Tile> Surface = [], Levels = [];
    public Dictionary<long, byte[]> Explored = [];
    readonly Dictionary<long, Tile> cache = [];
    static readonly Tile Bedrock = new() { Terrain = Terrain.Rock };
    static long Block(int x, int y, int z) => Index(x >> 5, y >> 5, z);
    static int Bit(int x, int y) => (y & 31) * 32 + (x & 31);

    public void Remember(int x, int y, int z, Tile t)
    {
        if (t.Seen) return;
        t.Seen = true;
        if (t.SiteId != 0 || z != 0 && !t.Aquatic) return;
        long k = Block(x, y, z);
        if (!Explored.TryGetValue(k, out var mask)) Explored[k] = mask = new byte[128];
        int n = Bit(x, y);
        mask[n >> 3] |= (byte)(1 << (n & 7));
    }
    Tile Sample(long id, Tile t, int x, int y, int z)
    {
        if (Explored.TryGetValue(Block(x, y, z), out var mask))
        {
            int n = Bit(x, y);
            t.Seen = (mask[n >> 3] & (1 << (n & 7))) != 0;
        }
        return cache[id] = t;
    }
    public Tile Pin(int x, int y)
    {
        long id = Index(x, y, 0);
        var t = At(x, y);
        cache.Remove(id);
        return Surface[id] = t;
    }
    public void CommitTerrain()
    {
        foreach (var (id, tile) in cache)
            if (id >= 0 && id < (long)W * H && tile.SiteId != 0) Surface[id] = tile;
        cache.Clear();
    }
    public void TrimTerrain()
    {
        if (cache.Count >= 65_536) CommitTerrain();
    }
    public Tile At(int x, int y)
    {
        if (!Inside(x, y)) return Bedrock;
        long id = Index(x, y, 0);
        if (Surface.TryGetValue(id, out var t) || cache.TryGetValue(id, out t)) return t;
        return Sample(id, WorldGen.Natural(this, x, y), x, y, 0);
    }
    public bool Inside(int x, int y, int z)
    {
        if (!Inside(x, y) || z < MinZ || z > MaxZ) return false;
        if (z == 0 || Levels.ContainsKey(Index(x, y, z))) return true;
        return z < 0 && At(x, y) is { WaterColumn: true, Flood: null } t && t.Depth >= -z;
    }
    public Tile At(int x, int y, int z)
    {
        if (z == 0) return At(x, y);
        if (!Inside(x, y) || z < MinZ || z > MaxZ) return Bedrock;
        long id = Index(x, y, z);
        if (Levels.TryGetValue(id, out var t)) return t;
        if (z > 0 || At(x, y) is not { WaterColumn: true, Flood: null } top || top.Depth < -z) return Bedrock;
        if (cache.TryGetValue(id, out t)) return t;
        return Sample(id, new Tile { Terrain = top.Channel, Biome = top.Biome, Depth = top.Depth, Height = top.Height + z }, x, y, z);
    }
}

