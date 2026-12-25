using static Resanagia.Ink;

namespace Resanagia;

internal sealed partial class Adventure
{
    void WandActions(Item wand, int index, string details, List<Row> actions)
    {
        void Back() => ItemMenu(wand, index);
        bool infinite = Wonders.InfiniteWand(wand);
        bool ready = infinite || wand.Charges > 0;
        string action = infinite ? Loc.T("Eternal.Wand") : Loc.T("UI.Wands.WandActions.01", wand.Charges, wand.MaxCharges);
        string hint = infinite ? "Eternal.Aim" : ready ? "UI.Wands.WandActions.02" : "UI.Wands.WandActions.03";
        string notes = ready && wand.Formula is { } spell && Effect_Enhance.Targeted(spell)
            ? details : Loc.T(hint) + "\n\n" + details;
        actions.Add(new(action, notes,
            ready ? () => AimSpell(wand.Formula!, wand, Back) : null, ready ? Aqua : Dim));
        if (Wands.NeedsCharge(wand) && KnowsSpell(Wands.ChargeSpell))
        {
            bool canCharge = CanCast(Wands.ChargeSpell);
            actions.Add(new(Loc.T("UI.Wands.WandActions.04", StockLabel(Wands.ChargeSpell), CastPrice(Talents.Cost(P, Wands.ChargeSpell))),
                StockNotes(Wands.ChargeSpell) + ChargeNotes(wand),
                canCharge ? () => ConfirmCastCost(Wands.ChargeSpell, () => Act(() => Wands.Recharge(g, P, wand)), Back) : null,
                canCharge ? Moss : Dim));
        }
    }

    void MageCharge(Actor mage, List<Row> menu) =>
        menu.Add(new(Loc.T("UI.Wands.MageCharge.01"),
            Loc.T("UI.Wands.MageCharge.02", Wands.Fee, P.Gold),
            () => ChargeMenu(() => Meet(mage), mage: mage), Aqua));

    int Restored(Item wand, Item? scroll, Actor? mage)
    {
        int missing = wand.MaxCharges - wand.Charges;
        return mage != null ? missing : Math.Min(missing, Wands.Recovery(P,
            scroll?.Power ?? P.SpellRanks.GetValueOrDefault(Wands.ChargeSpell, 1), scroll != null));
    }

    string ChargeNotes(Item wand, Item? scroll = null, Actor? mage = null)
    {
        int after = wand.Charges + Restored(wand, scroll, mage);
        string cost = mage != null ? Loc.T("UI.Wands.ChargeNotes.01", Wands.Price(wand), P.Gold) :
            scroll != null ? Loc.T("UI.Wands.ChargeNotes.02") : Loc.T("UI.Wands.ChargeNotes.03", CastPrice(Talents.Cost(P, Wands.ChargeSpell)), P.Mp);
        return Loc.T("UI.Wands.ChargeNotes.04", wand.Charges, after, wand.MaxCharges, cost, ItemText(wand));
    }

    void ChargeMenu(Action cancel, Item? scroll = null, Actor? mage = null)
    {
        string method = mage != null ? Loc.T("UI.Wands.ChargeMenu.01") : scroll != null ? Loc.T("UI.Wands.ChargeMenu.02") : Loc.T("UI.Wands.ChargeMenu.03");
        var options = P.Bag.Where(Wands.NeedsCharge).Select(w =>
            new Row($"{w.Charges}/{w.MaxCharges}    {w.Label}" + (mage != null ? $"   {Wands.Price(w)} G" : ""),
                ChargeNotes(w, scroll, mage), () => Act(() => Wands.Recharge(g, P, w, scroll, mage)), Hue(w))).ToList();
        if (options.Count == 0)
            options.Add(new(Loc.T("UI.Wands.ChargeMenu.04"), Loc.T("UI.Wands.ChargeMenu.05"), cancel));
        Open(Loc.T("UI.Wands.ChargeMenu.06", method), options, cancel);
    }
}
