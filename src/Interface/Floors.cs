using static Resanagia.Ink;

namespace Resanagia;

internal sealed partial class Adventure
{
    int diagramZ, stair;
    const int StairPage = 5;
    Ravine? Valley => g.Ravines.Find(r => Math.Abs(r.X - P.X) <= 4 && Math.Abs(r.Y - P.Y) <= 3);
    bool HasLevels => !Here.Aquatic && (Here.Rope != null || Here.BuiltSteps || Here.Mine || P.Z != 0 || Local?.EndZ is < 0 or > 0 || Valley != null);
    bool PlayerStorey => P.Z > 0 && Local == null || Here.StairAbove != null && P.Z == 0;
    string LevelSite => PlayerStorey ? Loc.T("UI.Floors.LevelSite.01") : Here.Mine ? Loc.T("UI.Floors.LevelSite.02") : Local?.Name ?? Loc.T("UI.Floors.LevelSite.03");
    (int X, int Y, int Min, int Max) Bounds3D
    {
        get
        {
            var rope = Here.Rope;
            (int, int, int, int) WithRope(int x, int y, int min, int max)
            {
                if (rope == null) return (x, y, min, max);
                if (Math.Abs(x - P.X) > 6 || Math.Abs(y - P.Y) > 5) (x, y) = (P.X, P.Y);
                return (x, y, Math.Min(min, rope.Bottom), Math.Max(max, rope.Top));
            }
            if (Here.Mine || PlayerStorey)
            {
                int min = Math.Min(0, P.Z), max = Math.Max(0, P.Z);
                for (int y = P.Y - 5; y <= P.Y + 5; y++) for (int x = P.X - 6; x <= P.X + 6; x++)
                    if (g.Inside(x, y))
                    {
                        long key = Game.Index(x, y, 0);
                        min = Math.Min(min, g.MineDepth.GetValueOrDefault(key));
                        max = Math.Max(max, g.BuiltHeight.GetValueOrDefault(key));
                    }
                return WithRope(P.X, P.Y, min, max);
            }
            if (Local is { } s) return WithRope(s.X, s.Y, s.MinZ, s.MaxZ);
            var r = Valley;
            return WithRope(r?.X ?? P.X, r?.Y ?? P.Y, -1, 0);
        }
    }

    // Only present explored cells of this building, even if a second landmark is nearby.
    bool Charted(int x, int y, int z)
    {
        if (!g.Inside(x, y, z)) return false;
        var t = g.At(x, y, z);
        bool onRope = x == P.X && y == P.Y && Here.Rope?.Connects(z) == true;
        bool same = Here.Mine || PlayerStorey
            ? z == 0 || (z < 0 ? t.Mine : t.BuiltLevel || t.Open && t.SiteId == 0 || t.BridgeMaterial != null)
            : t.SiteId == Here.SiteId && (z == 0 || t.Mine == Here.Mine);
        return (same || onRope) && (t.Seen || z == P.Z && Sim.CanSee(g, x, y));
    }
    List<(int X, int Y, int Dz)> Stairs(int z)
    {
        var (cx, cy, _, _) = Bounds3D;
        List<(int X, int Y, int Dz)> list = [];
        for (int y = cy - 5; y <= cy + 5; y++) for (int x = cx - 6; x <= cx + 6; x++)
        {
            var t = g.At(x, y, z);
            if ((!t.Up && !t.Down) || !Charted(x, y, z)) continue;
            if (t.Up) list.Add((x, y, 1));
            if (t.Down) list.Add((x, y, -1));
        }
        return list;
    }
    void OpenFloors()
    {
        diagramZ = P.Z; stair = 0; page = Page.Floors;
    }
    void TowardSurface()
    {
        if (Here.Aquatic) { Act(() => Sim.Climb(g, 1)); return; }
        if (Here.Mine && P.Z < 0 || PlayerStorey && P.Z > 0)
        {
            // Search the connected tunnel, including ladders beyond the chart.
            var queue = new Queue<(int X, int Y)>();
            var visited = new HashSet<(int, int)> { (P.X, P.Y) };
            queue.Enqueue((P.X, P.Y));
            while (queue.TryDequeue(out var tile))
            {
                var step = g.At(tile.X, tile.Y, P.Z);
                if (P.Z < 0 ? step.Up : step.Down) { GoToStair((tile.X, tile.Y, -Math.Sign(P.Z))); return; }
                for (int y = tile.Y - 1; y <= tile.Y + 1; y++) for (int x = tile.X - 1; x <= tile.X + 1; x++)
                    if (visited.Add((x, y)) && SafeStep(g.At(x, y, P.Z)) && Charted(x, y, P.Z))
                        queue.Enqueue((x, y));
            }
            g.Log(Loc.T("Log.Floors.TowardSurface.01")); return;
        }
        var exits = Stairs(P.Z).Where(s => s.Dz == -Math.Sign(P.Z)).OrderBy(s => P.Distance(s.X, s.Y)).ToArray();
        if (exits.Length == 0) { g.Log(Loc.T("Log.Floors.TowardSurface.02")); return; }
        GoToStair(exits[0]);
    }
    void GoToStair((int X, int Y, int Dz) s)
    {
        if (P.Distance(s.X, s.Y) == 0) Act(() => Sim.Climb(g, s.Dz));
        else Travel(s.X, s.Y);
    }
    void FloorKey(Keys k, bool shift)
    {
        if (k is Keys.Escape or Keys.V) { CloseMenu(); return; }
        var b = Bounds3D;
        int dz = k switch
        {
            Keys.Up or Keys.W => 1,
            Keys.Down or Keys.S => -1,
            Keys.PageUp => 10,
            Keys.PageDown => -10,
            Keys.Home => P.Z - diagramZ,
            _ => 0
        };
        if (dz != 0) { diagramZ = Math.Clamp(diagramZ + dz, b.Min, b.Max); stair = 0; return; }
        var steps = Stairs(diagramZ);
        if (k is >= Keys.A and <= Keys.Z)
        {
            int first = MenuLetters.Start(stair, StairPage);
            int choice = MenuLetters.Index(k, Math.Min(steps.Count - first, StairPage));
            if (choice < 0) return;
            stair = first + choice;
            if (P.Z == diagramZ) k = Keys.Enter;
        }
        if (k == Keys.Enter && P.Z != diagramZ) { notice = Loc.T("UI.Floors.FloorKey.01"); return; }
        if (steps.Count == 0) { notice = Loc.T("UI.Floors.FloorKey.02"); return; }
        if (k is Keys.Tab or Keys.Left or Keys.Right) stair = Cycle(stair + (shift || k == Keys.Left ? -1 : 1), steps.Count);
        if (k == Keys.Enter) GoToStair(steps[stair]);
    }


    void DrawFloors(Grid c)
    {
        c.Clear();
        var b = Bounds3D;
        c.Print(6, 2, Grid.Cut(Loc.T("UI.Floors.DrawFloors.01") + LevelSite, 90), Gold);
        c.Print(98, 2, Loc.T("UI.Floors.DrawFloors.02") + Game.LevelName(P.Z), Aqua);
        var steps = Stairs(diagramZ);
        for (int j = -1; j <= 1; j++)
        {
            int z = diagramZ - j, left = 6 + (j + 1) * 42;
            bool main = j == 0;
            if (z < b.Min || z > b.Max)
            {
                c.Center(left, 16, 40, z > b.Max ? Loc.T("UI.Floors.DrawFloors.03") : Loc.T("UI.Floors.DrawFloors.04"), Dim);
                continue;
            }
            c.Center(left + 1, 9, 38, main ? "[" + Game.LevelName(z) + "]" : Game.LevelName(z), main ? Aqua : Dim);
            bool any = false;
            for (int dy = -5; dy <= 5; dy++) for (int dx = -6; dx <= 6; dx++)
            {
                int x = b.X + dx, y = b.Y + dy;
                if (!Charted(x, y, z)) continue;
                any = true;
                Tile t = g.At(x, y, z);
                var (glyph, fg) = TileStyle(t, 1);
                if (t.Terrain != Terrain.Door && Construction.At(g, x, y, z) is { } work) (glyph, fg) = (work.Glyph, work.Color);
                if (t.Terrain == Terrain.Rock && Mining.Outcrop(g, x, y, z) is { } ore) (glyph, fg) = (ore.Glyph, ore.Color);
                if (t.Trap is { Found: true }) (glyph, fg) = ('^', Coral);
                if (main && t.Rope == null && (t.Up || t.Down))
                    fg = stair < steps.Count && steps[stair].X == x && steps[stair].Y == y ? Sun : Dim;
                if (P.Distance(x, y, z) == 0) { glyph = '@'; fg = Aqua; }
                c.Put(left + 19 + 2 * dx, 17 + dy, glyph, main ? fg : Mix(fg, Dim, .4), span: 2);
            }
            if (!any) c.Center(left + 1, 16, 38, Loc.T("UI.Floors.DrawFloors.05"), Faint);
            if (z == P.Z) c.Center(left + 1, 24, 38, Loc.T("UI.Floors.DrawFloors.06"), Aqua);
        }
        string legend = Loc.T("UI.Floors.DrawFloors.07");
        string ropeLegend = "< > ↕ " + Loc.T("UI.Rope.Name");
        string altarLegend = Altars.Glyph + " " + Loc.T("Altars.Legend");
        int leftEdge = (Grid.W - Grid.Width(legend) - Grid.Width(ropeLegend) - Grid.Width(altarLegend) - 6) / 2;
        c.Print(leftEdge, 28, legend, Dim);
        c.Print(leftEdge + Grid.Width(legend) + 3, 28, ropeLegend, RopeColor);
        c.Print(leftEdge + Grid.Width(legend) + Grid.Width(ropeLegend) + 6, 28, altarLegend, Gold);
        if (steps.Count == 0) c.Center(0, 33, Grid.W, Loc.T("UI.Floors.DrawFloors.08"), Dim);
        int firstStep = MenuLetters.Start(stair, StairPage);
        if (steps.Count > StairPage) c.Print(99, 31, $"{stair + 1} / {steps.Count}", Dim);
        for (int i = firstStep; i < Math.Min(firstStep + StairPage, steps.Count); i++)
        {
            var s = steps[i];
            var t = g.At(s.X, s.Y, diagramZ);
            bool usesRope = t.Rope?.Connects(diagramZ + s.Dz) == true;
            string target = usesRope ? $"{StairGlyph(t)}  " + Loc.T(s.Dz > 0 ? "UI.Rope.Ascend" : "UI.Rope.Descend")
                : Loc.T(s.Dz > 0 ? "UI.Floors.DrawFloors.09" : "UI.Floors.DrawFloors.10");
            string position = P.Distance(s.X, s.Y) > 0 ? Bearing(s.X, s.Y)
                : diagramZ == P.Z ? Loc.T("UI.Floors.DrawFloors.11") : diagramZ > P.Z ? Loc.T("UI.Floors.DrawFloors.12") : Loc.T("UI.Floors.DrawFloors.13");
            if (diagramZ != P.Z) position += Loc.T("UI.Floors.DrawFloors.14");
            int row = i - firstStep;
            if (i == stair) c.Print(39, 31 + row, ">", Aqua);
            c.Print(41, 31 + row, Loc.T("UI.Floors.DrawFloors.15", MenuLetters.Label(row), target,
                Game.LevelName(diagramZ + s.Dz), position), usesRope ? RopeColor : i == stair ? Aqua : Paper);
        }
        string keys = Ui("Floor");
        if (steps.Count > 0) keys += "  " + Ui("Stairs") + (diagramZ == P.Z ? "  " + Ui("Ascend") : "");
        c.Print(2, 43, keys + "  " + Ui("Back"), Aqua);
    }
}

