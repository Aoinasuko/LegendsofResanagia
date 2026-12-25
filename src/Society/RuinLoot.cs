namespace Resanagia;

public partial class Site
{
    // World generation only. The workshops are replayed after the last
    // historical year, by which time a ruin no longer has facility tiles.
    internal (int X, int Y, Facility Use)[]? Remnants;
}

internal static partial class Markets
{
    public static void Ruin(Game g, Site site)
    {
        var rng = ModApi.RandomFor(g, "Ruin.Stock", site.Id, g.Year);
        int keep = rng.Next(StructureCatalog.MinRemnants, StructureCatalog.MaxRemnants + 1);
        if (!g.MarketsReady)
        {
            var rooms = g.Cells(site, 0).Where(c => c.Tile.Terrain == Terrain.Floor &&
                c.Tile.Facility is Facility.Smith or Facility.Magic or Facility.Market or Facility.Tavern or Facility.Home &&
                c.Tile.Pillar == null && Heritage.At(g, c.X, c.Y, 0) == null)
                .Select(c => (c.X, c.Y, Use: c.Tile.Facility)).ToArray();
            rng.Shuffle(rooms);
            // Keep at least one former shop, then prefer different buildings.
            site.Remnants = rooms.Where(c => c.Use != Facility.Home).Take(1)
                .Concat(rooms.DistinctBy(c => c.Use)).Concat(rooms).Distinct().Take(keep).ToArray();
            return;
        }

        // After play starts the stock actually exists. Thin only the unclaimed
        // merchandise, never a player's cache or a one-of-a-kind artifact.
        foreach (var merchant in g.Actors.Where(a => a.SiteId == site.Id && a.Shop != null))
            Close(g, merchant, true);
        var stock = g.Ground.Where(i => i.ShopMade && !Unpaid(i) && i.Z == 0 && g.At(i.X, i.Y).SiteId == site.Id).ToArray();
        foreach (var item in stock) item.ShopMade = false;
        var ordinary = stock.Where(i => i.Rarity != Rarity.Unique && i.BuilderId == 0 && i.Contents.Count == 0 &&
            i.Inscription.Length == 0 && i.Entries is not { Count: > 0 }).ToArray();
        if (ordinary.Length <= keep) return;
        rng.Shuffle(ordinary);
        var lost = ordinary.Skip(keep).ToHashSet();
        g.Ground.RemoveAll(lost.Contains);
    }

    public static void ScatterRemnants(Game g, Site site)
    {
        if (site.Remnants is not { } rooms) return;
        site.Remnants = null;
        var rng = ModApi.RandomFor(g, "Ruin.Goods", site.Id, site.Ruined);
        foreach (var (x, y, use) in rooms)
        {
            var item = OldStock(g, site, use, rng);
            ItemLevels.Apply(item, site.BoundLevel(ItemLevels.Floor(site.Difficulty) + (int)item.Rarity * 4));
            (item.X, item.Y, item.Z) = (x, y, 0);
            g.Ground.Add(item);
        }
    }

    static Item OldStock(Game g, Site site, Facility use, Random rng)
    {
        // Recover a regional model only where it had already gone on sale.
        var local = g.Discoveries.Where(d => d.Learned.TryGetValue(site.Id, out int learned) && learned <= site.Ruined &&
            (use == Facility.Smith && d.Product.Kind == Kind.Armor ||
             use == Facility.Market && d.Product.Kind == Kind.Potion)).Select(d => d.Product).ToArray();
        var patterns = g.Catalog.Where(i => i.Year <= site.Ruined && i.Rarity <= Rarity.Epic && (use switch
        {
            Facility.Smith => i.Kind is Kind.Weapon or Kind.Armor,
            Facility.Magic => i.Kind is Kind.Book or Kind.Scroll,
            Facility.Market => i.Kind == Kind.Potion && (i.Effect is "治癒" or "解毒" || i.Formula is { Spell: false }),
            Facility.Tavern => i.Kind == Kind.Potion,
            _ => false
        })).ToArray();
        if (local.Length > 0 && rng.Next(2) == 0) patterns = local;
        if (patterns.Length > 0)
        {
            var copy = patterns[rng.Next(patterns.Length)].MakeCopy(g, rng.Next(100) >= StockRules.Unknown);
            Gear.Enchant(g, copy);
            return copy;
        }

        // Household supplies also predate the first workshop recipes.
        var goods = ItemDefinitions.Tributes;
        var supply = ItemDefinitions.Supply(g, rng.Next(3) == 0 ? "torch" : goods[rng.Next(goods.Length)].Id);
        supply.Year = site.Ruined;
        return supply;
    }
}
