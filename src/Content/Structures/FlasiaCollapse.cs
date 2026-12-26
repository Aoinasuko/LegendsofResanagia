namespace Resanagia;

internal static partial class Stability
{
    // A quake removes all support together. Resolve each occupied cell once
    // against the new surface, including occupants of an underground room.
    internal static void CollapseFlasias(Game g, Site[] sites, HashSet<int> ids)
    {
        if (sites.Length == 0) return;
        var columns = new Dictionary<long, (int Low, int High)>();
        foreach (var site in sites)
            for (int y = site.Y - site.RadiusY; y <= site.Y + site.RadiusY; y++)
                for (int x = site.X - site.RadiusX; x <= site.X + site.RadiusX; x++)
                {
                    long key = Game.Index(x, y, 0);
                    columns[key] = (Math.Min(site.MinZ, g.MineDepth.GetValueOrDefault(key)),
                        Math.Max(site.MaxZ, g.BuiltHeight.GetValueOrDefault(key)));
                }
        bool Inside(int x, int y, int z) => columns.TryGetValue(Game.Index(x, y, 0), out var c)
            && z >= c.Low && z <= c.High;
        var caught = g.Actors.Prepend(g.Player).Where(a => Inside(a.X, a.Y, a.Z)).ToArray();
        var hit = caught.Where(a => a.Alive).Select(a => Game.Index(a.X, a.Y, a.Z)).ToHashSet();
        var debris = new Dictionary<long, string>();
        g.Fields.RemoveAll(f => Inside(f.X, f.Y, f.Z));
        g.Echoes.RemoveAll(e => Inside(e.X, e.Y, e.Z));

        foreach (var site in sites)
            for (int y = site.Y - site.RadiusY; y <= site.Y + site.RadiusY; y++)
                for (int x = site.X - site.RadiusX; x <= site.X + site.RadiusX; x++)
                {
                    long column = Game.Index(x, y, 0);
                    var (low, high) = columns[column];
                    var top = g.At(x, y);
                    // Leave a broken outline in the footprint of a tower.
                    bool rubble = site.FlasiaType == FlasiaKind.Tower &&
                        (top.Terrain == Terrain.Wall || x == site.X && y == site.Y ||
                         WorldGen.Sample(g.Seed, x, y) % 7 == 0);
                    for (int z = high; z >= low; --z)
                    {
                        long k = Game.Index(x, y, z);
                        if (z != 0 && !g.Levels.ContainsKey(k)) continue;
                        string material = RemoveCeiling(g, x, y, z);
                        if (hit.Contains(k)) debris[k] = material;
                        g.FlowFront.Remove(k);
                        if (z != 0) g.Levels.Remove(k);
                    }
                    g.BuiltHeight.Remove(column);
                    g.MineDepth.Remove(column);
                    g.Surface[column] = new Tile
                    {
                        Terrain = Terrain.Ground, Biome = top.Biome, Height = top.Height,
                        TowerRubble = rubble, Seen = top.Seen
                    };
                }

        // Unclaimed caches are buried. Recover dropped items and remains even
        // when no traveller is in sight. Never delete belongings inside a chest.
        g.Ground.RemoveAll(i => ids.Contains(i.FlasiaCache) && !Preserve(i) && Inside(i.X, i.Y, i.Z));
        static bool Preserve(Item i) => i.Acquisition > 0 || i.Rarity == Rarity.Unique || i.Contents.Any(Preserve);
        foreach (var item in g.Ground)
            if (Inside(item.X, item.Y, item.Z)) item.Z = 0;
        for (int i = 0; i < g.Corpses.Count; i++)
        {
            var c = g.Corpses[i];
            if (Inside(c.X, c.Y, c.Z)) g.Corpses[i] = c with { Z = 0 };
        }
        foreach (var a in caught)
        {
            if (!a.Alive || a == g.Player && g.AwaitingHeir) { a.Z = 0; continue; }
            string material = debris.GetValueOrDefault(Game.Index(a.X, a.Y, a.Z), "granite");
            Sim.CollapseHit(g, a, MaterialDefinitions.All[material], 0, natural: true);
        }

        g.Tracks.RemoveAll(t => Inside(t.X, t.Y, t.Z) || Inside(t.Landing.X, t.Landing.Y, t.Landing.Z));
        foreach (var a in g.Actors)
        {
            if (ids.Contains(a.SiteId))
            {
                a.SiteId = 0;
                (a.HomeX, a.HomeY, a.HomeZ) = (a.X, a.Y, a.Z);
            }
            if (a.Pursuit is { } look && Inside(look.X, look.Y, look.Z)) a.Pursuit = null;
        }
        g.PositionsChanged = true;
    }
}
