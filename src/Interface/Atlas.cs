using static Resanagia.Ink;
namespace Resanagia;

internal sealed partial class Adventure
{
    const int AtlasScale = Game.ChartScale, AtlasCols = 48, AtlasRows = 30, OverviewCols = 60;
    const int AtlasSiteLimit = 6;
    const string AtlasReserved = "MU"; // U walks, M closes the map.
    static readonly char[] MapGlyphs = BiomeData.All.Select(b => b.Glyph).ToArray();
    (int X, int Y)?[]? overviewSamples;

    // A single known square should survive zooming out even when the centre
    // of the much larger overview cell remains unexplored. Never sample fog.
    (int X, int Y)?[] OverviewSamples()
    {
        var samples = new (int X, int Y)?[OverviewCols * AtlasRows];
        foreach (var (x, y) in g.ChartedCenters())
        {
            int col = x * OverviewCols / Game.W, row = y * AtlasRows / Game.H;
            int i = row * OverviewCols + col;
            int cx = (2 * col + 1) * Game.W / (2 * OverviewCols);
            int cy = (2 * row + 1) * Game.H / (2 * AtlasRows);
            if (samples[i] is { } old && Math.Abs(old.X - cx) + Math.Abs(old.Y - cy) <= Math.Abs(x - cx) + Math.Abs(y - cy))
                continue;
            samples[i] = (x, y);
        }
        return samples;
    }
    IEnumerable<Site> AtlasSites(IEnumerable<Site> sites) =>
        sites.OrderBy(s => Math.Max(Math.Abs(s.X - lookX), Math.Abs(s.Y - lookY))).Take(AtlasSiteLimit);

    void AtlasKey(Keys k, bool shift)
    {
        int letter = MenuLetters.Index(k, AtlasSiteLimit, AtlasReserved);
        if (letter >= 0)
        {
            if (AtlasSites(MapSites()).ElementAtOrDefault(letter) is { } selected)
                (lookX, lookY) = (selected.X, selected.Y);
            return;
        }
        var (dx, dy) = Direction(k);
        int sx = shift ? 1 : overview ? Game.W / OverviewCols : AtlasScale;
        int sy = shift ? 1 : overview ? Game.H / AtlasRows : AtlasScale;
        lookX = ClampX(lookX + dx * sx); lookY = ClampY(lookY + dy * sy);
        if (k == Keys.Tab)
        {
            var sites = MapSites().OrderBy(s => P.Distance(s.X, s.Y)).ToList();
            if (sites.Count == 0) { notice = Loc.T("UI.Atlas.AtlasKey.01"); return; }
            int n = sites.FindIndex(s => s.X == lookX && s.Y == lookY);
            var site = sites[Cycle(n < 0 ? shift ? -1 : 0 : n + (shift ? -1 : 1), sites.Count)];
            lookX = site.X; lookY = site.Y;
        }
        if (k == Keys.Space) overview = !overview;
        if (k == Keys.Home) { lookX = P.X; lookY = P.Y; }
        if (k == Keys.End && g.MarkX >= 0) { lookX = g.MarkX; lookY = g.MarkY; }
        if (recallRequest is { } request)
        {
            if (k is Keys.Escape or Keys.M) { CloseMenu(); request.Cancel(); }
            else if (k == Keys.Enter) SelectRecall(request);
            return;
        }
        if (k is Keys.Escape or Keys.M) CloseMenu();
        if (k == Keys.Delete) { g.MarkX = -1; g.MarkGuided = false; CloseMenu(); g.Log(Loc.T("Log.Atlas.AtlasKey.01")); }
        if (k is Keys.Enter or Keys.U)
        {
            Mark(lookX, lookY, DestinationName(lookX, lookY), GuideAt(lookX, lookY) != null);
            if (k == Keys.U) { if (P.Z == 0) Travel(lookX, lookY); else TowardSurface(); }
        }
    }
    void DrawAtlas(Grid c)
    {
        c.Clear();
        c.Print(3, 1, Grid.Cut(Loc.T(recallRequest == null ? "UI.Atlas.DrawAtlas.01" : "Recall.Title") + g.Name, 34), Gold);
        c.Print(39, 1, overview ? Loc.T("UI.Atlas.DrawAtlas.02") : Loc.T("UI.Atlas.DrawAtlas.03"), Aqua);
        c.Print(75, 1, Loc.T("UI.Atlas.DrawAtlas.04", g.Seed), Dim);
        c.Print(102, 1, Loc.T("UI.Atlas.DrawAtlas.05", g.ChartedCount), Dim);
        int cols = overview ? OverviewCols : AtlasCols;
        if (overview) overviewSamples ??= OverviewSamples();
        int span = overview ? 1 : 2;
        int left = Math.Clamp(lookX / AtlasScale - AtlasCols / 2, 0, Game.W / AtlasScale - AtlasCols);
        int top = Math.Clamp(lookY / AtlasScale - AtlasRows / 2, 0, Game.H / AtlasScale - AtlasRows);
        int inset = overview ? 20 : 2;
        for (int row = 0; row < AtlasRows; row++) for (int col = 0; col < cols; col++)
        {
            int x = (left + col) * AtlasScale + AtlasScale / 2;
            int y = (top + row) * AtlasScale + AtlasScale / 2;
            if (overview && overviewSamples![row * cols + col] is { } sample) (x, y) = sample;
            else if (overview || !g.ChartedAt(x, y))
            {
                c.Put(inset + col * span, 4 + row, '.', 0x2b4051, Ink.Void, span);
                continue;
            }
            Tile t = WorldGen.Natural(g, x, y);
            int b = (int)t.Biome;
            double relief = Math.Clamp(t.Height / 20.0, 0, 1);
            int fg = Mix(Tints[b], White, .15 + relief * .07);
            char glyph = MapGlyphs[b];
            if (t.Biome == Biome.Ocean)
            {
                fg = Mix(0x90eaff, 0x6abcd3, t.Depth / 70.0);
                glyph = (x / 100 + y / 100) % 3 == 0 ? '~' : '·';
            }
            else if (t.Aquatic || !overview && WorldGen.RiverCrosses(g, x - 50, y - 50, 100))
                (glyph, fg) = ('~', 0x9deaff);
            else if (!overview && g.Roads.Any(r => r.X2 >= x - 50 && r.X1 < x + 50 && r.Y2 >= y - 50 && r.Y1 < y + 50))
                (glyph, fg) = ('·', Sun);
            c.Put(inset + col * span, 4 + row, glyph, fg, Ink.Void, span);
        }
        void Pin(int x, int y, char ch, int fg, int bg)
        {
            if (!g.Inside(x, y)) return;
            int col = overview ? x * cols / Game.W : x / AtlasScale - left;
            int row = overview ? y * AtlasRows / Game.H : y / AtlasScale - top;
            if (col >= 0 && row >= 0 && col < cols && row < AtlasRows) c.Put(inset + col * span, row + 4, ch, fg, bg, span);
        }
        var sites = MapSites().ToList();
        foreach (var s in sites)
            if (g.ChartedAt(s.X, s.Y)) Pin(s.X, s.Y, SiteGlyph(s), s.IsTown ? Sun : Lilac, Ink.Void);
            else Pin(s.X, s.Y, '?', Sky, Ink.Void);
        if (atlasGuide is { } guidePin && !g.ChartedAt(guidePin.X, guidePin.Y))
            Pin(guidePin.X, guidePin.Y, '?', Sky, Ink.Void);
        Pin(P.X, P.Y, '@', Ink.Void, Sun);
        Pin(g.MarkX, g.MarkY, '*', Ink.Void, Gold);
        Pin(lookX, lookY, '+', Ink.Void, Aqua);
        c.Print(102, 4, Loc.T("UI.Atlas.DrawAtlas.14"), Gold);
        c.Print(102, 5, P.Distance(lookX, lookY) == 0 ? Loc.T("UI.Atlas.DrawAtlas.15") : Loc.T("UI.Atlas.DrawAtlas.16") + Bearing(lookX, lookY), Dim);
        var t0 = g.ChartedAt(lookX, lookY) ? g.At(lookX, lookY) : null;
        if (t0 == null)
        {
            var guide = GuideAt(lookX, lookY);
            c.Print(102, 7, guide == null ? Loc.T("UI.Atlas.DrawAtlas.17") : Loc.T("UI.Atlas.DrawAtlas.18"), Sky);
            if (guide != null) c.Paragraph(102, 8, 31, guide, Gold, 2);
            c.Paragraph(102, guide == null ? 8 : 10, 31, guide == null
                ? Loc.T("UI.Atlas.DrawAtlas.19")
                : Loc.T("UI.Atlas.DrawAtlas.20"), Paper, 6);
        }
        else
        {
            string height = t0.Aquatic ? Loc.T("UI.Atlas.DrawAtlas.21", t0.Depth) : Loc.T("UI.Atlas.DrawAtlas.22", t0.Height);
            c.Print(102, 7, $"{Biomes[(int)t0.Biome]}  {height}  {Sim.Temperature(g, lookX, lookY, 0)}℃", Paper);
            var place = sites.FirstOrDefault(s => s.Id == t0.SiteId);
            if (place != null)
            {
                int next = c.Paragraph(102, 8, 31, place.Name, Gold, 2);
                c.Paragraph(102, next, 31, SiteInfo(place), Paper, 17 - next);
            }
            else
            {
                int land = WorldGen.Landmass(g, lookX, lookY);
                c.Print(102, 8, land < 0 ? Loc.T("UI.Atlas.DrawAtlas.23") : land == 0 ? Loc.T("UI.Atlas.DrawAtlas.24") : Loc.T("UI.Atlas.DrawAtlas.25"), Gold);
                if (t0.Aquatic) c.Paragraph(102, 9, 30, Loc.T("UI.Atlas.DrawAtlas.26"), Sky, 6);
                else c.Print(102, 9, WorldGen.CanFound(g, lookX, lookY) ? Loc.T("UI.Atlas.DrawAtlas.27") : Loc.T("UI.Atlas.DrawAtlas.28"), Moss);
            }
        }
        if (sites.Count > 0) c.Print(102, 19, Loc.T(recallRequest == null ? "UI.Atlas.DrawAtlas.29" : "Recall.Visited"), Gold);
        int y0 = 20, index = 0;
        foreach (var s in AtlasSites(sites))
        {
            bool charted = g.ChartedAt(s.X, s.Y);
            bool selected = s.X == lookX && s.Y == lookY;
            c.Print(102, y0, MenuLetters.Label(index++, AtlasReserved), selected ? Aqua : Dim);
            c.Print(105, y0++, Grid.Cut($"{(charted ? SiteGlyph(s) : '?')}  {s.Name}", 28), !charted ? Sky : s.IsTown ? Sun : Lilac);
            c.Print(108, y0++, selected ? Loc.T("UI.Atlas.DrawAtlas.30") : Game.BearingFrom(lookX, lookY, s.X, s.Y), selected ? Aqua : Dim);
        }
        int first = t0 == null ? 0 : (int)t0.Biome / 10 * 10;
        for (int i = first; i < Math.Min(first + 10, Biomes.Length); i++)
            c.Print(3 + (i - first) * 13, 36, Grid.Cut(MapGlyphs[i] + " " + Biomes[i], 12), Tints[i]);
        c.Print(3, 37, Loc.T("UI.Atlas.DrawAtlas.31"), Dim);
        c.Print(3, 39, Loc.T("UI.Atlas.DrawAtlas.32"), Paper);
        c.Print(3, 40, recallRequest != null ? Loc.T("Recall.Controls") : P.Z == 0 ? Loc.T("UI.Atlas.DrawAtlas.33") :
            Loc.T("UI.Atlas.DrawAtlas.34"), Aqua);
    }
}
