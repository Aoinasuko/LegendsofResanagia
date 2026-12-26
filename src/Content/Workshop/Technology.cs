namespace Resanagia;

public record Government(int Year, int NationId);

public partial class Site
{
    public List<Government> Governments = [];
    public int OwnerIn(int year) => Governments.LastOrDefault(r => r.Year <= year)?.NationId ?? NationId;
}

public sealed class Discovery
{
    public int SiteId, NationId, ParentId, Stage;
    public Item Product = new();
    public Dictionary<int, int> Learned = []; // settlement -> first year of local production
}

public partial class Item
{
    public int DiscoveryId;
}

public partial class Game
{
    public List<Discovery> Discoveries = [];
}

internal static class Technology
{
    static bool Active(Site s, int year) => s.Governments.Count > 0 && s.Founded <= year && (s.Ruined == 0 || s.Ruined > year);
    static long Distance(Site a, Site b) => Math.Abs(a.X - b.X) + Math.Abs(a.Y - b.Y);

    public static Item Parent(Game g, Discovery d) => g.Catalog.FirstOrDefault(i => i.Id == d.ParentId) ??
        g.Discoveries.First(x => x.Product.Id == d.ParentId).Product;

    // Replay dated ownership changes against the recipes that existed each year.
    public static void Generate(Game g)
    {
        for (int year = 1; year < g.Year; year++) Research(g, year);
    }

    public static void Advance(Game g)
    {
        if (g.Catalog.Count == 0) return;
        Research(g, g.Year);
        foreach (var town in g.Sites.Where(s => s.IsTown)) Stock(g, town);
    }

    static void Research(Game g, int year)
    {
        var rng = new Random(unchecked(g.Seed * 34123 + year * 757));
        foreach (var d in g.Discoveries)
        {
            int age = year - d.Product.Year;
            if (age is not (4 or 12 or 24)) continue;
            var source = g.Site(d.SiteId)!;
            bool foreign = age == 24;
            var next = g.Sites.Where(s => Active(s, year) && !d.Learned.ContainsKey(s.Id) &&
                (s.OwnerIn(year) != d.NationId) == foreign)
                .OrderBy(s => Distance(source, s)).FirstOrDefault();
            if (next == null || !d.Learned.Keys.Any(id => Active(g.Site(id)!, year))) continue;
            if (foreign && (rng.Next(3) != 0 || Distance(source, next) > 15000)) continue;
            d.Learned.Add(next.Id, year);
            g.History.Add(new(year, HistoryStories.Compose(g, year, "Learn", next.Name, source.Name, d.Product.Label), next.Id));
        }

        if (year % (year <= g.HistoryYears ? 6 : 2) != 0) return;
        var towns = g.Sites.Where(s => Active(s, year)).ToArray();
        if (towns.Length == 0) return;
        // The first research season after founding lets a new village develop a local specialty.
        var town = towns.FirstOrDefault(s => s.PlayerFounded && !g.Discoveries.Any(d => d.SiteId == s.Id))
            ?? towns[rng.Next(towns.Length)];
        int nationId = town.OwnerIn(year);
        var nation = g.Nations.Single(n => n.Id == nationId);
        bool drug = g.Discoveries.Count % 2 == 0;
        Kind kind = drug ? Kind.Potion : Kind.Armor;
        var previous = g.Discoveries.Where(d => d.Product.Kind == kind && d.Learned.ContainsKey(town.Id))
            .MaxBy(d => d.Stage);
        var basis = g.Catalog.Where(i => i.Year < year && i.Kind == kind &&
            (drug ? i.Effect is "治癒" or "魔力" or "解毒" || i.Formula is { Offensive: false } : Gear.Slot(i) == WearSlot.Body) &&
            i.Rarity <= Rarity.Rare).ToArray();
        if (basis.Length == 0) return;
        Item parent = previous?.Product ?? basis[rng.Next(basis.Length)];
        int stage = (previous?.Stage ?? 0) + 1;
        var item = parent.MakeCopy(g, true);
        item.DiscoveryId = item.Id;
        item.Year = year;
        item.Power += drug ? rng.Next(2, 5) : 1;
        if (!drug) item.Weight = Math.Max(1, (int)(item.Weight * 0.92));
        item.Price = Math.Min(20000, item.Price + (drug ? 3 : 7));
        string technique = Loc.T(drug ? rng.Next(2) == 0 ? "Research.Cold" : "Research.Double" :
            rng.Next(2) == 0 ? "Research.Layer" : "Research.Weight");
        var def = ItemDefinitions.All[item.BaseId];
        string basisName = drug ? item.Formula?.Name ?? Loc.Label(def.Name) : def.FullName(MaterialDefinitions.All[item.MaterialId], 0);
        item.Name = ItemNames.Named(g, item, Loc.T("Research.Model", basisName, stage));
        item.Recipe = Loc.T("Research.Recipe", town.Name, parent.Label, technique);
        item.Appearance = Loc.T("Research.Seal", town.Name, drug ? Loc.T("Research.Bottle") : Loc.Label(def.Name));
        var discovery = new Discovery
        {
            Product = item,
            ParentId = parent.Id,
            Stage = stage,
            SiteId = town.Id,
            NationId = nationId,
            Learned = { [town.Id] = year }
        };
        g.Discoveries.Add(discovery);
        string benefit = drug ? Loc.T("Research.Dose", Loc.Label(item.Effect), parent.Power, item.Power) :
            Loc.T("Research.Defense", parent.Weight - item.Weight);
        item.WorkshopName = town.Name;
        item.WorkshopStory = FaithOrigins.Append(g, item,
            HistoryStories.Compose(g, year, "Discover", nation.Name, town.Name, item.Label, benefit));
        g.History.Add(new(year, item.WorkshopStory, town.Id));
        Society.ResearchRelic(g, nation, town, discovery);
    }

    // Keep regional designs out of the global treasure and workshop pools.
    public static void Stock(Game g, Site town)
    {
        if (g.Discoveries.Count == 0) return;
        var merchants = g.Actors.Where(a => a.Alive && a.SiteId == town.Id && a.Role == Role.Merchant && a.CaravanId == 0).ToList();
        var market = merchants.Find(m => m.Facility == Facility.Market);
        var smith = merchants.Find(m => m.Facility == Facility.Smith) ?? market;
        foreach (var group in g.Discoveries.Where(d => d.Learned.ContainsKey(town.Id)).GroupBy(d => d.Product.Effect))
        {
            var best = group.MaxBy(d => (d.Product.Power, -d.Product.Weight, d.Product.Year))!.Product;
            var vendor = best.Kind == Kind.Armor ? smith : market;
            if (vendor == null || Markets.Stock(g, vendor).Any(i => i.DiscoveryId == best.Id)) continue;
            var item = best.MakeCopy(g, true);
            Gear.Enchant(g, item);
            ItemLevels.Merchandise(vendor, item);
            Markets.Display(g, vendor, item);
        }
    }

    public static string Summary(Game g, int id, bool nation)
    {
        var known = g.Discoveries.Where(d => nation ? d.NationId == id : d.Learned.ContainsKey(id)).ToList();
        int level(Kind kind) => known.Where(d => d.Product.Kind == kind).Select(d => d.Stage).DefaultIfEmpty().Max();
        return (nation ? Loc.T("Text.Technology.Summary.01") : Loc.T("Text.Technology.Summary.02")) + Loc.T("Text.Technology.Summary.03", known.Count, level(Kind.Potion), level(Kind.Armor));
    }
}
