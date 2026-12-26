using System.Text.Json.Serialization;
using System.Xml.Linq;

namespace Resanagia;

public partial class Item
{
    // Age in the current phase follows the individual item through trades,
    // shared containers and saves. Copies made from catalog designs start at zero.
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public int ExposedHours;
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool Spoiled;
}

internal static class Freshness
{
    internal enum State { Stable, Fresh, Fading, Spoiled }
    static int corpse, flesh, harvest, material, decay;

    internal static void Load(XElement root)
    {
        corpse = root.IntOr("corpseHours", 24, 1, 8760);
        flesh = root.IntOr("fleshHours", 36, 1, 8760);
        harvest = root.IntOr("harvestHours", 72, 1, 8760);
        material = root.IntOr("materialHours", 96, 1, 8760);
        decay = root.IntOr("decayHours", 24, 1, 8760);
    }

    static int Limit(Item item)
    {
        if (item.Rarity == Rarity.Unique) return 0;
        if (item.Kind == Kind.Corpse) return item.Serving != null ? corpse : 0;
        if (item.Kind is Kind.Resource or Kind.Ingredient)
            return item.MaterialId == "raw" ? material : 0;
        if (item.Kind is not (Kind.Food or Kind.Tool)) return 0;
        if (ItemDefinitions.All.GetValueOrDefault(item.BaseId)?.FreshHours is { } hours) return hours;
        return Cooking.Food(item) switch
        {
            { Raw: true, Type: "肉" or "魚" } => flesh,
            { Raw: true } => harvest,
            _ => 0
        };
    }

    internal static State Stage(Item item)
    {
        if (item.Spoiled) return State.Spoiled;
        int limit = Limit(item);
        if (limit == 0) return State.Stable;
        return item.ExposedHours * 4 >= limit * 3 ? State.Fading : State.Fresh;
    }

    // Cutting a carcass changes its shelf life, while the fraction already
    // consumed must follow it. Never turn fading meat into a fresh portion.
    internal static void TransferAge(Item body, Item cut)
    {
        int before = Limit(body), after = Limit(cut);
        if (before > 0 && after > 0)
            cut.ExposedHours = Math.Min(after - 1, (body.ExposedHours * after + before - 1) / before);
    }

    internal static bool Cooled(Item item) => item.Kind == Kind.Container &&
        ItemDefinitions.All.GetValueOrDefault(item.BaseId)?.Preserve == true;

    internal static string Description(Item item)
    {
        if (Cooled(item)) return Loc.T(Wonders.ColdStorage(item) ? "Freshness.Aura" : "Freshness.Cooler");
        var stage = Stage(item);
        return stage == State.Stable ? "" : Loc.T("Freshness." + stage);
    }

    // The decay effect and ordinary spoilage enter the same phase. Keep the
    // original name and recipe intact for identification and inventory slots.
    internal static void Spoil(Item item, int poison)
    {
        if (item.Spoiled || item.Rarity == Rarity.Unique) return;
        item.Spoiled = true;
        item.ExposedHours = 0;
        item.Price = Math.Min(1, item.Price);
        if (item.Kind != Kind.Food) return;
        var portion = Cooking.Food(item) ?? new Portion("料理", item.Name, false, false, 0);
        item.Serving = portion with { Poison = portion.Poison + Math.Max(1, poison) };
        item.Power = Math.Max(1, item.Power / 2);
    }

    // Return true when the whole decay period has passed and the item should disappear.
    internal static bool ExpiredAfter(Item item, int hours)
    {
        int elapsed = item.ExposedHours + hours;
        if (!item.Spoiled)
        {
            int limit = Limit(item);
            if (limit == 0) return false;
            if (elapsed < limit) { item.ExposedHours = elapsed; return false; }
            Spoil(item, 6);
            elapsed -= limit;
        }
        if (elapsed >= decay) return true;
        item.ExposedHours = elapsed;
        return false;
    }

    // Only physical goods age. Catalog, museum and technology samples are
    // templates. During succession, eggs still in the world age in Eggs.Day
    // so they get a chance to hatch before the end of the two-year skip.
    internal static void Advance(Game g, int hours)
    {
        if (hours <= 0) return;
        int rotten = 0, lost = 0;
        void Age(List<Item> items, bool carried = false, bool skipEggs = false)
        {
            for (int n = items.Count - 1; n >= 0; --n)
            {
                var item = items[n];
                if (item.Contents.Count > 0 && !Cooled(item)) Age(item.Contents, carried, skipEggs);
                if (skipEggs && item.Egg != null) continue;
                bool spoiled = item.Spoiled;
                if (ExpiredAfter(item, hours))
                {
                    items.RemoveAt(n);
                    if (carried) lost++;
                }
                else if (carried && !spoiled && item.Spoiled) rotten++;
            }
        }
        void Pack(Actor a)
        {
            if (a.Bag.Count == 0 || a.Bag.Exists(i => i.Identified && !Markets.Unpaid(i) && Wonders.ColdStorage(i))) return;
            Age(a.Bag, a == g.Player);
        }
        Pack(g.Player);
        Age(g.Ground, skipEggs: g.AwaitingHeir);
        foreach (var a in g.Actors) Pack(a);
        foreach (var branch in g.Branches)
        {
            Age(branch.Goods);
            foreach (var a in branch.People) Pack(a);
        }
        foreach (var camp in g.Camps) Age(camp.Spoils);
        if (rotten != 0) g.Log(Loc.T("Freshness.RotLog", rotten));
        if (lost != 0) g.Log(Loc.T("Freshness.LostLog", lost));
    }
}
