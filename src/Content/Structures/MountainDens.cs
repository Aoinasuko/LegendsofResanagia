namespace Resanagia;

public static partial class WorldGen
{
    // The road ends at a single opening in the downhill face. Walk in on the
    // same plane, pass the bend in the gallery, then reach the inner stair.
    static void BuildMountainMouth(Game g, Site site, Design design)
    {
        int sx = site.X, sy = site.Y;
        int Radius((int X, int Y) d) => d.X != 0 ? site.RadiusX : site.RadiusY;
        Tile Outside((int X, int Y) d) => g.At(sx + (Radius(d) + 1) * d.X, sy + (Radius(d) + 1) * d.Y);
        var face = Directions.OrderBy(d => Outside(d).Height).ThenBy(d => !Outside(d).Walkable)
            .ThenBy(d => Sample(g.Seed, sx + d.X, sy + d.Y)).First();
        int mouth = Radius(face);
        int height = Outside(face).Height;
        int bend = Sample(g.Seed, sx, sy) % 2 == 0 ? 1 : -1;
        var (dx, dy) = face;
        for (int y = -site.RadiusY; y <= site.RadiusY; ++y)
            for (int x = -site.RadiusX; x <= site.RadiusX; ++x)
            {
                var t = g.At(sx + x, sy + y);
                int u = dx * x + dy * y, v = (dx * y - dy * x) * bend;
                bool chamber = Math.Abs(u) <= 2 && Math.Abs(v) <= 2;
                bool gallery = u >= 2 && (u < mouth - 1 && v == 1 || u == mouth - 1 && v is 0 or 1 || u == mouth && v == 0);
                bool recess = design.Motif switch
                {
                    0 => u is -3 or -4 && Math.Abs(v) <= 1,
                    1 => u == 0 && Math.Abs(v) <= 4,
                    2 => u is -1 or 1 && Math.Abs(v) <= 4,
                    3 => u is -2 or -3 && Math.Abs(v) <= 3,
                    _ => u is -3 or -4 && v is 1 or 2
                };
                t.SiteId = site.Id;
                t.Depth = 0;
                if (chamber || gallery || recess)
                {
                    t.Terrain = Terrain.Floor;
                    t.Height = height;
                }
                else
                {
                    t.Terrain = Terrain.Rock;
                    t.Height = Math.Min(Game.MaxZ, Math.Max(t.Height, height + 3 + Math.Max(0, 2 - u)));
                }
            }
        // The reserved apron is dry. Keep it level and clear of natural rock.
        for (int side = -1; side <= 1; side++)
        {
            var t = g.Pin(sx + (mouth + 1) * dx - side * dy, sy + (mouth + 1) * dy + side * dx);
            t.Height = height;
            t.Terrain = Terrain.Road;
        }
        site.Description += Loc.T("Mountain.Approach", Game.BearingFrom(sx, sy, sx + mouth * dx, sy + mouth * dy));
    }
}

internal static partial class Roads
{
    internal static void MountainCamps(Game g)
    {
        foreach (var s in g.Sites.Where(s => s.Mountainside == MountainDen.Bandit))
        {
            var mouth = g.Cells(s, 0).Single(c => c.Tile.Walkable &&
                (Math.Abs(c.X - s.X) == s.RadiusX || Math.Abs(c.Y - s.Y) == s.RadiusY));
            var camp = new BandCamp
            {
                Id = g.Id(), MountainSiteId = s.Id, Name = s.Name, Year = s.Founded, Origin = s.Origin,
                X = s.X, Y = s.Y + 1, WatchX = mouth.X, WatchY = mouth.Y
            };
            g.At(camp.X, camp.Y).BandId = camp.Id;
            g.Camps.Add(camp);
            Recruit(g, camp);
            Recruit(g, camp);
        }
    }
}

public static partial class Sim
{
    static void DenGuards(Game g, Site site, int z, HashSet<(int, int, int)> occupied)
    {
        var types = StructureCatalog.Definition(site.Type).Guards;
        var guards = CreatureDefinitions.Monsters.Where(m => types.Contains(m.Name)).ToArray();
        var band = site.Mountainside == MountainDen.Bandit ? g.Camps.Find(c => c.MountainSiteId == site.Id) : null;
        if (band is { Destroyed: true }) return;
        var rng = ModApi.RandomFor(g, "Core.Mountain.Guards", site.Id, z);
        var cells = g.Cells(site, z).ToArray();
        var stairs = cells.Where(c => c.Tile.Up || c.Tile.Down).ToArray();
        var candidates = cells.Where(c => c.Tile.Terrain == Terrain.Floor && c.Tile.Trap == null &&
            !occupied.Contains((c.X, c.Y, z)) && !g.At(c.X, c.Y, z + 1).Open &&
            (z != 0 || Math.Abs(c.X - site.X) < site.RadiusX && Math.Abs(c.Y - site.Y) < site.RadiusY)).ToArray();
        int Distance((int X, int Y, Tile Tile) c) =>
            stairs.Min(s => Math.Max(Math.Abs(s.X - c.X), Math.Abs(s.Y - c.Y)));
        int count = z == 0 ? 2 : rng.Next(2, 4);
        foreach (var c in candidates.Where(c => Distance(c) >= 2)
            .OrderByDescending(c => Distance(c) >= 3).ThenBy(_ => rng.Next()).Take(count))
        {
            occupied.Add((c.X, c.Y, z));
            var a = Create(g, guards[rng.Next(guards.Length)], c.X, c.Y, site.Id, z);
            if (band != null) a.BandId = band.Id;
        }
    }
}
