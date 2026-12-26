using System.Text.Json.Serialization;

namespace Resanagia;

public partial class Item
{
    // A binding belongs to this particular item, even after a forced drop.
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool Cursed;
}

public static class EquipmentCurse
{
    internal static bool Bound(Actor a) => a.Weapon is { Cursed: true } || a.Armor is { Cursed: true } ||
        a.OtherGear.Count > 0 && a.OtherGear.Values.Any(i => i.Cursed);

    internal static string Blocked(Item item) => Loc.T("GearCurse.Blocked", item.Label);

    public static bool Apply(Game g, Actor victim)
    {
        var candidates = Gear.Equipped(victim).Where(i => !i.Cursed).ToArray();
        if (candidates.Length == 0) return false;
        var item = candidates[g.Roll(candidates.Length)];
        if (Sim.Witnessed(g, null, victim))
            g.Log(victim == g.Player ? Loc.T("GearCurse.Applied", item.Label) :
                Loc.T("GearCurse.OtherApplied", victim.DisplayName(g)), LogTone.Danger);
        item.Cursed = true;
        return true;
    }

    public static bool Remove(Game g, Actor victim)
    {
        bool changed = false;
        void Lift(Item item)
        {
            if (!item.Cursed) return;
            item.Cursed = false;
            changed = true;
        }
        foreach (var item in Gear.Equipped(victim)) Lift(item);
        foreach (var item in victim.Bag)
        {
            if (Markets.Unpaid(item)) continue;
            Lift(item);
            foreach (var inside in item.Contents) Lift(inside);
        }
        if (changed && Sim.Witnessed(g, null, victim))
            g.Log(victim == g.Player ? Loc.T("GearCurse.Removed") :
                Loc.T("GearCurse.OtherRemoved", victim.DisplayName(g)), LogTone.Recovery);
        return changed;
    }
}
