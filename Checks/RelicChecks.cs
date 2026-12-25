namespace Resanagia;

internal static class RelicChecks
{
    static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException("Relics: " + message);
    }

    static void CheckEntries(Game g, int count)
    {
        var items = g.Ground.Where(i => i.Rarity == Rarity.Unique && i.WonderId.Length == 0).ToList();
        Require(items.Count == count && items.DistinctBy(i => i.Name).Count() == count, "唯一品の個数と名前");
        HashSet<int> sites = [];
        foreach (var item in items)
        {
            var entry = g.History.Single(e => e.ItemId == item.Id);
            var site = g.Site(entry.SiteId)!;
            var report = g.Rumors.Single(r => r.ItemId == item.Id);
            Require(sites.Add(site.Id) && site.Id == g.At(item.X, item.Y, item.Z).SiteId &&
                item.Z == site.EndZ && site.EndZ != 0, "製作地と終階");
            Require(item.Year == site.Founded && item.Year == entry.Year && item.Origin.Length > 0 &&
                entry.Text.Contains(item.Origin) && !item.Origin.Contains('{') && entry.Text.Contains(item.Name), "年代記と来歴");
            Require(report.EventYear == item.Year && report.SiteId == site.Id && report.Detail.Contains(item.Origin) &&
                report.Witnesses.Count > 0 && report.Z == item.Z && report.X == item.X && report.Y == item.Y, "来歴の証言と座標");
            if (site.Project == Project.Labyrinth)
                Require(item.BaseId == "staff" && item.Origin.Contains("迷宮の主"), "迷宮主の杖");
            if (site.Project == Project.Frontier)
            {
                string country = g.Nations.Single(n => n.Id == site.NationId).Name;
                Require(item.BaseId == "sword" && item.Origin.Contains(country) && item.Origin.Contains("特注"), "開戦時の特注剣");
                if (country.EndsWith("王国")) Require(item.Origin.Contains("国王"), "王国の依頼主");
            }
            if (site.Project == Project.Memorial) Require(item.Kind == Kind.Armor, "犠牲者に捧げた防具");
        }
        Require(g.Sites.Any(s => s.Project == Project.Labyrinth && sites.Contains(s.Id)), "迷宮に唯一品がない");
    }

    public static void Run()
    {
        Game g = new() { Seed = 240118 };
        WorldGen.Generate(g);
        Society.Generate(g);
        Sim.Spawn(g);
        Society.SeedRumors(g);
        CheckEntries(g, 10);
        Site home = g.Sites[0];
        var recruit = g.Actors.First(a => a.Role == Role.Recruit);
        recruit.Companion = true;
        g.Player.X = Enumerable.Range(45, 700).Select(d => home.X - d).First(x => WorldGen.CanFound(g, x, home.Y));
        g.Player.Y = home.Y;
        Require(WorldGen.Found(g, recruit), "開拓");
        var village = g.Sites[^1];
        Require(WorldGen.War(g, village, home) && g.Sites[^1].Project == Project.Frontier, "開戦");
        CheckEntries(g, 11);
        Require(JusticeChecks.Sack(g, village) && g.Sites[^1].Project == Project.Memorial, "慰霊");
        CheckEntries(g, 12);

        string path = Path.Combine(Path.GetTempPath(), $"resanagia-relic-{Guid.NewGuid():N}.lor");
        try
        {
            var file = new Store(path);
            file.Save(g);
            CheckEntries(file.Load(), 12);
        }
        finally { File.Delete(path); File.Delete(path + ".tmp"); }
    }
}
