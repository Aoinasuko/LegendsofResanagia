using static Resanagia.Ink;

namespace Resanagia;

internal sealed partial class Adventure
{
    static string Column(string label, int width) => label + new string(' ', Math.Max(4, width - Grid.Width(label)));

    string SaleLabel(Actor buyer, Item item) => item.Stolen ? Loc.T("UI.Markets.MarketActions.13") :
        item.Identified && JusticeRules.Prohibited(g, buyer, item) ? Loc.T("Justice.Contraband") : $"{Society.Sale(item)}G";

    void MarketActions(Actor a, List<Row> menu)
    {
        if (!Markets.Fixed(a) || a.Shop is not { } shelf)
        {
            menu.Add(new(Loc.T("UI.Markets.MarketActions.01"), Loc.T("UI.Markets.MarketActions.03", P.Gold), () => Shop(a), Gold));
            return;
        }
        var unpaid = P.Bag.Where(i => i.ShopId == a.Id).ToList();
        string total = Society.Total(g, a);
        string balance = Loc.T("UI.Markets.MarketActions.03", P.Gold);
        if (g.Site(a.SiteId)?.Tribute is { Length: > 0 } tribute)
            balance = Loc.T("UI.Markets.MarketActions.04", tribute, P.Bag.Count(i => !i.Stolen && !Markets.Unpaid(i) && i.Name == tribute));
        if (unpaid.Count > 0)
        {
            string bill = string.Join("\n", unpaid.Select(i => Column(i.Label, 32) + Society.Cost(g, a, i)));
            menu.Add(new(Loc.T("UI.Markets.MarketActions.05") + total, Loc.T("UI.Markets.MarketActions.06", unpaid.Count, balance, bill),
                () => Act(() => Society.Pay(g, a)), Gold));
        }
        bool atShelf = P.Distance(shelf.X, shelf.Y, shelf.Z) == 0;
        string instructions = Loc.T("UI.Markets.MarketActions.08", (atShelf ? Loc.T("UI.Markets.MarketActions.07") : Bearing(shelf.X, shelf.Y)), Math.Max(0, shelf.NextDelivery - Markets.Date(g)));
        menu.Add(new(atShelf ? Loc.T("UI.Markets.MarketActions.09") : Loc.T("UI.Markets.MarketActions.10"), instructions,
            () => { if (atShelf) GroundAt(shelf.X, shelf.Y, () => Meet(a)); else Travel(shelf.X, shelf.Y); }, Aqua));
        if (g.Site(a.SiteId)?.Tribute is not { Length: > 0 })
            menu.Add(new(Loc.T("UI.Markets.MarketActions.11"), Loc.T("UI.Markets.MarketActions.12"), () =>
            {
                var choices = P.Bag.Where(i => !Markets.Unpaid(i) && i.Kind is not (Kind.Blood or Kind.Gold)).Select(i =>
                    new Row(i.Label + "    " + SaleLabel(a, i) + ItemSuffix(i),
                        ItemText(i), () => Act(() => Society.Sell(g, a, i)), Hue(i), ItemOnly: true,
                        SortItem: i, SortPrice: Society.Sale(i), CompareGear: true));
                Open(Loc.T("UI.Markets.MarketActions.14", a.Name, P.Gold), choices, () => Meet(a));
            }, Gold));
        if (SmithRepair.Available(g, a))
            menu.Add(new(Loc.T("Repair.Action"), Loc.T("Repair.Description"), () => RepairMenu(a), Gold));
    }

    void ReturnMerchandise(Item item, int index)
    {
        var owner = g.Actors.Find(a => a.Id == item.ShopId);
        var choices = new List<Row>();
        if (owner != null && owner.Distance(P) == 1 && !Justice.Refuses(g, owner))
            choices.Add(new(Loc.T("UI.Markets.ReturnMerchandise.01", Society.Cost(g, owner, item)),
                Loc.T("UI.Markets.ReturnMerchandise.02", owner.DisplayName(g), ItemText(item)), () => Act(() => Society.Pay(g, owner, item)), Gold));
        choices.Add(new(Loc.T("UI.Markets.ReturnMerchandise.03"), ItemText(item),
            () => Act(() => Markets.Return(g, item)), Aqua));
        Open(Loc.T("UI.Markets.ReturnMerchandise.05") + item.Label, choices, () => Pack(index));
    }
}
