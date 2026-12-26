using static Resanagia.Ink;

namespace Resanagia;

internal sealed partial class Adventure
{
    void RepairMenu(Actor smith, int index = 0)
    {
        int balance = P.Gold;
        var options = SmithRepair.Targets(P).Select((item, row) =>
        {
            int price = SmithRepair.Cost(item);
            string place = P.Bag.Contains(item) ? Loc.T("Repair.Carried") : "";
            string prefix = $"{price,4} G  {item.Durability,2}/100  ";
            string details = ArcLines(place, Loc.T("Repair.Quote", item.Durability, price, balance));
            if (price > balance)
                return CarriedItem(item, null, details + Loc.T("Repair.Short", price - balance), prefix, Dim) with { SortPrice = price };
            details += Loc.T("Repair.Balance", balance - price);
            return CarriedItem(item, () => Confirm(Loc.T("Repair.Confirm"), item.Label + "\n" + details,
                () => Act(() => SmithRepair.Order(g, smith, item)), () => RepairMenu(smith, row)), details, prefix) with { SortPrice = price };
        }).ToList();
        if (options.Count == 0)
            options.Add(new(Loc.T("Repair.Empty"), Loc.T("Repair.Description"), () => Meet(smith), Dim));
        Open(Loc.T("Repair.Title", smith.DisplayName(g), balance), options, () => Meet(smith), index);
    }
}
