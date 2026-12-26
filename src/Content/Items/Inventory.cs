using System.Text.Json.Serialization;

namespace Resanagia;

public partial class Actor
{
    // This counter is independent of world item IDs (creation order) and turns
    // (several things can be received during a single action).
    [JsonInclude, JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    internal long LastAcquisition;

    internal void RecordAcquisition(Item item)
    {
        if (item.Acquisition > 0 && item.Acquirer == Id) return;
        item.Acquirer = Id;
        item.Acquisition = ++LastAcquisition;
    }

    // Call only after checking payment, capacity and ownership as appropriate.
    // Mods can use this in place of Bag.Add for items granted to the traveler.
    public void ReceiveItem(Item item)
    {
        if (Role == Role.Player) RecordAcquisition(item);
        Bag.Add(item);
    }
}

public partial class Item
{
    [JsonInclude, JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    internal int Acquirer;
    [JsonInclude, JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    internal long Acquisition;
    // In grams. A coin weighs 1 mg. Round a whole pile up only once.
    public int Weight { get => Kind == Kind.Gold ? (int)((Coins + 999L) / 1000) : field; set; }
    public int Coins;
    public bool Waterproof;
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool Oiled;
    public int BuilderId;
    public bool Shared;
    public List<Item> Contents = [];
    public string WonderId = "";
    public int WonderCharge;
}

internal static class Inventory
{
    public static long AcquisitionOrder(Item item, Actor? traveler = null) =>
        traveler == null || item.Acquirer == traveler.Id ? item.Acquisition : 0;
    public static int Limit => Difficulty.Slots;
    public static string Full => Loc.T("Text.Inventory.Full.01", Limit);

    // Individual equipment, containers and relics have independent state.
    // Identification or spoilage may change the visible label, never the number
    // of slots needed for a batch of the same recipe.
    static (Kind, string, string, Item?) StackKey(Item i)
    {
        if (Journals.IsPage(i) || i.Kind is Kind.Weapon or Kind.Armor or Kind.Container or Kind.Sign or Kind.Cage or Kind.Wand or Kind.Gold ||
            i.Rarity == Rarity.Unique)
            return (i.Kind, "", "", i);
        if (i.Kind == Kind.Arrow) return (i.Kind, i.MaterialId, i.Coating + i.CoatPower, null);
        if (i.Kind == Kind.Manual) return (i.Kind, i.BaseId, i.ArtId.ToString(), null);
        return (i.Kind, i.BaseId.Length == 0 ? i.Name : i.BaseId, i.Recipe, null);
    }

    public static int Count(IEnumerable<Item> items) =>
        items.Where(i => i.Kind is not (Kind.Blood or Kind.Gold)).Select(StackKey).Distinct().Count();

    public static IEnumerable<(Item Item, int Count)> Stacks(IEnumerable<Item> items) =>
        items.GroupBy(i => (StackKey(i), i.Identified, i.Label, i.Identified ? i.Level : 0, i.Power, i.Rarity, i.Identity, i.ShopId, i.Stolen, Freshness.Stage(i),
            Uses: i.Kind == Kind.Book ? (i.ReadsLeft, i.MaxReads) :
                i.Kind == Kind.Tool && ItemDefinitions.Behavior(i) is Item_Expedition { Wear: > 0 } ? (i.Durability, 100) : default))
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
    public static IEnumerable<Item> Exposed(Actor actor, bool water, Game? contact = null)
    {
        foreach (var item in actor.Bag)
        {
            if (Markets.Unpaid(item) || water && ItemGuard.RepelsWater(contact, actor, item)) continue;
            if (item.Kind != Kind.Container)
            {
                if (item.Rarity != Rarity.Unique) yield return item;
                continue;
            }
            foreach (var inner in item.Contents)
                if (inner.Rarity != Rarity.Unique && (!water || !ItemGuard.RepelsWater(contact, actor, inner))) yield return inner;
        }
    }

    public static bool Destroy(Actor actor, Item item, Game? g = null)
    {
        if (item.Kind == Kind.Container || Markets.Unpaid(item)) return false;
        var bag = actor.Bag.Contains(item) ? actor.Bag : actor.Bag.Find(box => box.Contents.Contains(item))?.Contents;
        return bag != null && !ItemGuard.Blocks(g, actor, item) && bag.Remove(item);
    }

    public static bool Accessible(Game g, Item box) =>
        box.Kind == Kind.Container && !Markets.Unpaid(box) &&
        (g.Player.Bag.Contains(box) || Society.CanReachGround(g, box.X, box.Y, box.Z) && g.Ground.Contains(box));
}

public static partial class Society
{
    public static int StackCount(Actor a) => Inventory.Count(a.Bag);

    public static bool CanCarry(Actor a, IEnumerable<Item> incoming, IEnumerable<Item>? outgoing = null) =>
        Inventory.Count((outgoing == null ? a.Bag.AsEnumerable() : a.Bag.Except(outgoing)).Concat(incoming)) <= Inventory.Limit;

    public static int LoadGrams(Actor a) =>
        (int)Math.Min(int.MaxValue, a.Bag.Concat(Equipped(a)).Sum(i => (long)Inventory.Mass(i)));

    public static bool StoreIn(Game g, Item box, Item item, int? coins = null)
    {
        if (!Inventory.Accessible(g, box) || !g.Player.Bag.Contains(item)) return false;
        if (box.Trap != null) return Traps.Open(g, box);
        if (Markets.Unpaid(item)) return Fail(g, Loc.T("Log.Inventory.StoreIn.01"));
        if (item.Kind is Kind.Container or Kind.Blood)
            return Fail(g, Loc.T("Log.Inventory.StoreIn.02"));
        var merge = item.Kind == Kind.Gold ? Coinage.Matching(box.Contents, item) : null;
        if (merge == null && box.Contents.Count >= box.Power) return Fail(g, Loc.T("Log.Inventory.StoreIn.03", box.Label));
        string label = item.Label;
        if (item.Kind == Kind.Gold)
        {
            int amount = coins ?? item.Coins;
            if (!Coinage.Move(g, g.Player.Bag, box.Contents, item, amount, merge)) return false;
            label = Loc.T("Gold.Amount", amount);
        }
        else
        {
            g.Player.Bag.Remove(item);
            box.Contents.Add(item);
        }
        ItemKnowledge.Learn(g, box);
        SocialHistory.Bless(g, box, SocialHistory.Trigger.Store);
        g.Log(Loc.T("Log.Inventory.StoreIn.04", label, box.Label));
        return true;
    }

    public static bool TakeOut(Game g, Item box, Item item, int? coins = null)
    {
        if (!Inventory.Accessible(g, box) || !box.Contents.Contains(item)) return false;
        if (box.Trap != null) return Traps.Open(g, box);
        if (!CanCarry(g.Player, [item])) return Fail(g, Inventory.Full);
        string label = item.Label;
        if (item.Kind == Kind.Gold)
        {
            int amount = coins ?? item.Coins;
            if (!Coinage.Move(g, box.Contents, g.Player.Bag, item, amount, Coinage.Matching(g.Player.Bag, item))) return false;
            label = Loc.T("Gold.Amount", amount);
        }
        else
        {
            box.Contents.Remove(item);
            g.Player.ReceiveItem(item);
        }
        ItemKnowledge.Learn(g, box);
        ItemKnowledge.Track(g, item);
        if (item.Rarity == Rarity.Unique) Archive(g, item);
        g.Log(Loc.T("Log.Inventory.TakeOut.01", box.Label, label));
        return true;
    }
}
