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
        (i == 1 || i >= 0 && (i == a.BrainSlot || i == a.NeckSlot));

    public static bool Vital(Actor a, int i) => a.HeadOnly ? i == 0 : Kind(a, i) is BodySlot.Head or BodySlot.Core or BodySlot.Brain or BodySlot.Neck
        or BodySlot.Heart or BodySlot.Liver or BodySlot.Pump or BodySlot.Filter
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

    public static IEnumerable<int> Harvest(Actor a) => Enumerable.Range(0, a.Hp.Length)
        .Where(i => a.Hp[i] > 0 && Kind(a, i) is BodySlot.Brain or BodySlot.Heart or BodySlot.Liver or BodySlot.LeftLung
            or BodySlot.RightLung or BodySlot.LeftKidney or BodySlot.RightKidney or BodySlot.Stomach or BodySlot.Gut
            or BodySlot.Pump or BodySlot.Filter or BodySlot.Gland);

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
            when a.HeadOnly => "不死の骸。頭を破壊されるまで生き続ける",
        BodySlot.Head or BodySlot.Core or BodySlot.Brain or BodySlot.Neck => "失うと即死",
        BodySlot.LeftEye or BodySlot.RightEye or BodySlot.LeftSensor or BodySlot.RightSensor => "視界が狭まり、全て失うと周囲1マスのみ",
        BodySlot.Heart or BodySlot.Liver or BodySlot.Pump or BodySlot.Filter => a.HasVitality ? "欠損中は全体HPが急減。0で死亡" : "欠損中は中心部のHPが急減",
        BodySlot.LeftLung or BodySlot.RightLung => a.HeadOnly ? "速度低下" : "速度低下。両方失うと生命の危機",
        BodySlot.LeftKidney or BodySlot.RightKidney => a.HeadOnly ? "毒耐性低下" : "毒耐性低下。両方失うと生命の危機",
        BodySlot.LeftWing or BodySlot.RightWing => "片翼でも失うと飛行不能",
        BodySlot.LeftEar or BodySlot.RightEar => "回避率低下",


        BodySlot.Spine => "移動速度と回避率が大きく低下",
        BodySlot.Stomach or BodySlot.Gut => "空腹が進みやすくなる",
        BodySlot.LeftHand or BodySlot.RightHand or BodySlot.LeftArm or BodySlot.RightArm when a.Parts?.Contains(BodySlot.LeftHand) == true =>
            "命中率低下。この手の武器や盾を落とし、両手武器と弓が使えなくなる",
        BodySlot.LeftArm or BodySlot.RightArm => "命中率低下",
        BodySlot.Shell => "防御力低下",
        BodySlot.Gland => "特技の威力低下",
        BodySlot.Tail => "回避率低下",
        _ => "速度と回避率低下"
    };

    public static int Surface(Actor a, int i) => a.PartParents?[i] is >= 0 and var parent ? parent : i;

    public static int Region(Actor a, int i) => ArmorRegion(a, Surface(a, i));

    static int ArmorRegion(Actor a, int i) => i is >= 0 and < 6 ? i : Kind(a, i) switch
    {
        BodySlot.Brain or BodySlot.LeftEye or BodySlot.RightEye or BodySlot.LeftSensor or BodySlot.RightSensor
            or BodySlot.Neck or BodySlot.LeftEar or BodySlot.RightEar => 0,
        BodySlot.LeftHand or BodySlot.LeftWing => 2,
        BodySlot.RightHand or BodySlot.RightWing => 3,
        BodySlot.LeftFoot => 4,
        BodySlot.RightFoot => 5,
        _ => 1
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

    static void Restore(Actor a, int i, bool artificial)
    {
        if (i < 0) return;
        if (artificial) a.Prostheses |= 1UL << i;
        else a.Prostheses &= ~(1UL << i);
        a.Hp[i] = a.MaxHp[i];
        a.Wounds.RemoveAll(w => w.Slot == i);
    }

    public static bool Fit(Actor a, int slot)
    {
        if (!CanFit(a, slot)) return false;
        if (Missing(a, slot)) Restore(a, slot, true);
        int end = End(a, slot);
        if (Missing(a, end)) Restore(a, end, true);
        return true;
    }

    internal static void Sever(Actor a, int i, Actor? cause)
    {
        a.Prostheses &= ~(1UL << i);
        if (a.CareWound?.Slot == i) a.CareWound = null;
        if (a.CareSlot == i) a.CareSlot = -1;
        a.Wounds.RemoveAll(w => w.Slot == i);
        if (a.BurnSlot == i) { a.Burning = 0; a.IgnitedBy = null; }
        if (i is >= 2 and <= 5 && End(a, i) is int end && end >= 0)
        {
            a.Hp[end] = 0;
            Sever(a, end, cause);
        }
        if (Vital(a, i) && Critical(a, i)) a.OrganSource = cause?.Id;
    }

    public static void RestoreAll(Actor a)
    {
        if (!a.Alive) return;
        Array.Copy(a.MaxHp, a.Hp, a.Hp.Length);
        a.Prostheses = 0;
        a.OrganSource = null;
        a.Wounds.Clear();
        a.CareSlot = -1; a.CareWound = null;
        a.VitalLoss = 0;
        Sim.SyncVitality(a);
    }

    public static int Regrow(Actor a)
    {
        if (!a.Alive) return -1;
        int i = Urgent(a).FirstOrDefault(slot => Missing(a, slot), -1);
        if (i < 0) i = Enumerable.Range(0, a.Hp.Length).FirstOrDefault(slot => Prosthetic(a, slot), -1);
        if (i < 0) return -1;
        int root = Region(a, i);
        if (root is >= 2 and <= 5 && (Missing(a, root) || Prosthetic(a, root)) && End(a, root) == i) i = root;
        Restore(a, i, false);
        if (i is >= 2 and <= 5 && End(a, i) is int end && end >= 0 && (Missing(a, end) || Prosthetic(a, end))) Restore(a, end, false);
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
