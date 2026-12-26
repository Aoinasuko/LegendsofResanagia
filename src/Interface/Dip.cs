using static Resanagia.Ink;

namespace Resanagia;

internal sealed partial class Adventure
{
    bool DipSource(Item item) => Item_Expedition.LampOil(item) || PotionMixing.CanMix(g, item) ||
        Arrows.CanCoat(item);

    void DipMenu()
    {
        var sources = Inventory.Stacks(P.Bag.Where(DipSource))
            .Select(stack => CarriedItem(stack.Item, () => DipTargets(stack.Item), count: stack.Count)).ToList();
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
                    options.Add(CarriedItem(target, () => Act(() => Effect_Enhance.Use(P, target, () => Society.Use(g, source))),
                        note, Loc.T("Dip.Enhance"), count: count));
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
                    options.Add(CarriedItem(item, () => TryItem(source, () => Arrows.Coat(g, item, source)),
                        ArcLines(uses, preview), Loc.T("Dip.Coat"), count: count));
                }
            }

            // Exclude just the first bottle. A second copy in the same stack is a valid ingredient.
            if (PotionMixing.CanMix(g, source))
                foreach (var (item, count) in Inventory.Stacks(P.Bag.Where(i => i != source && PotionMixing.CanMix(i))))
                {
                    string note = source.Identified && item.Identified
                        ? Loc.T("Dip.Rate", PotionMixing.FailureChance(P, source, item)) : "";
                    options.Add(CarriedItem(item, () => TryItem(source.NameKnown ? item : source,
                        () => PotionMixing.Mix(g, source, item)), note, Loc.T("Dip.Mix"), count: count));
                }
        }
        if (options.Count == 0)
            options.Add(new(Loc.T(oil ? "Dip.NoGear" : "Dip.NoTarget"), "", backToSource, Dim, Placeholder: true));
        Open(Loc.T(oil ? "Dip.Oil" : "Dip.Second", source.Label), options, backToSource);
    }
}
