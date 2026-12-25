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
            return "両手武器と弓には左右の腕と手が必要だ。義手を装着するか、欠損を再生しよう。";
        string side = slot == WearSlot.MainHand ? "右" : "左";
        return $"{side}腕か{side}手が欠損している。義手を装着するか、欠損を再生しよう。";
    }

    // Validate the complete swap before removing the new item from any storage.
    public static string? Conflict(Actor a, WearSlot slot, Item item)
    {
        if (Restriction(a, slot, item) is { } reason) return reason;
        if (slot is WearSlot.Shield or WearSlot.OffHand && Gear.TwoHands(a.Weapon))
            return "両手武器や弓を外してから左手を使おう。";
        if (Gear.TwoHands(item) && (Gear.At(a, WearSlot.OffHand) != null || Gear.At(a, WearSlot.Shield) != null))
            return "両手が必要だ。左手の武器か盾を外そう。";
        if (slot == WearSlot.Shield && Gear.At(a, WearSlot.OffHand) != null ||
            slot == WearSlot.OffHand && Gear.At(a, WearSlot.Shield) != null)
            return "盾と左手の武器は同時に持てない。";
        return null;
    }

    public static void DropUnusable(Game g, Actor a)
    {
        bool changed = false;
        void Drop(WearSlot slot)
        {
            if (Gear.At(a, slot) is not { } item || CanHold(a, slot, item)) return;
            Gear.Set(a, slot, null);
            Society.DropAt(g, a, item);
            changed = true;
            if (!Sim.Witnessed(g, null, a)) return;
            string who = a == g.Player ? "あなた" : a.DisplayName(g);
            string what = CreatureLore.Certain(g, a) ? item.Label : slot == WearSlot.Shield ? "盾" : "武器";
            g.Log($"{who}は{what}を足元に落とした。");
        }
        Drop(WearSlot.MainHand);
        Drop(WearSlot.OffHand);
        Drop(WearSlot.Shield);
        if (changed) Stats.Refresh(a);
    }
}
