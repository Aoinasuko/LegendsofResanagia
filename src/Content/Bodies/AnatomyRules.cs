namespace Resanagia;

public partial class Actor
{
    public BodySlot[]? Parts;
    public int BrainSlot = -1, NeckSlot = -1;
    internal bool HeadOnly => Passives.Contains("HeadOnly");
    public ulong Prostheses;
    public int? OrganSource;
    public int MindLimb;
}

internal static class AnatomyRules
{
    public static BodySlot Kind(Actor a, int i) => a.Parts?[i] ?? (BodySlot)i;
    public static int Index(Actor a, BodySlot part) => a.Parts == null ? ((int)part < 6 ? (int)part : -1) : Array.IndexOf(a.Parts, part);
    public static bool Missing(Actor a, int i) => i >= 0 && i < a.Hp.Length && a.Hp[i] <= 0;
    internal static bool Lost(Actor a, BodySlot part) => Missing(a, Index(a, part));
    public static bool Prosthetic(Actor a, int i) => i >= 0 && (a.Prostheses & (1UL << i)) != 0;
    static bool PairedLoss(Actor a, BodySlot left, BodySlot right)
    {
        int l = Index(a, left), r = Index(a, right);
        return (l >= 0 || r >= 0) && (l < 0 || Missing(a, l)) && (r < 0 || Missing(a, r));
    }

    public static bool Lethal(Actor a, int i) => i == 0 || !a.HeadOnly &&
        i >= 0 && i < a.Hp.Length && PartRules.Of(a, i).Lethal;

    public static bool Vital(Actor a, int i) => a.HeadOnly ? i == 0 : Lethal(a, i) || Kind(a, i) is
        BodySlot.Heart or BodySlot.Liver or BodySlot.Pump or BodySlot.Filter
        or BodySlot.LeftLung or BodySlot.RightLung or BodySlot.LeftKidney or BodySlot.RightKidney;

    static int Failures(Actor a)
    {
        if (a.Parts == null || a.HeadOnly) return 0;
        int n = 0;
        for (int i = 6; i < a.Hp.Length; i++)
        {
            if (a.Hp[i] > 0) continue;
            switch (a.Parts[i])
            {
                case BodySlot.Heart or BodySlot.Liver or BodySlot.Pump or BodySlot.Filter: n++; break;
                case BodySlot.LeftLung:
                    if (PairedLoss(a, BodySlot.LeftLung, BodySlot.RightLung)) n++; break;
                case BodySlot.RightLung:
                    if (Index(a, BodySlot.LeftLung) < 0) n++; break;
                case BodySlot.LeftKidney:
                    if (PairedLoss(a, BodySlot.LeftKidney, BodySlot.RightKidney)) n++; break;
                case BodySlot.RightKidney:
                    if (Index(a, BodySlot.LeftKidney) < 0) n++; break;
            }
        }
        return n;
    }

    public static bool Failing(Actor a) => Failures(a) > 0;
    public static int LossPerTurn(Actor a) => Failures(a) * (((a.HasVitality ? a.MaxVitalHp : a.MaxHp[1]) + 4) / 5);
    public static int LossPerTurn(Game? g, Actor a) => g?.IncomingDamage(a, LossPerTurn(a)) ?? LossPerTurn(a);

    public static IEnumerable<int> Harvest(Actor a) => Enumerable.Range(0, a.Hp.Length)
        .Where(i => a.Hp[i] > 0 && PartRules.Of(a, i).Harvest);

    static int Priority(Actor a, int i)
    {
        if (Missing(a, i) && Vital(a, i) && Critical(a, i)) return 0;
        if (Lethal(a, i) && a.Hp[i] * 2 <= a.MaxHp[i]) return 1;
        if (a.Wounds.Any(w => w.Slot == i && w.Bleeding) && !Missing(a, i)) return 2;
        if (Missing(a, i)) return Vital(a, i) ? 3 : 4;
        return 5;
    }

    static bool Critical(Actor a, int i) => Kind(a, i) switch
    {
        BodySlot.LeftLung or BodySlot.RightLung => PairedLoss(a, BodySlot.LeftLung, BodySlot.RightLung),
        BodySlot.LeftKidney or BodySlot.RightKidney => PairedLoss(a, BodySlot.LeftKidney, BodySlot.RightKidney),
        _ => Vital(a, i)
    };

    public static IEnumerable<int> Urgent(Actor a) => Enumerable.Range(0, a.Hp.Length)
        .Where(i => a.Hp[i] < a.MaxHp[i]).OrderBy(i => Priority(a, i))
        .ThenBy(i => (double)a.Hp[i] / a.MaxHp[i]).ThenByDescending(i => Vital(a, i)).ThenBy(i => i);

    public static string Detail(Actor a, int i) => Kind(a, i) switch
    {
        BodySlot.Core or BodySlot.Brain or BodySlot.Neck or BodySlot.Heart or BodySlot.Liver or BodySlot.Pump or BodySlot.Filter
            when a.HeadOnly => Loc.T("Text.AnatomyRules.Detail.01"),
        _ when Lethal(a, i) => Loc.T("Text.AnatomyRules.Detail.02"),
        BodySlot.LeftEye or BodySlot.RightEye or BodySlot.LeftSensor or BodySlot.RightSensor => Loc.T("Text.AnatomyRules.Detail.03"),
        BodySlot.Heart or BodySlot.Liver or BodySlot.Pump or BodySlot.Filter => a.HasVitality ? Loc.T("Text.AnatomyRules.Detail.04") : Loc.T("Text.AnatomyRules.Detail.05"),
        BodySlot.LeftLung or BodySlot.RightLung => a.HeadOnly ? Loc.T("Text.AnatomyRules.Detail.06") : Loc.T("Text.AnatomyRules.Detail.07"),
        BodySlot.LeftKidney or BodySlot.RightKidney => a.HeadOnly ? Loc.T("Text.AnatomyRules.Detail.08") : Loc.T("Text.AnatomyRules.Detail.09"),
        BodySlot.LeftWing or BodySlot.RightWing => Loc.T("Text.AnatomyRules.Detail.10"),
        BodySlot.LeftEar or BodySlot.RightEar => Loc.T("Text.AnatomyRules.Detail.11"),


        BodySlot.Spine => Loc.T("Text.AnatomyRules.Detail.12"),
        BodySlot.Stomach or BodySlot.Gut => Loc.T("Text.AnatomyRules.Detail.13"),
        BodySlot.LeftHand or BodySlot.RightHand or BodySlot.LeftArm or BodySlot.RightArm when a.Parts?.Contains(BodySlot.LeftHand) == true =>
            Loc.T("Text.AnatomyRules.Detail.14"),
        BodySlot.LeftArm or BodySlot.RightArm => Loc.T("Text.AnatomyRules.Detail.15"),
        BodySlot.Shell => Loc.T("Text.AnatomyRules.Detail.16"),
        BodySlot.Gland => Loc.T("Text.AnatomyRules.Detail.17"),
        BodySlot.Tail => Loc.T("Text.AnatomyRules.Detail.11"),
        _ => Loc.T("Text.AnatomyRules.Detail.18")
    };

    public static int Surface(Actor a, int i) => a.PartParents?[i] is >= 0 and var parent ? parent : i;

    public static int Region(Actor a, int i) => ArmorRegion(a, Surface(a, i));

    static int ArmorRegion(Actor a, int i) => i is >= 0 and < 6 ? i : PartRules.Of(a, i).Region;

    // Armour coverage can be reassigned by a mod. Attachment to a limb is anatomical.
    internal static int Attachment(Actor a, int i) => Kind(a, i) switch
    {
        BodySlot.LeftHand => 2, BodySlot.RightHand => 3,
        BodySlot.LeftFoot => 4, BodySlot.RightFoot => 5,
        _ => Region(a, i)
    };

    internal static int End(Actor a, int slot) => Index(a, slot switch
    {
        2 => BodySlot.LeftHand,
        3 => BodySlot.RightHand,
        4 => BodySlot.LeftFoot,
        _ => BodySlot.RightFoot
    });
    public static bool CanFit(Actor a, int slot) => a.Alive && slot is >= 2 and <= 5 &&
        Kind(a, slot) == (BodySlot)slot && (Missing(a, slot) || Missing(a, End(a, slot)));

    static void Restore(Actor a, int i, bool artificial, Game? game)
    {
        if (i < 0) return;
        if (artificial) a.Prostheses |= 1UL << i;
        else a.Prostheses &= ~(1UL << i);
        a.Hp[i] = a.MaxHp[i];
        a.Wounds.RemoveAll(w => w.Slot == i);
        PartRules.Changed(game, a, i, artificial ? PartChange.Prosthetic : PartChange.Regrown);
    }

    public static bool Fit(Actor a, int slot, Game? game = null)
    {
        if (!CanFit(a, slot)) return false;
        if (Missing(a, slot)) Restore(a, slot, true, game);
        int end = End(a, slot);
        if (Missing(a, end)) Restore(a, end, true, game);
        return true;
    }

    internal static void Sever(Actor a, int i, Actor? cause, Game? game = null)
    {
        a.Prostheses &= ~(1UL << i);
        if (a.CareWound?.Slot == i) a.CareWound = null;
        if (a.CareSlot == i) a.CareSlot = -1;
        a.Wounds.RemoveAll(w => w.Slot == i);
        if (a.BurnSlot == i) { a.Burning = 0; a.IgnitedBy = null; }
        if (i is >= 2 and <= 5 && End(a, i) is int end && end >= 0)
        {
            if (a.Hp[end] > 0)
            {
                a.Hp[end] = 0;
                Sever(a, end, cause, game);
            }
        }
        if (Vital(a, i) && Critical(a, i)) a.OrganSource = cause?.Id;
        PartRules.Changed(game, a, i, PartChange.Lost);
    }

    public static void RestoreAll(Actor a, Game? game = null)
    {
        if (!a.Alive) return;
        var repaired = Enumerable.Range(0, a.Hp.Length).Where(i => Missing(a, i) || Prosthetic(a, i)).ToArray();
        Array.Copy(a.MaxHp, a.Hp, a.Hp.Length);
        a.Prostheses = 0;
        a.OrganSource = null;
        a.Wounds.Clear();
        a.CareSlot = -1; a.CareWound = null;
        a.VitalLoss = 0;
        Sim.SyncVitality(a);
        foreach (int i in repaired) PartRules.Changed(game, a, i, PartChange.Regrown);
    }

    public static int Regrow(Actor a, Game? game = null)
    {
        if (!a.Alive) return -1;
        int i = Urgent(a).FirstOrDefault(slot => Missing(a, slot), -1);
        if (i < 0) i = Enumerable.Range(0, a.Hp.Length).FirstOrDefault(slot => Prosthetic(a, slot), -1);
        if (i < 0) return -1;
        int root = Attachment(a, i);
        if (root is >= 2 and <= 5 && (Missing(a, root) || Prosthetic(a, root)) && End(a, root) == i) i = root;
        Restore(a, i, false, game);
        if (i is >= 2 and <= 5 && End(a, i) is int end && end >= 0 && (Missing(a, end) || Prosthetic(a, end))) Restore(a, end, false, game);
        if (!Failing(a)) a.OrganSource = null;
        return i;
    }

    public static bool Wings(Actor a) => !Lost(a, BodySlot.LeftWing) && !Lost(a, BodySlot.RightWing);

    public static int Sight(Actor a)
    {
        if (a.Parts == null) return 20;
        int total = 0, lost = 0;
        for (int i = 6; i < a.Parts.Length; i++)
            if (a.Parts[i] is BodySlot.LeftEye or BodySlot.RightEye or BodySlot.LeftSensor or BodySlot.RightSensor)
            {
                total++;
                if (a.Hp[i] == 0) lost++;
            }
        return lost == 0 ? 20 : lost == total ? 1 : 10;
    }

    public static int MissingPair(Actor a, BodySlot left, BodySlot right) => (Lost(a, left) ? 1 : 0) + (Lost(a, right) ? 1 : 0);

    public static int Movement(Actor a)
    {
        int penalty = 0;
        if (a.MindLimb == 0)
            for (int i = 4; i < 6; i++) penalty += Missing(a, i) ? 28 : Missing(a, End(a, i)) ? 16 : 0;
        if (Lost(a, BodySlot.Spine)) penalty += 45;
        return penalty + 12 * MissingPair(a, BodySlot.LeftLung, BodySlot.RightLung);
    }
}
