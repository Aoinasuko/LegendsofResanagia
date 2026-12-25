namespace Resanagia;

internal static class TechnologyChecks
{
    public static void Run()
    {
        static void Check(bool ok, string text)
        {
            if (!ok) throw new InvalidOperationException("技術 / " + text);
        }
        var g = new Game { Seed = 20261224 };
        WorldGen.Generate(g);
        Society.Generate(g);
        Check(g.Discoveries.Any(d => d.Stage >= 2 && d.Product.Kind == Kind.Potion) &&
            g.Discoveries.Any(d => d.Stage >= 2 && d.Product.Kind == Kind.Armor), "世代を超えた改良");
        Check(g.Discoveries.Any(d => d.Learned.Count > 1), "伝播");
        foreach (var d in g.Discoveries)
        {
            var parent = Technology.Parent(g, d);
            var product = d.Product;
            var site = g.Site(d.SiteId)!;
            Check(parent.Year < product.Year && parent.Power < product.Power &&
                d.NationId == site.OwnerIn(product.Year) && parent.BaseId == product.BaseId, "開発年と由来");
            if (product.Kind == Kind.Armor) Check(product.Weight < parent.Weight, "軽量化");
            if (d.Stage > 1)
                Check(g.Discoveries.Single(prev => prev.Product == parent).Learned[d.SiteId] <= product.Year, "習得年");
            Check(g.History.Any(e => e.Year == product.Year && e.SiteId == site.Id && e.Text.Contains(product.Name)), "史料");
        }
        var goods = g.Actors.Where(Markets.Fixed).SelectMany(a => Markets.Stock(g, a)
            .Where(i => i.DiscoveryId != 0).Select(i => (a.SiteId, item: i))).ToList();
        Check(goods.Any(t => t.item.Kind == Kind.Potion) && goods.Any(t => t.item.Kind == Kind.Armor), "店頭");
        foreach (var good in goods)
        {
            var source = g.Discoveries.Single(d => d.Product.Id == good.item.DiscoveryId);
            Check(source.Learned.ContainsKey(good.SiteId) && good.item.Id != source.Product.Id &&
                source.Learned.Count < g.Sites.Count(s => s.IsTown), "地域ごとの流通");
        }
        int count = g.Discoveries.Count;
        var home = g.Sites[0];
        g.Player.Y = home.Y;
        g.Player.X = home.X - Enumerable.Range(45, 700).First(d => WorldGen.CanFound(g, home.X - d, home.Y));
        var recruit = g.Actors.First(a => a.Role == Role.Recruit);
        recruit.Companion = true;
        Check(WorldGen.Found(g, recruit), "開拓");
        var village = g.Site(recruit.SiteId)!;
        WorldGen.AdvanceYear(g);
        Check(g.Discoveries.Count == count + 1 && g.Discoveries[^1].Product.Year == 502, "旅立ち後の技術");
        var first = g.Discoveries[^1];
        Check(first.SiteId == village.Id && g.Actors.Any(a => a.SiteId == village.Id &&
            Markets.Stock(g, a).Any(i => i.DiscoveryId == first.Product.Id)), "開拓した村の発明と入荷");
    }
}
