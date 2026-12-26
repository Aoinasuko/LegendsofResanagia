namespace Resanagia;

// In bodies without separate hands, the forelimb is the whole gripping part.
// A fitted prosthesis restores its part HP. A temporary movement aid does not.
internal static class Hands
{
    public static bool Right(Actor a) => !AnatomyRules.Missing(a, 3) && !AnatomyRules.Lost(a, BodySlot.RightHand);
    public static bool Left(Actor a) => !AnatomyRules.Missing(a, 2) && !AnatomyRules.Lost(a, BodySlot.LeftHand);

    public static bool CanHold(Actor a, WearSlot slot, Item? item) => slot switch
    {
        WearSlot.MainHand => Right(a) && (!Gear.TwoHands(item) || Left(a)),
        WearSlot.OffHand or WearSlot.Shield => Left(a) && !Gear.TwoHands(item),
        _ => true
    };

    public static string? Restriction(Actor a, WearSlot slot, Item? item = null)
    {
        if (CanHold(a, slot, item)) return null;
        if (Gear.TwoHands(item))
            return Loc.T("Text.Hands.Restriction.01");
        string side = slot == WearSlot.MainHand ? Loc.T("Text.Hands.Restriction.02") : Loc.T("Text.Hands.Restriction.03");
        return Loc.T("Text.Hands.Restriction.04", side, side);
    }

    // Validate the complete swap before removing the new item from any storage.
    public static string? Conflict(Actor a, WearSlot slot, Item item)
    {
        if (Restriction(a, slot, item) is { } reason) return reason;
        if (Gear.At(a, slot) is { Cursed: true } current && current != item)
            return EquipmentCurse.Blocked(current);
        if (slot is WearSlot.Shield or WearSlot.OffHand && Gear.TwoHands(a.Weapon))
            return Loc.T("Text.Hands.Conflict.01");
        if (Gear.TwoHands(item) && (Gear.At(a, WearSlot.OffHand) != null || Gear.At(a, WearSlot.Shield) != null))
            return Loc.T("Text.Hands.Conflict.02");
        if (slot == WearSlot.Shield && Gear.At(a, WearSlot.OffHand) != null ||
            slot == WearSlot.OffHand && Gear.At(a, WearSlot.Shield) != null)
            return Loc.T("Text.Hands.Conflict.03");
        return null;
    }

    public static void DropUnusable(Game g, Actor a)
    {
        List<(WearSlot Slot, Item Item)>? dropped = null;
        void Drop(WearSlot slot)
        {
            if (Gear.At(a, slot) is not { } item || CanHold(a, slot, item)) return;
            Gear.Set(a, slot, null);
            Society.DropAt(g, a, item);
            (dropped ??= []).Add((slot, item));
            if (!Sim.Witnessed(g, null, a)) return;
            string who = a == g.Player ? Loc.T("Text.Hands.Drop.01") : a.DisplayName(g);
            string what = CreatureLore.Certain(g, a) ? item.Label : slot == WearSlot.Shield ? Loc.T("Text.Hands.Drop.02") : Loc.T("Text.Hands.Drop.03");
            g.Log(Loc.T("Log.Hands.Drop.01", who, what));
        }
        Drop(WearSlot.MainHand);
        Drop(WearSlot.OffHand);
        Drop(WearSlot.Shield);
        if (dropped == null) return;
        Stats.Refresh(a);
        foreach (var (slot, item) in dropped) ModHooks.Equipment(g, a, item, slot, false);
    }
}
