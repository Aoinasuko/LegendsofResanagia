using static Resanagia.Ink;

namespace Resanagia;

internal sealed partial class Adventure
{
    void AlchemyUrn(Item urn, int index)
    {
        void Back() => ItemMenu(urn, index);
        var choices = new List<Row>();
        foreach (var (item, count) in Inventory.Stacks(P.Bag.Where(i => Wonders.GoldYield(urn, i) > 0)))
        {
            int amount = Wonders.GoldYield(urn, item);
            string label = item.Label + (count > 1 ? $" ×{count}" : "") + $"  → {amount} G";
            choices.Add(new(label, ItemText(item, true), () =>
                Confirm(Loc.T("Artifact.Choose"), Loc.T("Artifact.Confirm", item.Label, amount),
                    () => Act(() => Wonders.Transmute(g, urn, item)), () => AlchemyUrn(urn, index)), Gold,
                SortItem: item, SortCount: count, SortPrice: amount));
        }
        if (choices.Count == 0) choices.Add(new(Loc.T("Artifact.NoItem"), Society.Describe(urn), null, Dim));
        Open(Loc.T("Artifact.Choose"), choices, Back);
    }
}
