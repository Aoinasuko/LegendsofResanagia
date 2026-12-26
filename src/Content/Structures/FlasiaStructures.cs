namespace Resanagia;

public static partial class WorldGen
{
    internal static void SpawnFlasias(Game g)
    {
        if (StructureCatalog.FlasiaForms.Length == 0 || StructureCatalog.FlasiaRolls == 0 ||
            g.Sites.Any(s => s.IsFlasia)) return;

        // Keep the terrain, loot and inhabitants of this wave independent
        // of the next rolls for ordinary encounters and settlements.
        uint saved = g.State;
        g.State = Sample(g.Seed ^ 0x21ab94cf, g.Year, g.Day) | 1;
        try
        {
            var towns = g.Sites.Where(s => s.IsTown).ToArray();
            var wave = new List<Site>();
            for (int roll = 0; roll < StructureCatalog.FlasiaRolls; roll++)
            {
                if (g.Roll(100) >= StructureCatalog.FlasiaChance) continue;
                int form = g.Pick(StructureCatalog.FlasiaForms);
                var d = StructureCatalog.Forms[form];
                // The first survey starts near the capital. Later fissures
                // can open on remote islands as well as around settlements.
                Site? near = towns.Length == 0 ? null : wave.Count == 0 ? towns[0] :
                    g.Roll(4) == 0 ? null : g.Pick(towns);
                if (FlasiaPlot(g, near, d) is not { } plot) continue;
                int type = form + g.Roll(StructureCatalog.AspectCount) * StructureCatalog.Forms.Count;
                var plan = StructureCatalog.At(type);
                int level = g.Roll(d.Min, d.Max + 1);
                string title = Loc.T("FlasiaStructure.Title", Name(g), d.Name), name = title;
                for (int n = 2; g.Sites.Any(s => s.Name == name); n++) name = $"{title}〈{n}〉";
                var site = new Site
                {
                    Id = g.Id(), Name = name, X = plot.X, Y = plot.Y, Founded = g.Year,
                    Type = type, DesignId = d.Id, Kind = d.Kind, Generator = d.Generator,
                    Difficulty = 1 + (level - 1) / 40, MinLevel = level, MaxLevel = level,
                    Origin = Loc.T("FlasiaStructure.Origin"),
                    Description = Loc.T("FlasiaStructure.Description", level, plan.Title, StructureCatalog.Hint(type))
                };
                g.Sites.Add(site);
                wave.Add(site);
                BuildFlasiaEntrance(g, site, plot.Height);
                BuildLevels(g, site);
                Society.PopulateLandmark(g, site);
            }
            if (wave.Count == 0) return;
            Sim.SpawnLandmarks(g, wave);
            if (StructureCatalog.DungeonDoorChance > 0) PlaceDungeonDoors(g, wave);
            Sim.EstablishBeasts(g, wave);
        }
        finally { g.State = saved; }
    }

    static (int X, int Y, int Height)? FlasiaPlot(Game g, Site? near, Design design)
    {
        const int clearance = 64;
        for (int attempt = 0; attempt < 20; attempt++)
        {
            int x = near == null ? g.Roll(Game.W) : near.X + g.Roll(-900, 901);
            int y = near == null ? g.Roll(Game.H) : near.Y + g.Roll(-900, 901);
            if (near != null && Math.Max(Math.Abs(x - near.X), Math.Abs(y - near.Y)) < 120) continue;
            if (!g.Inside(x - KeepX - 2, y - KeepY - 2) || !g.Inside(x + KeepX + 2, y + KeepY + 2) ||
                g.Player.Distance(x, y) < clearance || !design.Allows(g.At(x, y).Biome)) continue;
            if (g.Sites.Any(s => Math.Abs(s.X - x) <= clearance + KeepX + s.RadiusX &&
                Math.Abs(s.Y - y) <= clearance + KeepY + s.RadiusY)) continue;
            if (g.Camps.Any(c => !c.Destroyed && Math.Abs(c.X - x) <= clearance + KeepX + 5 &&
                Math.Abs(c.Y - y) <= clearance + KeepY + 4)) continue;
            if (Construction.Occupies(g, x, y, clearance + KeepX, clearance + KeepY) ||
                g.BuiltHeight.Keys.Any(k => Math.Abs(k % Game.W - x) <= clearance + KeepX &&
                    Math.Abs(k / Game.W - y) <= clearance + KeepY)) continue;
            if (!Vacant(g, x, y, false) || !Untouched(g, x, y)) continue;
            return (x, y, g.At(x, y + KeepY + 1).Height);
        }
        return null;
    }

    static bool Untouched(Game g, int x, int y)
    {
        bool Within(int u, int v) => Math.Abs(u - x) <= KeepX + 1 && Math.Abs(v - y) <= KeepY + 1;
        if (g.Actors.Any(a => a.Alive && Within(a.X, a.Y)) || g.Ground.Any(i => Within(i.X, i.Y)) ||
            g.Furnishings.Values.Any(f => Within(f.X, f.Y))) return false;
        for (int v = y - KeepY - 1; v <= y + KeepY + 1; v++)
        for (int u = x - KeepX - 1; u <= x + KeepX + 1; u++)
        {
            var t = g.At(u, v);
            if (t.SiteId != 0 || t.Aquatic || t.Open || t.WaterColumn ||
                t.Terrain is Terrain.Lava or Terrain.Road or Terrain.Bridge or Terrain.Stairs or Terrain.Oasis or Terrain.Fall ||
                g.Surface.ContainsKey(Game.Index(u, v, 0))) return false;
            if (u == x && v == y + KeepY + 1 && !t.Walkable) return false;
            // Player tunnels and upper floors are persistent even when
            // the original surface entrance has since been covered up.
            for (int z = Game.MinZ; z <= Game.MaxZ; z++)
                if (z != 0 && g.Levels.ContainsKey(Game.Index(u, v, z))) return false;
        }
        return true;
    }

    static void BuildFlasiaEntrance(Game g, Site s, int height)
    {
        var floor = new FloorPlan(g, KeepX, KeepY);
        switch (s.FlasiaType)
        {
            case FlasiaKind.Cave:
                floor.Cavern();
                break;
            case FlasiaKind.Tower:
                floor.Tower();
                break;
            case FlasiaKind.Ruin:
                floor.Room(0, 0, KeepX - 1, KeepY - 1);
                for (int u = -4; u <= 4; u += 2)
                for (int v = -3; v <= 3; v += 2)
                    if (Math.Abs(u) >= 2 && g.Roll(3) != 0) floor[u, v] = Terrain.Wall;
                break;
            case FlasiaKind.Fort:
                floor.Labyrinth(true);
                floor.Room(0, 0, 2, 2);
                foreach (int side in new[] { -1, 1 })
                    floor.Room(side * 4, 0, 1, 4);
                break;
        }
        // The threshold meets natural ground at its own elevation. Never
        // pin approach stairs outside the temporary footprint.
        for (int v = -KeepY; v <= KeepY; v++)
        for (int u = -KeepX; u <= KeepX; u++)
        {
            var t = g.Pin(s.X + u, s.Y + v);
            t.SiteId = s.Id;
            t.Height = height;
            bool door = u == 0 && v == KeepY;
            t.Terrain = door && s.FlasiaType is FlasiaKind.Tower or FlasiaKind.Fort ? Terrain.Door :
                u == 0 && v >= 0 ? Terrain.Floor :
                floor[u, v] == Terrain.Wall && s.FlasiaType == FlasiaKind.Cave ? Terrain.Rock : floor[u, v];
        }
    }
}
