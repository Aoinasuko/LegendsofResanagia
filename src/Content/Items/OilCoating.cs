namespace Resanagia;

internal static class OilCoating
{
    internal static bool CanProtect(Item item) =>
        item.Kind is Kind.Container or Kind.Weapon or Kind.Armor &&
        !item.Oiled && !item.Waterproof && !Markets.Unpaid(item);

    internal static bool Apply(Game g, Item oil, Item target)
    {
        var p = g.Player;
        if (!Item_Expedition.LampOil(oil) || !CanProtect(target) ||
            !p.Bag.Contains(target) && !Gear.Equipped(p).Contains(target) ||
            !p.Bag.Remove(oil)) return false;

        target.Oiled = true;
        target.Stolen |= oil.Stolen;
        ItemKnowledge.Learn(g, oil);
        if (ModHooks.Active) ModHooks.Used(g, p, oil);
        g.Log(Loc.T("Dip.OilDone", target.Label));
        return true;
    }
}
