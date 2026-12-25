namespace Resanagia;

public abstract class Stock_Behavior : DefinitionBehavior
{
    public virtual int Quantity(Game game, Actor merchant, string itemId, int count) => count;
}

internal static class StockRules
{
    sealed record Entry(string Id, Facility[] Shops, string Item, string? Material, Rarity Grade, int Count, int Chance,
        SiteKind? Town, string? Polity, int MinYear, int MinLevel, Kind? Tech, int Stage, Stock_Behavior? Handler);
    static readonly List<Entry> entries = [];
    static int minDays, maxDays;
    public static int Unknown { get; private set; }
    public static int Interval(Random rng, Actor merchant) =>
        Math.Clamp(rng.Next(minDays, maxDays + 1) + Personality.Change(merchant, TraitEffect.Restock), minDays, maxDays);

    internal static void Load()
    {
        var root = XmlData.Root("ShopStocks.xml", "ShopStocks");
        root.Only("minDays", "maxDays", "unknown");
        minDays = root.Number("minDays", 1, 365);
        maxDays = root.Number("maxDays", minDays, 365);
        Unknown = root.Number("unknown", 0, 100);
        entries.Clear();
        foreach (var e in root.Elements())
        {
            e.Only("id", "shops", "item", "material", "count", "chance", "class", "town", "polity", "minYear",
                "minLevel", "tech", "stage", "rarity");
            string id = e.Required("id"), item = e.Required("item");
            string? material = (string?)e.Attribute("material");
            var tech = e.Optional<Kind>("tech");
            var grade = e.Optional<Rarity>("rarity") ?? Rarity.Common;
            if (grade == Rarity.Unique) throw e.Error("唯一品は入荷で複製できません。");
            if (tech is not (null or Kind.Potion or Kind.Armor) || tech == null && e.Attribute("stage") != null)
                throw e.Error("商品に必要な技術は Potion または Armor です。");
            if (e.Name != "Stock" || e.HasElements || entries.Any(r => r.Id == id) ||
                !ItemDefinitions.All.TryGetValue(item, out var def) || def.Kind == Kind.Blood ||
                material != null && !def.Materials.Any(m => m.Id == material))
                throw e.Error($"商品 {id} の品目・材質・重複を確認してください。");
            var shops = e.Required("shops").Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(s =>
                Enum.TryParse<Facility>(s, out var f) && f.ToString() == s && Enum.IsDefined(f) && f != Facility.None
                    ? f : throw e.Error($"施設 {s} が不明です。")).ToArray();
            entries.Add(new(id, shops, item, material, grade, e.Number("count", 1, 99), e.Number("chance", 0, 100),
                e.Optional<SiteKind>("town"), e.IfPresent("polity"), e.IntOr("minYear", 0, 0, 1000000),
                e.IntOr("minLevel", 0, 0, ItemLevels.MaxLevel), tech, e.IntOr("stage", 1, 1, 10000),
                ModHooks.Bind<Stock_Behavior>(e)));
        }
    }

    internal static void Stock(Game g, Actor merchant, int day)
    {
        foreach (var r in entries)
        {
            if (!r.Shops.Contains(merchant.Facility) || merchant.Level < r.MinLevel || g.Year < r.MinYear ||
                r.Town != null && g.Site(merchant.SiteId)?.Kind != r.Town ||
                r.Tech != null && !g.Discoveries.Any(d => d.Product.Kind == r.Tech && d.Stage >= r.Stage &&
                    d.Learned.TryGetValue(merchant.SiteId, out int year) && year <= g.Year) ||
                r.Polity != null && r.Polity != SocietyExtensions.Polity(g, g.Site(merchant.SiteId)) || r.Chance < 100 &&
                ModApi.RandomFor(g, "Stock." + r.Id, merchant.Id, day).Next(100) >= r.Chance) continue;
            int n = r.Count;
            if (r.Handler is { } handler && ModHooks.Enabled(handler))
            {
                try { n = Math.Clamp(handler.Quantity(g, merchant, r.Item, n), 0, 99); }
                catch (Exception ex) { ModHooks.Failed(g, handler, ex); }
            }
            for (int i = 0; i < n; i++)
            {
                var product = ModApi.CreateItem(g, r.Item, r.Material);
                if (r.Grade != Rarity.Common)
                {
                    product.Rarity = r.Grade;
                    product.Price *= 1 << (int)r.Grade;
                }
                merchant.Bag.Add(product);
            }
        }
    }
}
