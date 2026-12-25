namespace Resanagia;

public record Ravine(int X, int Y);
public partial class Game
{
    public List<Ravine> Ravines = [];
    public int DropDepth(int x, int y, int z)
    {
        int depth = 0;
        while (At(x, y, z - depth).Open) depth++;
        return depth;
    }
}

public static partial class WorldGen
{
    static readonly (int X, int Y)[] Neighbors = [(1, 0), (0, 1), (-1, 0), (0, -1)];

    static void ConnectLevels(Game g, int x, int y, int z, int dz)
    {
        var lower = g.At(x, y, Math.Min(z, z + dz));
        var higher = g.At(x, y, Math.Max(z, z + dz));
        if (!lower.Walkable || !higher.Walkable) throw new InvalidOperationException("階段の足場がありません。");
        lower.Up = true;
        higher.Down = true;
        lower.Terrain = higher.Terrain = Terrain.Stairs;
    }

    public const int MaxDungeonDepth = 50;


    // Floor coordinates are shared with the surface. An opening is a vertical column
    // of air, so every cell immediately underneath it must be air or a real floor.
    public static void BuildLevels(Game g, Site s)
    {
        var plan = StructureCatalog.At(s.Type);
        bool small = StructureCatalog.Definition(s.Type).Small;
        int dz = s.Kind == SiteKind.Tower ? 1 : -1;
        int count = StructureCatalog.Storeys(g, s);
        if (dz > 0) s.MaxZ = count; else s.MinZ = -count;
        int shaftX = g.Roll(2) * 2 - 1, shaftY = g.Roll(2) * 2 - 1;
        var ground = g.At(s.X, s.Y);
        int entryX = 0, entryY = 0;
        for (int level = 1; level <= count; level++)
        {
            int z = level * dz;
            var floor = new FloorPlan(g, s.RadiusX, s.RadiusY);
            foreach (var step in StructureCatalog.Program(s, level))
            {
                switch (step.Op)
                {
                    case "Tower": floor.Tower(); break;
                    case "Cavern": floor.Cavern(); break;
                    case "DenseMaze": floor.Labyrinth(true); break;
                    case "Maze": floor.Labyrinth(g.Roll(3) == 0); break;
                    case "Join": case "Room": Draw(step); break;
                    default:
                        foreach (var edit in step.Generate(g, s, level, z)) Draw(edit);
                        break;
                }
            }
            void Draw(Carving edit)
            {
                floor.Join(edit.X, edit.Y);
                if (edit.Op == "Room") floor.Room(edit.X, edit.Y, edit.W, edit.H);
            }

            // A ring of solid floor gives a safe way around the shared shaft.
            floor.Join(shaftX, shaftY);
            floor.Room(shaftX, shaftY, 1, 1);
            // The corner opposite the shaft room is eight steps from its
            // outer corner. At least one is four steps from any entry, even
            // on a 5x5 interior. Both are joined before opening the shaft.
            if (small) floor.Join(-2 * shaftX, -2 * shaftY);
            floor.Join(entryX, entryY);
            floor.Landing(entryX, entryY);
            // Stone galleries interrupt very long shafts every six levels.
            bool bottom = z == s.MinZ || level % 6 == 0;
            if (!bottom) floor[shaftX, shaftY] = Terrain.Chasm;
            var distances = floor.Distances(entryX, entryY);
            var remote = distances.Where(p => p.Value >= 4 && Math.Max(Math.Abs(p.Key.X), Math.Abs(p.Key.Y)) >= 2)
                .OrderByDescending(p => p.Value).Take(4).ToArray();
            if (remote.Length == 0) throw new InvalidOperationException("階段を置ける部屋がありません。");
            var next = g.Pick(remote).Key;
            if (level < count) floor.Landing(next.X, next.Y);
            floor.Decorate(plan, entryX, entryY, next.X, next.Y, shaftX, shaftY);
            if (z < -30) floor.Magma(z);
            for (int y = -s.RadiusY; y <= s.RadiusY; y++)
                for (int x = -s.RadiusX; x <= s.RadiusX; x++)
                {
                    Terrain terrain = floor[x, y];
                    if (terrain == Terrain.Wall && dz < 0 && plan.Layout == 3) terrain = Terrain.Rock;
                    g.Levels.Add(Game.Index(s.X + x, s.Y + y, z), new Tile
                    {
                        SiteId = s.Id,
                        Terrain = terrain,
                        Biome = z < -50 ? Biome.Lava : ground.Biome,
                        Height = ground.Height + 4 * z
                    });
                }
            ConnectLevels(g, s.X + entryX, s.Y + entryY, z - dz, dz);
            entryX = next.X;
            entryY = next.Y;
        }
        // Make additional side drops only where they leave stair-to-stair routes intact.
        for (int z = s.MinZ + 1; z <= s.MaxZ; z++)
        {
            if (z == 0) continue;
            // The shared shaft can only be tested after its lower floor exists.
            if (g.At(s.X + shaftX, s.Y + shaftY, z).Open)
                Sim.OpeningGenerated(g, s.X + shaftX, s.Y + shaftY, z);
            int n = small ? 1 : g.Roll(1, 4);
            var choices = g.Cells(s, z).Where(c => c.Tile.Terrain == Terrain.Floor &&
                g.At(c.X, c.Y, z - 1).Terrain == Terrain.Floor &&
                Math.Max(Math.Abs(c.X - s.X), Math.Abs(c.Y - s.Y)) >= 2).OrderBy(_ => g.Roll(100000)).ToList();
            foreach (var c in choices)
            {
                if (!TryOpen(g, s, c.X, c.Y, z, dz < 0 ? Terrain.Cliff : Terrain.Chasm)) continue;
                if (--n == 0) break;
            }
        }
        if (dz < 0 && s.Mountainside == MountainDen.None)
        {
            // An underground entrance may also have a drop from the surface.
            // Check all surface approach routes before removing any floor.
            var options = g.Cells(s, 0).Where(c => c.Tile.Terrain == Terrain.Floor && c.Tile.Pillar == null &&
                (!small || c.X != s.X) &&
                g.At(c.X, c.Y, -1).Terrain == Terrain.Floor).OrderBy(_ => g.Roll(100000));
            foreach (var c in options)
                if (TryOpen(g, s, c.X, c.Y, 0, Terrain.Cliff)) break;
        }
        for (int z = s.MinZ; z <= s.MaxZ; z++)
        {
            PlacePillars(g, s, z);
            if (z < 0 && s.Kind != SiteKind.Lair) PlaceMechanisms(g, s, z);
        }
        Altars.Dungeon(g, s);
    }

    static void PlacePillars(Game g, Site site, int z)
    {
        // Add supports only after carving every stair and drop. A pillar is
        // passable, so it never cuts the generated floor's escape route.
        var cells = g.Cells(site, z).Where(c => c.Tile.Terrain == Terrain.Floor && c.Tile.Pillar == null &&
            !c.Tile.Up && !c.Tile.Down && !g.At(c.X, c.Y, z + 1).Open).ToList();
        uint pattern = Sample(g.Seed ^ z, site.X, site.Y);
        string material = z < 0 ? ((pattern & 1) == 0 ? "slate" : "granite") :
            site.Kind == SiteKind.Tower ? "marble" : (pattern & 1) == 0 ? "oak" : "granite";
        foreach (int side in new[] { -1, 1 })
        {
            if (cells.Count == 0) break;
            int x = site.X + side * 3, y = site.Y + side * ((int)(pattern % 5) - 2);
            var chosen = cells.MinBy(c => Math.Abs(c.X - x) + Math.Abs(c.Y - y));
            chosen.Tile.Pillar = material;
            cells.Remove(chosen);
        }
    }

    static bool TryOpen(Game g, Site s, int x, int y, int z, Terrain kind)
    {
        if (!CanBlock(g, s, x, y, z)) return false;
        g.At(x, y, z).Terrain = kind;
        Sim.OpeningGenerated(g, x, y, z);
        return true;
    }

    internal static bool CanBlock(Game g, Site s, int x, int y, int z)
    {
        var tile = g.At(x, y, z);
        if (tile.Up || tile.Down || tile.Open) return false;
        static bool Safe(Tile t) => t.Walkable && t.Terrain != Terrain.Lava;
        // All neighboring paths must still be connected without the candidate.
        var adjacent = Neighbors.Select(d => (X: x + d.X, Y: y + d.Y))
            .Where(p => Safe(g.At(p.X, p.Y, z)) && g.At(p.X, p.Y, z).SiteId == s.Id).ToArray();
        if (adjacent.Length < 2) return adjacent.Length == 1;
        HashSet<(int X, int Y)> visited = [adjacent[0]];
        Queue<(int X, int Y)> queue = new();
        queue.Enqueue(adjacent[0]);
        while (queue.TryDequeue(out var p))
        {
            foreach (var d in Neighbors)
            {
                int xx = p.X + d.X, yy = p.Y + d.Y;
                if (xx == x && yy == y || visited.Contains((xx, yy))) continue;
                var t = g.At(xx, yy, z);
                if (t.SiteId == s.Id && Safe(t)) { visited.Add((xx, yy)); queue.Enqueue((xx, yy)); }
            }
        }
        return adjacent.All(visited.Contains);
    }

    // Local generation workspace. All carving joins a connected component.
    sealed class FloorPlan(Game rng, int halfX, int halfY)
    {
        readonly Terrain[] cells = Enumerable.Repeat(Terrain.Wall, (2 * halfX + 1) * (2 * halfY + 1)).ToArray();
        public Terrain this[int x, int y]
        {
            get => cells[(y + halfY) * (2 * halfX + 1) + x + halfX];
            set => cells[(y + halfY) * (2 * halfX + 1) + x + halfX] = value;
        }
        bool Interior(int x, int y) => Math.Abs(x) < halfX && Math.Abs(y) < halfY;
        public void Room(int cx, int cy, int rx, int ry)
        {
            for (int y = cy - ry; y <= cy + ry; y++)
                for (int x = cx - rx; x <= cx + rx; x++)
                    if (Interior(x, y)) this[x, y] = Terrain.Floor;
        }
        public void Landing(int x, int y)
        {
            foreach (var d in Neighbors)
                if (Interior(x + d.X, y + d.Y) && this[x + d.X, y + d.Y] == Terrain.Wall)
                    this[x + d.X, y + d.Y] = Terrain.Floor;
        }
        IEnumerable<(int X, int Y)> InteriorCells()
        {
            for (int y = 1 - halfY; y < halfY; y++)
                for (int x = 1 - halfX; x < halfX; x++) yield return (x, y);
        }
        public void Join(int x, int y)
        {
            // XML and DLL instructions use the full-size coordinate system.
            x = Math.Clamp(x, 1 - halfX, halfX - 1);
            y = Math.Clamp(y, 1 - halfY, halfY - 1);
            if (this[x, y] == Terrain.Floor) return;
            var end = InteriorCells().Where(p => this[p.X, p.Y] == Terrain.Floor)
                .MinBy(p => Math.Abs(p.X - x) + Math.Abs(p.Y - y));
            while ((x, y) != end)
            {
                this[x, y] = Terrain.Floor;
                if (y == end.Y || x != end.X && rng.Roll(2) == 0) x += Math.Sign(end.X - x);
                else y += Math.Sign(end.Y - y);
            }
        }

        public void Labyrinth(bool tight)
        {
            // Random depth-first spanning tree, then a few chambers and optional loops.
            var stack = new Stack<(int X, int Y)>();
            int edgeX = halfX - 1, edgeY = Math.Min(halfY - 1, 3);
            stack.Push((-edgeX, -edgeY)); this[-edgeX, -edgeY] = Terrain.Floor;
            Span<(int X, int Y)> choices = stackalloc (int, int)[4];
            while (stack.TryPeek(out var cell))
            {
                int count = 0;
                foreach (var d in Neighbors)
                {
                    int x = cell.X + 2 * d.X, y = cell.Y + 2 * d.Y;
                    if (Interior(x, y) && this[x, y] == Terrain.Wall) choices[count++] = (x, y);
                }
                if (count == 0) { stack.Pop(); continue; }
                var next = choices[rng.Roll(count)];
                this[(cell.X + next.X) / 2, (cell.Y + next.Y) / 2] = this[next.X, next.Y] = Terrain.Floor;
                stack.Push(next);
            }
            int rooms = tight ? 1 : rng.Roll(2, 5);
            for (int j = 0; j < rooms; j++)
                Room(rng.Roll(edgeX + 1) * 2 - edgeX, rng.Roll(edgeY + 1) * 2 - edgeY, tight ? 1 : rng.Roll(1, 3), 1);
            foreach (var p in InteriorCells())
                if (this[p.X, p.Y] == Terrain.Wall && rng.Roll(tight ? 20 : 7) == 0 &&
                    Neighbors.Count(d => this[p.X + d.X, p.Y + d.Y] == Terrain.Floor) > 1)
                    this[p.X, p.Y] = Terrain.Floor;
        }

        public void Cavern()
        {
            // Grow irregular pockets from a central gallery, leaving rocky spurs.
            Room(0, 0, 1, 1);
            var fringe = new List<(int X, int Y)> { (-1, 0), (1, 0), (0, -1), (0, 1) };
            int size = rng.Roll(47, 68) * ((2 * halfX - 1) * (2 * halfY - 1) - 9) / 90;
            while (size > 0 && fringe.Count > 0)
            {
                int i = rng.Roll(fringe.Count);
                var p = fringe[i];
                var opts = Neighbors.Select(d => (X: p.X + d.X, Y: p.Y + d.Y))
                    .Where(u => Interior(u.X, u.Y) && this[u.X, u.Y] == Terrain.Wall).ToArray();
                if (opts.Length == 0) { fringe.RemoveAt(i); continue; }
                var u = rng.Pick(opts);
                this[u.X, u.Y] = Terrain.Floor; fringe.Add(u); size--;
            }
        }
        public void Tower()
        {
            if (halfX < KeepX)
            {
                // One partition with a gap leaves space for both landings.
                Room(0, 0, halfX - 1, halfY - 1);
                int side = rng.Roll(2) == 0 ? -1 : 1, door = rng.Roll(-1, 2);
                for (int y = 1 - halfY; y < halfY; ++y)
                    if (y != door) this[side, y] = Terrain.Wall;
                return;
            }
            // Vary the outline and cut radial partitions, each with a gap.
            int rx = rng.Roll(4, 6), ry = rng.Roll(3, 5), cut = rng.Roll(1, 4);
            foreach (var p in InteriorCells())
                if (Math.Abs(p.X) <= rx && Math.Abs(p.Y) <= ry && Math.Abs(p.X) + Math.Abs(p.Y) <= rx + ry - cut)
                    this[p.X, p.Y] = Terrain.Floor;
            int gap = rng.Roll(-1, 2);
            foreach (var p in InteriorCells())
                if (this[p.X, p.Y] == Terrain.Floor &&
                   (Math.Abs(p.X) == 2 && p.Y != gap || Math.Abs(p.Y) == 2 && Math.Abs(p.X) < 2 && p.X != -gap))
                    this[p.X, p.Y] = Terrain.Wall;
            // Join any wings isolated by the partitions.
            var islands = InteriorCells().Where(p => this[p.X, p.Y] == Terrain.Floor).ToArray();
            var connected = Distances(0, 0);
            foreach (var p in islands)
                if (!connected.ContainsKey(p)) this[p.X, p.Y] = Terrain.Wall;
            foreach (var p in islands) Join(p.X, p.Y);
        }
        public Dictionary<(int X, int Y), int> Distances(int x, int y)
        {
            var result = new Dictionary<(int X, int Y), int> { [(x, y)] = 0 };
            var queue = new Queue<(int X, int Y)>();
            queue.Enqueue((x, y));
            while (queue.TryDequeue(out var p))
            {
                foreach (var d in Neighbors)
                {
                    int xx = p.X + d.X, yy = p.Y + d.Y;
                    if (this[xx, yy] == Terrain.Floor && result.TryAdd((xx, yy), result[p] + 1)) queue.Enqueue((xx, yy));
                }
            }
            return result;
        }
        public void Decorate(StructurePlan plan, int ex, int ey, int tx, int ty, int sx, int sy)
        {
            foreach (var p in InteriorCells())
            {
                if (this[p.X, p.Y] != Terrain.Floor || Math.Abs(p.X - ex) + Math.Abs(p.Y - ey) < 2 ||
                    Math.Abs(p.X - tx) + Math.Abs(p.Y - ty) < 2 || Math.Abs(p.X - sx) + Math.Abs(p.Y - sy) < 2) continue;
                if (rng.Roll(16) > plan.Severity) continue;
                this[p.X, p.Y] = plan.Hazard switch
                {
                    1 => Terrain.Water,
                    2 => Terrain.Berry,
                    3 => Terrain.Ground,
                    4 => Terrain.Floor,
                    _ => Terrain.Floor
                };
            }
        }
        public void Magma(int z)
        {
            // Flood rock beside passages, preserving all previously carved safe paths.
            int chance = z < -50 ? 75 : 6;
            foreach (var p in InteriorCells())
            {
                if (this[p.X, p.Y] != Terrain.Wall || rng.Roll(100) >= chance) continue;
                if (Neighbors.Any(d => this[p.X + d.X, p.Y + d.Y] is Terrain.Floor or Terrain.Lava))
                    this[p.X, p.Y] = Terrain.Lava;
            }
        }
    }

    // A ravine is exposed to daylight. Its walls at Z=0 border an accessible,
    // winding valley one level below, with a stair at either end.
    static void BuildRavines(Game g)
    {
        for (int attempt = 0; attempt < 3000 && g.Ravines.Count < 24; attempt++)
        {
            int x = g.Roll(6, Game.W - 6), y = g.Roll(5, Game.H - 5);
            if (!BiomeData.Of(g.At(x, y).Biome).Steep) continue;
            if (!Vacant(g, x, y, false)) continue;
            bool clear = true;
            for (int v = -3; v <= 3 && clear; v++)
                for (int u = -4; u <= 4; u++)
                    if (g.At(x + u, y + v).Terrain is Terrain.Water or Terrain.Fall or Terrain.Oasis ||
                       g.Inside(x + u, y + v, -1)) { clear = false; break; }
            if (!clear) continue;
            g.Ravines.Add(new(x, y));
            int height = g.At(x, y).Height, offset = 0;
            for (int u = -4; u <= 4; u++)
            {
                if (Math.Abs(u) >= 3) offset = 0;
                else offset = Math.Clamp(offset + g.Roll(-1, 2), -1, 1);
                for (int v = -3; v <= 3; v++)
                {
                    int xx = x + u, yy = y + v;
                    var top = g.Pin(xx, yy);
                    bool valley = Math.Abs(u) <= 3 && Math.Abs(v - offset) <= 1;
                    g.Levels.Add(Game.Index(xx, yy, -1), new Tile
                    {
                        Biome = top.Biome,
                        Height = height - 4,
                        Terrain = !valley ? Terrain.Rock : g.Roll(4) == 0 ? Terrain.Berry : Terrain.Ground
                    });
                    top.Height = height;
                    if (valley) top.Terrain = Terrain.Cliff;
                    else if (!top.Walkable || top.Terrain == Terrain.Lava) top.Terrain = Terrain.Ground;
                }
            }
            foreach (int side in new[] { -3, 3 })
            {
                g.At(x + side, y).Terrain = Terrain.Ground;
                ConnectLevels(g, x + side, y, 0, -1);
            }
        }
    }
}
