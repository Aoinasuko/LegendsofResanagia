namespace Resanagia;

public partial class Item
{
    // Power retains the rolls for material, level and history. A lost charge
    // immediately changes performance without rewriting the original item.
    public int Enhancement { get; set => field = Math.Clamp(value, 0, Resanagia.Enhancement.Max); }
    public int EffectivePower => Power + Enhancement;
}

internal static class Enhancement
{
    public const int Max = 10;

    internal static bool CanEnhance(Item item) =>
        item.Kind is Kind.Weapon or Kind.Armor or Kind.Potion or Kind.Wand or Kind.Tool or Kind.Torch &&
        item.Enhancement < Max && !Markets.Unpaid(item);

    internal static bool Apply(Game g, Actor actor, Item item)
    {
        if (!CanEnhance(item) || !actor.Bag.Contains(item) && !Society.Equipped(actor).Contains(item)) return false;
        item.Enhancement++;
        if (item.Kind is Kind.Weapon or Kind.Armor) Stats.Refresh(actor);
        if (actor == g.Player) g.Log(Loc.T("Temper.Success", item.Label));
        return true;
    }

    internal static string Details(Item item)
    {
        if (item.Rarity == Rarity.Unique && item.Kind is Kind.Weapon or Kind.Armor)
            return Loc.T("Temper.Unbreakable");
        return item.Enhancement > 0 && item.Rarity != Rarity.Unique
            ? Loc.T("Temper.Guard", item.Enhancement) : "";
    }
}
