using static Resanagia.Ink;

namespace Resanagia;

internal sealed partial class Adventure
{
    int diagramZ, stair;
    Ravine? Valley => g.Ravines.Find(r => Math.Abs(r.X - P.X) <= 4 && Math.Abs(r.Y - P.Y) <= 3);
    bool HasLevels => !Here.Aquatic && (Here.BuiltSteps || Here.Mine || P.Z != 0 || Local?.EndZ is < 0 or > 0 || Valley != null);
    bool PlayerStorey => P.Z > 0 && Local == null || Here.StairAbove != null && P.Z == 0;
    string LevelSite => PlayerStorey ? "自作の建物" : Here.Mine ? "坑道" : Local?.Name ?? "渓谷";
    (int X, int Y, int Min, int Max) Bounds3D
    {
        get
        {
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
                return (P.X, P.Y, min, max);
            }
            if (Local is { } s) return (s.X, s.Y, s.MinZ, s.MaxZ);
            var r = Valley;
            return (r?.X ?? P.X, r?.Y ?? P.Y, -1, 0);
        }
    }

    // Only present explored cells of this building, even if a second landmark is nearby.
    bool Charted(int x, int y, int z)
    {
        if (!g.Inside(x, y, z)) return false;
        var t = g.At(x, y, z);
        bool same = Here.Mine || PlayerStorey
            ? z == 0 || (z < 0 ? t.Mine : t.BuiltLevel || t.Open && t.SiteId == 0 || t.BridgeMaterial != null)
            : t.SiteId == Here.SiteId && (z == 0 || t.Mine == Here.Mine);
        return same && (t.Seen || z == P.Z && Sim.CanSee(g, x, y));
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
            g.Log("地表へ戻る階段が見当たらない。[B] で階段を建てよう。"); return;
        }
        var exits = Stairs(P.Z).Where(s => s.Dz == -Math.Sign(P.Z)).OrderBy(s => P.Distance(s.X, s.Y)).ToArray();
        if (exits.Length == 0) { g.Log("地表へ戻る階段がまだ見つかっていない。"); return; }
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
        if (k == Keys.Enter && P.Z != diagramZ) { notice = "別の階を閲覧中です。Home で現在の階に戻れます。"; return; }
        if (steps.Count == 0) { notice = "この階の階段はまだ記録されていません。"; return; }
        if (k is Keys.Tab or Keys.Left or Keys.Right) stair = Cycle(stair + (shift || k == Keys.Left ? -1 : 1), steps.Count);
        if (k == Keys.Enter) GoToStair(steps[stair]);
    }


    void DrawFloors(Grid c)
    {
        c.Clear();
        var b = Bounds3D;
        c.Print(6, 2, "+   階 層 図     /     " + LevelSite, Gold);
        c.Print(98, 2, "現在地   " + Game.LevelName(P.Z), Aqua);
        c.Rule(6, 4, 124);
        var steps = Stairs(diagramZ);
        for (int j = -1; j <= 1; j++)
        {
            int z = diagramZ - j, left = 6 + (j + 1) * 42;
            bool main = j == 0;
            if (z < b.Min || z > b.Max)
            {
                c.Center(left, 16, 40, z > b.Max ? "─   最上部   ─" : "─   最深部   ─", Line);
                continue;
            }
            c.Box(left, 7, 40, 20, main ? Base : Ink.Void, main ? Aqua : Line);
            c.Center(left + 1, 9, 38, Game.LevelName(z), main ? Aqua : Dim);
            bool any = false;
            for (int dy = -5; dy <= 5; dy++) for (int dx = -6; dx <= 6; dx++)
            {
                int x = b.X + dx, y = b.Y + dy;
                if (!Charted(x, y, z)) continue;
                any = true;
                Tile t = g.At(x, y, z);
                var (glyph, fg) = TileStyle(t, 1);
                if (Construction.At(g, x, y, z) is { } work) (glyph, fg) = (work.Glyph, work.Color);
                if (t.Terrain == Terrain.Rock && Mining.Outcrop(g, x, y, z) is { } ore) (glyph, fg) = (ore.Glyph, ore.Color);
                if (t.Trap is { Found: true }) (glyph, fg) = ('^', Coral);
                int bg = t.Open ? 0x462334 : t.Walkable ? 0x172734 : 0x303848;
                if (main && stair < steps.Count && steps[stair].X == x && steps[stair].Y == y) { bg = Gold; fg = Ink.Void; }
                if (P.Distance(x, y, z) == 0) { glyph = '@'; fg = Ink.Void; bg = Aqua; }
                c.Put(left + 19 + 2 * dx, 17 + dy, glyph, main ? fg : Mix(fg, Dim, .4), bg, 2);
            }
            if (!any) c.Center(left + 1, 16, 38, "未探索", Faint);
            if (z == P.Z) c.Center(left + 1, 24, 38, "@  現在の階", Aqua);
        }
        c.Center(0, 28, Grid.W, "< 上り階段      > 下り階段      ○ 吹き抜け      ▼ 崖      O 支柱      = 橋      暗い部分は未探索", Dim);
        c.Rule(6, 30, 124);
        if (steps.Count == 0) c.Center(0, 33, Grid.W, "この階で記録した階段はありません。", Dim);
        int firstStep = Math.Clamp(stair - 1, 0, Math.Max(0, steps.Count - 3));
        for (int i = firstStep; i < Math.Min(firstStep + 3, steps.Count); i++)
        {
            var s = steps[i];
            string target = s.Dz > 0 ? "<  上る" : ">  下りる";
            string position = P.Distance(s.X, s.Y) > 0 ? Bearing(s.X, s.Y)
                : diagramZ == P.Z ? "足元" : diagramZ > P.Z ? "真上" : "真下";
            if (diagramZ != P.Z) position += "   閲覧中";
            c.Center(7, 32 + (i - firstStep) * 2, 122, $"{(i == stair ? "*" : " ")}   {target}    {Game.LevelName(diagramZ + s.Dz)}へ    {position}", i == stair ? Gold : Dim);
        }
        c.Center(0, 38, Grid.W, "[↑↓] 階の切替    [PgUp/Dn] 10階    [Home] 現在の階    [Tab] 階段を選ぶ    [Esc] 戻る", Paper);
        c.Center(0, 40, Grid.W, "[Enter] 現在の階の階段へ歩く。足元ならその階段を使う。", Aqua);
    }
}

