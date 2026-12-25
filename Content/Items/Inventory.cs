namespace Resanagia;

public partial class Item
{
    public int Weight; // grams, including the material multiplier at manufacture
    public bool Waterproof;
    public int BuilderId;
    public bool Shared;
    public List<Item> Contents = [];
    public string WonderId = "";
    public int WonderCharge;
}

internal static class Inventory
{
    public static int Limit => Difficulty.Slots;
    public static string Full => Loc.T("Text.Inventory.Full.01", Limit);

    // Individual equipment, containers and relics have independent state.
    // Identification or spoilage may change the visible label, never the number
    // of slots needed for a batch of the same recipe.
    static (Kind, string, string, Item?) StackKey(Item i)
    {
        if (i.Kind is Kind.Weapon or Kind.Armor or Kind.Container or Kind.Sign or Kind.Cage or Kind.Wand || i.Rarity == Rarity.Unique)
            return (i.Kind, "", "", i);
        if (i.Kind == Kind.Arrow) return (i.Kind, i.MaterialId, i.Coating + i.CoatPower, null);
        return (i.Kind, i.BaseId.Length == 0 ? i.Name : i.BaseId, i.Recipe, null);
    }

    public static int Count(IEnumerable<Item> items) =>
        items.Where(i => i.Kind != Kind.Blood).Select(StackKey).Distinct().Count();

    public static IEnumerable<(Item Item, int Count)> Stacks(IEnumerable<Item> items) =>
        items.GroupBy(i => (StackKey(i), i.Identified, i.Label, i.Identified ? i.Level : 0, i.Power, i.Rarity, i.Effect, i.ShopId, i.Stolen,
            Reads: i.Kind == Kind.Book ? (i.ReadsLeft, i.MaxReads) : default))
            .Select(group => (group.First(), group.Count()));

    public static string Kg(int grams) => $"{grams / 1000.0:0.###} kg";

    public static int Mass(Item item)
    {
        long mass = item.Weight;
        foreach (var child in item.Contents)
            mass += ((long)child.Weight * Wonders.WeightPercent(item, child) + 99) / 100;
        return (int)Math.Min(int.MaxValue, mass);
    }

    // No nested containers. A closed waterproof container specifically blocks
    // water damage. The material checks still apply to exposed contents.
    public static IEnumerable<Item> Exposed(Actor actor, bool water)
    {
        foreach (var item in actor.Bag)
        {
            if (Markets.Unpaid(item)) continue;
            if (item.Kind != Kind.Container)
            {
                if (item.Rarity != Rarity.Unique) yield return item;
                continue;
            }
            if (water && item.Waterproof) continue;
            foreach (var inner in item.Contents)
                if (inner.Rarity != Rarity.Unique) yield return inner;
        }
    }

    public static bool Destroy(Actor actor, Item item)
    {
        if (item.Rarity == Rarity.Unique || item.Kind == Kind.Container || Markets.Unpaid(item)) return false;
        return actor.Bag.Remove(item) || actor.Bag.Any(box => box.Contents.Remove(item));
    }

    public static bool Accessible(Game g, Item box) =>
        box.Kind == Kind.Container && !Markets.Unpaid(box) &&
        (g.Player.Bag.Contains(box) || g.Player.Distance(box.X, box.Y, box.Z) == 0 && g.Ground.Contains(box));
}

public static partial class Society
{
    public static int StackCount(Actor a) => Inventory.Count(a.Bag);

    public static bool CanCarry(Actor a, IEnumerable<Item> incoming, IEnumerable<Item>? outgoing = null) =>
        Inventory.Count((outgoing == null ? a.Bag.AsEnumerable() : a.Bag.Except(outgoing)).Concat(incoming)) <= Inventory.Limit;

    public static int LoadGrams(Actor a) =>
        (int)Math.Min(int.MaxValue, a.Bag.Concat(Equipped(a)).Sum(i => (long)Inventory.Mass(i)));

    public static bool StoreIn(Game g, Item box, Item item)
    {
        if (!Inventory.Accessible(g, box) || !g.Player.Bag.Contains(item)) return false;
        if (box.Trap != null) return Traps.Open(g, box);
        if (Markets.Unpaid(item)) return Fail(g, Loc.T("Log.Inventory.StoreIn.01"));
        if (item.Kind is Kind.Container or Kind.Blood)
            return Fail(g, Loc.T("Log.Inventory.StoreIn.02"));
        if (box.Contents.Count >= box.Power) return Fail(g, Loc.T("Log.Inventory.StoreIn.03", box.Label));
        g.Player.Bag.Remove(item);
        box.Contents.Add(item);
        ItemKnowledge.Learn(g, box);
        SocialHistory.Bless(g, box, SocialHistory.Trigger.Store);
        g.Log(Loc.T("Log.Inventory.StoreIn.04", item.Label, box.Label));
        return true;
    }

    public static bool TakeOut(Game g, Item box, Item item)
    {
        if (!Inventory.Accessible(g, box) || !box.Contents.Contains(item)) return false;
        if (box.Trap != null) return Traps.Open(g, box);
        if (!CanCarry(g.Player, [item])) return Fail(g, Inventory.Full);
        box.Contents.Remove(item);
        ItemKnowledge.Learn(g, box);
        ItemKnowledge.Track(g, item);
        g.Player.Bag.Add(item);
        if (item.Rarity == Rarity.Unique) Archive(g, item);
        g.Log(Loc.T("Log.Inventory.TakeOut.01", box.Label, item.Label));
        return true;
    }
}
