namespace Resanagia;

public partial class Item
{
    public int ArtId;
}

internal static partial class MartialArts
{
    internal static Item Manual(Game g, MartialArt art)
    {
        var def = ItemDefinitions.All["martialManual"];
        var book = def.Create(0, def.Materials[0]);
        Inscribe(g, book, art);
        return ItemDefinitions.Materialize(g, book);
    }

    // XML supplies and DLL item factories can request a manual by base ID alone.
    internal static void Inscribe(Game g, Item book, MartialArt? art = null)
    {
        if (art == null)
        {
            var available = Published(g);
            if (available.Length == 0) throw new InvalidOperationException("技術書に記せる技能がまだ生まれていません。");
            var rng = ModApi.RandomFor(g, "MartialArts.Reprint", g.NextId, Markets.Date(g));
            art = available[rng.Next(available.Length)];
        }
        book.ArtId = art.Id;
        book.Name = art.Name;
        book.Level = art.Level;
        book.Year = art.Year;
        book.Origin = art.Origin;
        book.WorkshopName = g.Site(art.SiteId)?.Name ?? "";
        book.Price = EffectPrices.Manual(art, book.Price) * (art.Ancient ? 3 : 1) + 2 * book.Level;
        book.Rarity = art.Ancient ? Rarity.Epic : Rarity.Uncommon;
    }

    // Skill knowledge belongs to the reader. A physical copy survives for a successor.
    internal static bool Read(Game g, Item book)
    {
        if (g.Arts.Find(a => a.Id == book.ArtId) is not { } art)
        {
            g.Log(Loc.T("Manual.Unreadable"));
            return false;
        }
        if (!g.Player.LearnedArts.Add(art.Id))
        {
            g.Log(Loc.T("Manual.Known"));
            return false;
        }
        g.Log(Loc.T("Manual.Learned", art.Name));
        return true;
    }

    static Item? ShopCopy(Game g, Actor merchant, MartialArt[] available)
    {
        if (available.Length == 0) return null;
        var rng = ModApi.RandomFor(g, "MartialArts.Stock", merchant.Id, Markets.Date(g));
        return Manual(g, available[rng.Next(available.Length)]);
    }

    static MartialArt[] Published(Game g) => g.Arts.Where(a => !a.Ancient && a.Year <= g.Year).ToArray();

    // Seed the shelves after world generation to leave the IDs of townsfolk and loot intact.
    internal static void Stock(Game g)
    {
        var available = Published(g);
        foreach (var smith in g.Actors.Where(a => a.Alive && Markets.Fixed(a) && a.Facility == Facility.Smith))
        {
            if (ShopCopy(g, smith, available) is not { } book) continue;
            book.ShopMade = true;
            Markets.Display(g, smith, book);
        }
    }

    internal static void Restock(Game g, Actor merchant)
    {
        if (merchant.Facility == Facility.Smith && ShopCopy(g, merchant, Published(g)) is { } book)
            merchant.Bag.Add(book);
    }
}
