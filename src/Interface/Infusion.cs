using static Resanagia.Ink;

namespace Resanagia;

internal sealed partial class Adventure
{
    void Infuse(Formula f, Item? source, Action cancel)
    {
        bool hidden = source == null && SpellKnowledge.Unknown(P, f.Name);
        string heading = hidden ? SpellKnowledge.Label(P, f.Name) + Loc.T("UI.Commands.ChooseSpell.04") :
            Loc.T(source?.Kind == Kind.Potion ? "Infusion.Surface" : "Infusion.Choose");
        bool Perform() => source == null ? Society.Cast(g, f.Name) : Society.Use(g, source);
        var entries = Inventory.Stacks(Effect_Enhance.Candidates(P, source)).Select(stack =>
        {
            var item = stack.Item;
            string preview = hidden ? Loc.T("UI.Commands.ChooseSpell.06") :
                Loc.T("Infusion.Preview", item.Enhancement, item.Enhancement + 1, Enhancement.Max);
            return CarriedItem(item, () => Act(() => Effect_Enhance.Use(P, item, Perform)), preview) with { SortCount = stack.Count };
        });
        string empty = Loc.T(hidden ? "UI.Commands.ChooseSpell.07" : "Infusion.Empty");
        Open(heading, entries.DefaultIfEmpty(new Row(empty, hidden ? "" : Arcana.AimHint(f), cancel, Dim)), cancel);
    }
}
