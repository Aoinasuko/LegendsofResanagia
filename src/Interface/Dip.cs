using static Resanagia.Ink;

namespace Resanagia;

internal sealed partial class Adventure
{
    bool DipSource(Item item) => Item_Expedition.LampOil(item) || PotionMixing.CanMix(g, item) ||
        Arrows.CanCoat(item);

    Row DipRow(Item item, int count, string note, Action perform, string prefix = "")
    {
        var row = CarriedItem(item, perform, note, prefix);
        return row with { Name = row.Name + (count > 1 ? $" ×{count}" : ""), SortCount = count };
    }

    void DipMenu()
    {
        var sources = Inventory.Stacks(P.Bag.Where(DipSource)).Select(stack =>
        {
            var item = stack.Item;
            return DipRow(item, stack.Count, "", () => DipTargets(item));
        }).ToList();
        if (sources.Count == 0) { g.Log(Loc.T("Dip.Empty")); return; }
        Open(Loc.T("Dip.First"), sources);
    }

    void DipTargets(Item source)
    {
        var backToSource = ResumeItemMenu();
        List<Row> options = [];
        var gear = Gear.Equipped(P).Concat(P.Bag);
        bool oil = Item_Expedition.LampOil(source);
        if (oil)
        {
            foreach (var item in gear.Where(OilCoating.CanProtect))
                options.Add(CarriedItem(item, () => Act(() => OilCoating.Apply(g, source, item))));
        }
        else
        {
            var liquid = Discipline.Contents(g, source);
            if (source.Identified && source.Formula is { } f && Effect_Enhance.Targeted(f))
            {
                foreach (var (target, count) in Inventory.Stacks(Effect_Enhance.Candidates(P, source)))
                {
                    string note = Loc.T("Infusion.Preview", target.Enhancement, target.Enhancement + 1, Enhancement.Max);
                    options.Add(DipRow(target, count, note,
                        () => Act(() => Effect_Enhance.Use(P, target, () => Society.Use(g, source))), Loc.T("Dip.Enhance")));
                }
            }
            else if (liquid != null || Arrows.CanCoat(source) || !source.Identified)
            {
                string preview = !source.Identified ? Loc.T("UI.FieldTools.CoatingNotes.01") :
                    liquid != null ? Flora.Amount(liquid.Effect, liquid.Power + Talents.Coating(P)) : Arrows.Preview(source, P);
                foreach (var (item, count) in Inventory.Stacks(gear.Where(Arrows.CanReceive)))
                {
                    string uses = item.Kind == Kind.Arrow ? "" :
                        Loc.T("Coat.Uses", Society.WeaponLevel(P, item.BaseId), Arrows.CoatLimit(P, item));
                    options.Add(DipRow(item, count, ArcLines(uses, preview),
                        () => TryItem(source, () => Arrows.Coat(g, item, source)), Loc.T("Dip.Coat")));
                }
            }

            // Exclude just the first bottle. A second copy in the same stack is a valid ingredient.
            if (PotionMixing.CanMix(g, source))
                foreach (var (item, count) in Inventory.Stacks(P.Bag.Where(i => i != source && PotionMixing.CanMix(i))))
                {
                    string note = source.Identified && item.Identified
                        ? Loc.T("Dip.Rate", PotionMixing.FailureChance(P, source, item)) : "";
                    options.Add(DipRow(item, count, note, () => TryItem(source.NameKnown ? item : source,
                        () => PotionMixing.Mix(g, source, item)), Loc.T("Dip.Mix")));
                }
        }
        if (options.Count == 0)
            options.Add(new(Loc.T(oil ? "Dip.NoGear" : "Dip.NoTarget"), "", backToSource, Dim, Placeholder: true));
        Open(Loc.T(oil ? "Dip.Oil" : "Dip.Second", source.Label), options, backToSource);
    }
}
