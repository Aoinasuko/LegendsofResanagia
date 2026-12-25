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
            string where = P.Bag.Contains(item) ? "" : Gear.SlotLabel(P, item) + "  ";
            string preview = hidden ? Loc.T("UI.Commands.ChooseSpell.06") :
                Loc.T("Infusion.Preview", item.Enhancement, item.Enhancement + 1, Enhancement.Max);
            return new Row(where + Symbol(item) + "  " + item.Label, preview + "\n\n" + ItemText(item, true),
                () => Act(() => Effect_Enhance.Use(P, item, Perform)), Hue(item));
        });
        string empty = Loc.T(hidden ? "UI.Commands.ChooseSpell.07" : "Infusion.Empty");
        Open(heading, entries.DefaultIfEmpty(new Row(empty, hidden ? "" : Arcana.AimHint(f), cancel, Dim)), cancel);
    }
}
