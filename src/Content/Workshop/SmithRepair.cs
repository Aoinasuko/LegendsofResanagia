namespace Resanagia;

internal static class SmithRepair
{
    public static bool Available(Game g, Actor smith) =>
        smith.Facility == Facility.Smith && Smithing.Teacher(g, smith) && !Sim.Immobilized(smith) &&
        g.Player.Alive && !Sim.Immobilized(g.Player);

    public static IEnumerable<Item> Targets(Actor owner) =>
        Society.Equipped(owner).Concat(owner.Bag).Where(i =>
            i.Kind is Kind.Weapon or Kind.Armor && i.Durability < 100 && !Markets.Unpaid(i));

    public static int Cost(Item item)
    {
        int damage = 100 - Math.Clamp(item.Durability, 0, 100);
        if (damage == 0) return 0;
        int tier = (int)item.Rarity + 1;
        // A base fee preserves the difference between adjacent levels even for a small scratch.
        return item.Level + 5 * tier + (damage * tier * (item.Level + 10) + 99) / 100;
    }

    public static bool Order(Game g, Actor smith, Item item)
    {
        var p = g.Player;
        if (!Available(g, smith) || !Targets(p).Contains(item))
            return Society.Fail(g, Loc.T("Repair.Unavailable"));
        int price = Cost(item);
        if (p.Gold < price) return Society.Fail(g, Loc.T("Repair.Short", price - p.Gold));
        p.Gold -= price;
        smith.ReceiveGold(g, price);
        item.Durability = 100;
        if (Society.Equipped(p).Contains(item)) Stats.Refresh(p);
        g.Log(Loc.T("Repair.Done", item.Label, price));
        return true;
    }
}
