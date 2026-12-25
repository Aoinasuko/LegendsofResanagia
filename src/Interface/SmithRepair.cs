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
            string place = P.Bag.Contains(item) ? Loc.T("Repair.Carried") : Gear.SlotLabel(P, item);
            string label = $"{price,4} G  {item.Durability,2}/100  {item.Label}";
            string details = place + "\n" + Loc.T("Repair.Quote", item.Durability, price, balance);
            if (price > balance)
                return new Row(label, details + Loc.T("Repair.Short", price - balance), null, Dim);
            details += Loc.T("Repair.Balance", balance - price);
            return new Row(label, details + "\n\n" + ItemText(item, true),
                () => Confirm(Loc.T("Repair.Confirm"), item.Label + "\n" + details,
                    () => Act(() => SmithRepair.Order(g, smith, item)), () => RepairMenu(smith, row)), Hue(item));
        }).ToList();
        if (options.Count == 0)
            options.Add(new(Loc.T("Repair.Empty"), Loc.T("Repair.Description"), () => Meet(smith), Dim));
        Open(Loc.T("Repair.Title", smith.DisplayName(g), balance), options, () => Meet(smith), index);
    }
}
