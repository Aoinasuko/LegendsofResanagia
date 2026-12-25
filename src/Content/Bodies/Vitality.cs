namespace Resanagia;

public partial class Actor
{
    // Keep the deficit, not the maximum. Taking off and replacing a piece of
    // armor must not cancel damage. The latch persists across a save at 1–49%.
    public bool HasVitality = true, Unconscious;
    public int VitalLoss;
    public int MaxVitalHp => HasVitality ? MaxHp[0] + MaxHp[1] : 0;
    public int VitalHp => HasVitality ? MaxVitalHp - VitalLoss : 0;
    public int WakeHp => (MaxVitalHp + 1) / 2;
}

public static partial class Sim
{
    public static string VitalStatus(Actor a) => !a.HasVitality ? Loc.T("Text.Vitality.VitalStatus.01") :
        Loc.T("Text.Vitality.VitalStatus.02", a.VitalHp, a.MaxVitalHp) + (a.Unconscious ? Loc.T("Text.Vitality.VitalStatus.03", a.WakeHp) : "");

    internal static void SyncVitality(Actor a)
    {
        a.Unconscious = a.HasVitality && a.Alive &&
            (a.VitalHp <= 0 || a.Unconscious && a.VitalHp < a.WakeHp);
        if (a.Unconscious && !AnatomyRules.Failing(a) && !a.WindSpent && a.Passives.Contains("SecondWind"))
        {
            a.WindSpent = true;
            a.VitalLoss = a.MaxVitalHp - a.WakeHp;
            a.Unconscious = false;
        }
        if (a.Unconscious) a.Sleep = 0;
    }

    // Only the actual loss after protection and the remaining part HP count.
    // Exposed vital regions cost twice the local injury. Inner damage is added once.
    static void VitalDamage(Actor a, int slot, int dealt, int internalLoss)
    {
        if (!a.HasVitality) return;
        a.VitalLoss += (slot is 0 or 1 || slot == a.NeckSlot ? 2 * dealt : dealt) + internalLoss;
        SyncVitality(a);
    }

    // Nonlethal subdual damages only the shared pool. Magical stupor may
    // push it below zero, but repeatedly applying it doesn't stack deficits.
    internal static void KnockOut(Actor a, int depth = 0)
    {
        if (!a.Alive || !a.HasVitality) return;
        a.VitalLoss = Math.Max(a.VitalLoss, a.MaxVitalHp + depth);
        SyncVitality(a);
    }

    static void RestoreVitality(Actor a, int amount)
    {
        if (!a.HasVitality || a.VitalLoss == 0) return;
        a.VitalLoss = Math.Max(0, a.VitalLoss - amount);
        SyncVitality(a);
    }

    // This baseline recovery is independent of wound healing, so a character
    // with frostbite or no regeneration can still eventually regain control.
    static void RecoverConsciousness(Game g, Actor a)
    {
        if (!a.Unconscious) return;
        RestoreVitality(a, (a.MaxVitalHp + 19) / 20);
        if (!a.Unconscious && Witnessed(g, null, a))
            g.Log(Loc.T("Log.Vitality.RecoverConsciousness.01", Who(g, a)) + (CreatureLore.Certain(g, a) ? VitalStatus(a) : ""));
    }
}
