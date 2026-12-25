namespace Resanagia;

public abstract class Demand_Behavior : DefinitionBehavior
{
    public virtual int Adjust(Game game, Site town, Actor trader, Actor shop, Item item, int score) => score;
}

internal static class TradeRules
{
    internal sealed record Rule(string Id, Kind? Kind, string? Item, SiteKind? Town, string? Polity, Facility? Shop,
        int Priority, Demand_Behavior? Handler)
    {
        internal bool Matches(Game g, Site town, Item i) => (Item == null || Item == i.BaseId) &&
            (Kind == null || Kind == i.Kind) && (Town == null || Town == town.Kind) &&
            (Polity == null || Polity == SocietyExtensions.Polity(g, town));
    }

    internal static int MinCaravans, Caravans, Purchases, PerShop, Sales, DiscoveryBonus;
    internal static readonly List<Rule> Rules = [];

    internal static void Load()
    {
        var root = XmlData.Root("Trade.xml", "Trade");
        root.Only("minCaravans", "caravans", "purchases", "perShop", "sales", "discoveryBonus");
        Caravans = root.Number("caravans", 0, 100);
        MinCaravans = root.IntOr("minCaravans", Caravans, 0, Caravans);
        Purchases = root.Number("purchases", 0, 100);
        PerShop = root.Number("perShop", 0, 100);
        Sales = root.Number("sales", 0, 100);
        DiscoveryBonus = root.Number("discoveryBonus", 0, 10000);
        Rules.Clear();
        foreach (var e in root.Elements())
        {
            e.Only("id", "kind", "item", "town", "polity", "shop", "priority", "class");
            string id = e.Required("id");
            string? item = e.IfPresent("item");
            if (e.Name != "Demand" || e.HasElements || Rules.Any(r => r.Id == id) ||
                item != null && !ItemDefinitions.All.ContainsKey(item))
                throw e.Error($"需要 {id} の品目又は ID を確認してください。");
            Rules.Add(new(id, e.Optional<Kind>("kind"), item, e.Optional<SiteKind>("town"), e.IfPresent("polity"),
                e.Optional<Facility>("shop"), e.IntOr("priority", 0, -10000, 10000), ModHooks.Bind<Demand_Behavior>(e)));
        }
    }

    internal static int Priority(Game g, Site town, Actor trader, Actor merchant, Item i)
    {
        int score = i.DiscoveryId != 0 ? DiscoveryBonus : 0;
        foreach (var r in Rules)
        {
            if (!r.Matches(g, town, i)) continue;
            score = Math.Clamp(score + r.Priority, -100000, 100000);
            if (r.Handler is { } h)
                score = Math.Clamp(SocietyExtensions.Call(g, h, () => h.Adjust(g, town, trader, merchant, i, score), score), -100000, 100000);
        }
        return score;
    }

    internal static Facility Shop(Game g, Site town, Item item) =>
        Rules.FindLast(r => r.Shop != null && r.Matches(g, town, item))?.Shop ?? Facility.Market;
}
