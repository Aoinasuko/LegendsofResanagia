namespace Resanagia;

public partial class Game
{
    internal const int ChartScale = 100;
    const int ChartWidth = W / ChartScale, ChartHeight = H / ChartScale;

    // Separate from line of sight. Each visited latitude costs 125 bytes at
    // most, shared by the whole world and all generations of its travellers.
    public Dictionary<int, byte[]> ChartRows = [];
    public int ChartedCount;
    public bool MarkGuided;
    // Rumours, charts and quest markers never confer a destination.
    public HashSet<int> VisitedSites = [];

    internal IEnumerable<Site> KnownSites()
    {
        var confirmed = Rumors.Where(r => r.Level >= 3 && r.SiteId != 0).Select(r => r.SiteId).ToHashSet();
        confirmed.UnionWith(Errands.Where(q => q.State == ErrandState.Accepted && q.DestinationId != 0).Select(q => q.DestinationId));
        return Sites.Where(s => s.Discovered || VisitedSites.Contains(s.Id) || confirmed.Contains(s.Id) || s.IsTown && ChartedAt(s.X, s.Y));
    }

    internal bool ChartedAt(int x, int y)
    {
        if (!Inside(x, y) || !ChartRows.TryGetValue(y / ChartScale, out var row)) return false;
        int col = x / ChartScale;
        return (row[col >> 3] & (1 << (col & 7))) != 0;
    }

    internal void ChartSurroundings(int radius = 1)
    {
        if (!Inside(Player.X, Player.Y)) return;
        int site = At(Player.X, Player.Y, Player.Z).SiteId;
        if (site != 0) VisitedSites.Add(site);
        int cx = Player.X / ChartScale, cy = Player.Y / ChartScale;
        for (int y = Math.Max(cy - radius, 0); y <= Math.Min(cy + radius, ChartHeight - 1); y++)
        {
            if (!ChartRows.TryGetValue(y, out var row)) ChartRows[y] = row = new byte[(ChartWidth + 7) / 8];
            for (int x = Math.Max(cx - radius, 0); x <= Math.Min(cx + radius, ChartWidth - 1); x++)
            {
                byte bit = (byte)(1 << (x & 7));
                if ((row[x >> 3] & bit) != 0) continue;
                row[x >> 3] |= bit;
                ChartedCount++;
            }
        }
    }

    internal IEnumerable<(int X, int Y)> ChartedCenters()
    {
        foreach (var (y, row) in ChartRows)
            for (int i = 0; i < row.Length; i++)
            {
                if (row[i] == 0) continue;
                for (int b = 0; b < 8; b++)
                    if ((row[i] & (1 << b)) != 0)
                        yield return ((8 * i + b) * ChartScale + ChartScale / 2, y * ChartScale + ChartScale / 2);
            }
    }
}
