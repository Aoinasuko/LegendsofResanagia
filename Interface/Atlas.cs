using static Resanagia.Ink;
namespace Resanagia;

internal sealed partial class Adventure
{
    const int AtlasScale = Game.ChartScale, AtlasCols = 48, AtlasRows = 30, OverviewCols = 60;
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
    void AtlasKey(Keys k, bool shift)
    {
        var (dx, dy) = Direction(k);
        int sx = shift ? 1 : overview ? Game.W / OverviewCols : AtlasScale;
        int sy = shift ? 1 : overview ? Game.H / AtlasRows : AtlasScale;
        lookX = ClampX(lookX + dx * sx); lookY = ClampY(lookY + dy * sy);
        if (k == Keys.Tab)
        {
            var sites = Known().OrderBy(s => P.Distance(s.X, s.Y)).ToList();
            if (sites.Count == 0) { notice = "まだ場所が分かる拠点はない。"; return; }
            int n = sites.FindIndex(s => s.X == lookX && s.Y == lookY);
            var site = sites[Cycle(n < 0 ? shift ? -1 : 0 : n + (shift ? -1 : 1), sites.Count)];
            lookX = site.X; lookY = site.Y;
        }
        if (k == Keys.Space) overview = !overview;
        if (k == Keys.Home) { lookX = P.X; lookY = P.Y; }
        if (k == Keys.End && g.MarkX >= 0) { lookX = g.MarkX; lookY = g.MarkY; }
        if (k is Keys.Escape or Keys.M) CloseMenu();
        if (k == Keys.Delete) { g.MarkX = -1; g.MarkGuided = false; CloseMenu(); g.Log("地図の目印を消した。"); }
        if (k == Keys.G) { OfferPassage(lookX, lookY); return; }
        if (k is Keys.Enter or Keys.U)
        {
            Mark(lookX, lookY, DestinationName(lookX, lookY), GuideAt(lookX, lookY) != null);
            if (k == Keys.U) { if (P.Z == 0) Travel(lookX, lookY); else TowardSurface(); }
        }
    }
    void DrawAtlas(Grid c)
    {
        c.Clear();
        c.Print(3, 1, "+   世 界 地 図    /    " + g.Name, Gold);
        c.Print(39, 1, overview ? "全域    /    100,000 × 100,000" : "地域    /    1マス = 100 × 100", Aqua);
        c.Print(75, 1, $"種  {g.Seed}", Dim);
        c.Print(102, 1, $"探索済み  {g.ChartedCount:N0} 区画", Dim);
        c.Box(1, 3, 98, 32, Base); c.Fill(100, 3, 35, 32, Base);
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
            int fg = Mix(Tints[b], White, .15 + relief * .07), bg = Mix(Ink.Void, Tints[b], .38 + relief * .12);
            char glyph = MapGlyphs[b];
            if (t.Biome == Biome.Ocean)
            {
                bg = Mix(0x17678b, 0x153756, t.Depth / 82.0);
                fg = Mix(0x90eaff, 0x6abcd3, t.Depth / 70.0);
                glyph = (x / 100 + y / 100) % 3 == 0 ? '~' : '·';
            }
            else if (t.Aquatic || !overview && WorldGen.RiverCrosses(g, x - 50, y - 50, 100))
                (glyph, fg, bg) = ('~', 0x9deaff, 0x1c618c);
            else if (!overview && g.Roads.Any(r => r.X2 >= x - 50 && r.X1 < x + 50 && r.Y2 >= y - 50 && r.Y1 < y + 50))
                (glyph, fg, bg) = ('·', Sun, 0x634821);
            c.Put(inset + col * span, 4 + row, glyph, fg, bg, span);
        }
        void Pin(int x, int y, char ch, int fg, int bg)
        {
            if (!g.Inside(x, y)) return;
            int col = overview ? x * cols / Game.W : x / AtlasScale - left;
            int row = overview ? y * AtlasRows / Game.H : y / AtlasScale - top;
            if (col >= 0 && row >= 0 && col < cols && row < AtlasRows) c.Put(inset + col * span, row + 4, ch, fg, bg, span);
        }
        if (overview)
        {
            c.Print(4, 6, "群島全図", Gold);
            c.Print(4, 8, "北  ↑", Aqua);
            c.Print(4, 10, "西 ─ 東", Dim);
            c.Print(4, 12, "南  ↓", Dim);
            c.Print(4, 24, ".  未踏", Faint);
            c.Print(4, 26, "?  案内", Sky);
            c.Print(83, 6, "[Tab]", Gold);
            c.Print(83, 8, "拠点へ", Paper);
            c.Print(83, 28, "[Space]", Gold);
            c.Print(83, 30, "地域へ", Paper);
        }
        var sites = Known().ToList();
        foreach (var s in sites)
            if (g.ChartedAt(s.X, s.Y)) Pin(s.X, s.Y, SiteGlyph(s), s.IsTown ? Sun : Lilac, 0x193349);
            else Pin(s.X, s.Y, '?', Sky, Ink.Void);
        if (atlasGuide is { } guidePin && !g.ChartedAt(guidePin.X, guidePin.Y))
            Pin(guidePin.X, guidePin.Y, '?', Sky, Ink.Void);
        Pin(P.X, P.Y, '@', Ink.Void, Sun);
        Pin(g.MarkX, g.MarkY, '*', Ink.Void, Gold);
        Pin(lookX, lookY, '+', Ink.Void, Aqua);
        c.Print(102, 4, "+  地図の照準", Aqua);
        c.Print(102, 5, P.Distance(lookX, lookY) == 0 ? "現在地" : "自分から " + Bearing(lookX, lookY), Dim);
        var t0 = g.ChartedAt(lookX, lookY) ? g.At(lookX, lookY) : null;
        if (t0 == null)
        {
            var guide = GuideAt(lookX, lookY);
            c.Print(102, 7, guide == null ? "未踏の地" : "未踏の地  /  案内あり", Sky);
            if (guide != null) c.Paragraph(102, 9, 31, guide, Gold, 2);
            c.Paragraph(102, 11, 31, guide == null
                ? "近づくと周囲の地形が地図に残る。400歩以内なら [U] で探索できる。"
                : "案内の地点には [G] で渡れる。地形は到着後に地図に残る。", Paper, 6);
        }
        else
        {
            string height = t0.Aquatic ? $"水深 {t0.Depth}" : $"標高 {t0.Height}";
            c.Print(102, 7, $"{Biomes[(int)t0.Biome]}  {height}  {Sim.Temperature(g, lookX, lookY, 0)}℃", Paper);
            var place = sites.FirstOrDefault(s => s.Id == t0.SiteId);
            if (place != null)
            {
                c.Paragraph(102, 9, 31, place.Name, Gold, 2);
                c.Paragraph(102, 11, 31, SiteInfo(place), Paper, 6);
            }
            else
            {
                int land = WorldGen.Landmass(g, lookX, lookY);
                c.Print(102, 9, land < 0 ? "外洋" : land == 0 ? "本島" : "離島", Gold);
                if (t0.Aquatic) c.Paragraph(102, 11, 30, "[Y] 筏を用意してから水へ。水中では [PgUp] で浮上。", Sky);
                else c.Print(102, 11, WorldGen.CanFound(g, lookX, lookY) ? "村を築ける土地" : "荒野", Moss);
            }
        }
        c.Rule(102, 18, 30); c.Print(102, 19, "照準からの方角と距離", Dim);
        int y0 = 21;
        foreach (var s in sites.OrderBy(s => Math.Max(Math.Abs(s.X - lookX), Math.Abs(s.Y - lookY))).Take(6))
        {
            bool charted = g.ChartedAt(s.X, s.Y);
            c.Print(102, y0++, Grid.Cut($"{(charted ? SiteGlyph(s) : '?')}  {s.Name}", 31), !charted ? Sky : s.IsTown ? Sun : Lilac);
            c.Print(105, y0++, s.X == lookX && s.Y == lookY ? "照準の地点" : Game.BearingFrom(lookX, lookY, s.X, s.Y), Dim);
        }
        int first = t0 == null ? 0 : (int)t0.Biome / 10 * 10;
        for (int i = first; i < Math.Min(first + 10, Biomes.Length); i++)
            c.Print(3 + (i - first) * 13, 36, Grid.Cut(MapGlyphs[i] + " " + Biomes[i], 12), Tints[i]);
        c.Print(3, 38, "@ 自分   + 照準   * 目印   . 未踏   ? 案内   O 街   o 村   t 部族   s スラム   x 廃墟   > 迷宮   ! 塔   F 砦   D 竜の住処", Dim);
        c.Print(3, 40, "[方向] 移動   [Shift+方向] 1歩   [Tab] 拠点   [Space] 地域 / 全域   [Home] 自分   [End] 目印   [Esc] 戻る", Paper);
        c.Print(3, 42, P.Z == 0 ? "[Enter] 目印    [U] 400歩まで徒歩    [G] 渡りの術  6 MP  探索済みか案内あり    [Delete] 目印を消す" :
            "[Enter] 地表に目印    [U] 帰路    [Delete] 目印を消す", Aqua);
    }
}
