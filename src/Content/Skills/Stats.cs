namespace Resanagia;

internal enum Stat { 筋力, 耐久, 器用, 知力, 魔力, 魅力 }

public partial class Actor
{
    // Values belong to this individual. An heir keeps their own training.
    public int[] Attributes = [10, 10, 10, 10, 10, 10];
    public int[] AttributeXp = new int[6];
    public int[]? MutationBonus;
    public int[]? HpAdjustments;
    public int MpAdjustment;
}

internal static class Stats
{
    public static readonly Stat[] All = Enum.GetValues<Stat>();
    public const int Threshold = 100;

    internal static string Label(Stat stat) => stat switch
    {
        Stat.筋力 => Loc.T("UI.Stat.Strength"),
        Stat.耐久 => Loc.T("UI.Stat.Endurance"),
        Stat.器用 => Loc.T("UI.Stat.Dexterity"),
        Stat.知力 => Loc.T("UI.Stat.Intellect"),
        Stat.魔力 => Loc.T("UI.Stat.Magic"),
        Stat.魅力 => Loc.T("UI.Stat.Charisma"),
        _ => stat.ToString()
    };

    public static int Base(Actor a, Stat stat) => a.Attributes[(int)stat];
    public static int Xp(Actor a, Stat stat) => a.AttributeXp[(int)stat];
    public static int Mutation(Actor a, Stat stat) => a.MutationBonus?[(int)stat] ?? 0;
    static int Contribution(Item item, Stat stat, string name)
    {
        if (item.Durability <= 0) return 0;
        var bonus = ItemLevels.Attribute(item);
        int sum = stat == bonus.Stat ? bonus.Amount : 0;
        foreach (var effect in item.Affixes)
            if (effect.Kind == AffixKind.Stat && effect.Target == name) sum += effect.Value;
        return sum;
    }

    public static int Equipment(Actor a, Stat stat)
    {
        if (a.Weapon == null && a.Armor == null && a.OtherGear.Count == 0) return 0;
        int sum = 0;
        string name = stat.ToString();
        foreach (var item in Gear.Equipped(a)) sum += Contribution(item, stat, name);
        return sum;
    }
    static int Raw(Actor a, Stat stat) => Base(a, stat) + Mutation(a, stat) + Equipment(a, stat) + Faiths.Attribute(a, stat) +
        (a.Passives.Count == 0 ? 0 : Passives.Bonus(a, PassiveKind.Stat, stat.ToString()));
    public static int Value(Actor a, Stat stat) => Math.Max(1, Raw(a, stat));
    public static int Delta(Actor a, Stat stat) => Value(a, stat) - 10;
    static int CombatBonus(Stat stat, int raw) => (Math.Max(1, raw) - 10) / (stat == Stat.筋力 ? 2 : 3);
    public static int Attack(Actor a) => CombatBonus(Stat.筋力, Raw(a, Stat.筋力));
    public static int Defense(Actor a) => CombatBonus(Stat.耐久, Raw(a, Stat.耐久));

    // Compare the same character with and without this item's attributes,
    // retaining rounding and stat floors. Never equip an item for a preview.
    internal static int CombatContribution(Actor a, Item item, Stat stat)
    {
        int gain = Contribution(item, stat, stat.ToString());
        if (gain == 0) return 0;
        int before = Raw(a, stat) - (Gear.Equipped(a).Contains(item) ? gain : 0);
        return CombatBonus(stat, before + gain) - CombatBonus(stat, before);
    }

    // Called only after the underlying body HP and MP have been assigned.
    public static void Initialize(Actor a, int[] values)
    {
        a.Attributes = (int[])values.Clone();
        a.MpAdjustment = 0;
        a.HpAdjustments = null;
        Refresh(a, true);
    }

    public static void Wild(Actor a)
    {
        // Preserve the anatomical HP and mana of individually defined wild species.
        a.Attributes[(int)Stat.筋力] = Math.Clamp(10 + (a.Attack - 7) / 2, 7, 16);
        a.Attributes[(int)Stat.器用] = Math.Clamp(10 + (a.Speed - 100) / 15, 7, 13);
        a.Attributes[(int)Stat.魅力] = a.Role == Role.Animal ? 8 : 6;
    }

    public static void Gain(Game g, Actor a, Stat stat, int xp)
    {
        if (!a.Alive || xp <= 0) return;
        if (a == g.Player)
        {
            xp = Difficulty.Experience(g, a, "Stat:" + stat, xp, true);
            if (xp <= 0) return;
        }
        int i = (int)stat;
        int sum = a.AttributeXp[i] + xp;
        a.AttributeXp[i] = sum % Threshold;
        if (sum < Threshold) return;
        int before = a.Attributes[i];
        a.Attributes[i] += sum / Threshold;
        if (stat is Stat.耐久 or Stat.魔力 or Stat.知力) Refresh(a);
        if (a == g.Player || a.Companion)
            g.Log(Loc.T("Log.Stats.Gain.02", (a == g.Player ? Loc.T("Log.Stats.Gain.01") : a.DisplayName(g)), stat) +
                (CreatureLore.Certain(g, a) ? $"  {before} → {a.Attributes[i]}" : Loc.T("Log.Stats.Gain.03")));
    }

    public static void Mutate(Actor a, Stat stat, int delta)
    {
        a.MutationBonus ??= new int[6];
        a.MutationBonus[(int)stat] += delta;
        Refresh(a);
    }

    // Subtract only the adjustment previously applied. This preserves body mutations,
    // including in cases where the minimum maximum-HP clamp was reached.
    public static void Refresh(Actor a, bool starting = false)
    {
        int endurance = Delta(a, Stat.耐久);
        if (endurance != 0 || a.HpAdjustments != null)
        {
            var prior = a.HpAdjustments ??= new int[a.Hp.Length];
            for (int i = 0; i < a.Hp.Length; i++)
            {
                int anatomy = a.MaxHp[i] - prior[i];
                int max = Math.Max(1, anatomy + endurance * (i == 1 ? 2 : 1));
                int missing = a.MaxHp[i] - a.Hp[i];
                // Wounds can exceed the reduced maximum. Keep their full severity
                // so swapping equipment at 1 HP cannot heal the wearer.
                int injured = 0;
                foreach (var wound in a.Wounds)
                    if (wound.Slot == i) injured += wound.Loss;
                int floor = a.Hp[i] > 0 ? 1 : 0;
                a.Hp[i] = floor == 0 ? 0 : starting ? max : Math.Clamp(max - Math.Max(missing, injured), floor, max);
                prior[i] = max - anatomy;
                a.MaxHp[i] = max;
            }
        }
        Sim.SyncVitality(a);
        int baseMana = a.MaxMp - a.MpAdjustment;
        a.MaxMp = Math.Max(0, baseMana + 2 * Delta(a, Stat.魔力) + Delta(a, Stat.知力));
        a.MpAdjustment = a.MaxMp - baseMana;
        a.Mp = starting ? a.MaxMp : Math.Min(a.MaxMp, a.Mp);
    }
}
