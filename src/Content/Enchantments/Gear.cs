using System.Xml.Linq;

namespace Resanagia;

public enum WearSlot { MainHand, OffHand, Shield, Head, Body, Arms, Legs, Feet, Ring, LeftRing, Neck, Pet }
public enum AffixKind { Bonus, Resist, Slayer, Burst, Stat, Sense, Skill }
public sealed record GearEffect(AffixKind Kind, string Target, int Value, bool Special = false, bool Whole = false, int Chance = 0);

public partial class Actor
{
    public Dictionary<WearSlot, Item> OtherGear = [];
    public Dictionary<string, int> WeaponUses = [];
}

public partial class Item
{
    // Generated effects are immutable, so a workshop copy cannot change the template.
    public GearEffect[] Affixes = [];
}

internal enum WeaponStyle { Blade, Blunt, Bow }

internal static class Gear
{
    sealed record Shape(WearSlot Slot, int Hands, WeaponStyle Style, int Range);
    sealed record Count(int Min, int Max, int SpecialMin, int SpecialMax);
    sealed record Pattern(AffixKind Kind, string Target, int Min, int Max, int Weight, bool Whole, int Chance,
        Essence? Shared, string? ItemName);
    static readonly Dictionary<string, Shape> shapes = [];
    static readonly Dictionary<Rarity, Count> counts = [];
    static Pattern[] normal = [], special = [];
    static readonly string[] bonuses = ["攻撃", "防御", "命中", "回避", "速度", "再生", "魔力", SpellAmplification.Target];

    public static void Load()
    {
        shapes.Clear();
        foreach (var e in XmlData.Root("Weapons.xml", "Weapons").Elements())
        {
            var style = e.Choice<WeaponStyle>("style");
            int hands = e.Number("hands", 1, 2);
            if (e.Attribute("slot") != null || (style == WeaponStyle.Bow && hands != 2) ||
                (style != WeaponStyle.Bow && e.Attribute("range") != null))
                throw e.Error("武器に slot は使えません。弓だけに range を指定し、両手持ちにしてください。");
            shapes.Add(e.Required("id"), new(WearSlot.MainHand, hands, style,
                style == WeaponStyle.Bow ? e.Number("range", 2, 20) : 1));
        }
        foreach (var e in XmlData.Root("Armor.xml", "Armors").Elements())
        {
            var slot = e.Choice<WearSlot>("slot");
            if (slot is WearSlot.MainHand or WearSlot.OffHand or WearSlot.LeftRing ||
                e.Attribute("style") != null || e.Attribute("hands") != null || e.Attribute("range") != null)
                throw e.Error("防具の slot が不正か、武器専用の属性が含まれています。");
            shapes.Add(e.Required("id"), new(slot, 0, WeaponStyle.Blunt, 0));
        }
        if (!shapes.Values.Any(s => s.Slot == WearSlot.MainHand && s.Style != WeaponStyle.Bow) ||
            !shapes.Values.Any(s => s.Slot == WearSlot.Body))
            throw new InvalidDataException("初期装備には Weapons.xml に弓以外の武器、Armor.xml に胴防具が必要です。");
        LoadEnchantments(XmlData.Root("Enchantments.xml", "Enchantments"));
    }

    internal static void LoadEnchantments(XElement root)
    {
        root.Only();
        counts.Clear();
        normal = special = [];
        HashSet<string> ids = [];
        foreach (var e in root.Elements())
        {
            if (e.Name == "Count" && !e.HasElements)
            {
                e.Only("rarity", "normalMin", "normalMax", "specialMin", "specialMax");
                var rarity = e.Choice<Rarity>("rarity");
                int min = e.Number("normalMin", 1, 20), specialMin = e.Number("specialMin", rarity == Rarity.Unique ? 1 : 0, 10);
                var count = new Count(min, e.Number("normalMax", min, 20), specialMin, e.Number("specialMax", specialMin, 10));
                if ((rarity != Rarity.Unique && count.SpecialMax > 0) || !counts.TryAdd(rarity, count))
                    throw e.Error("希少度が重複しているか、通常品に専用効果が指定されています。");
            }
            else if (e.Name == "Normal" && normal.Length == 0) normal = ReadPool(e, ids);
            else if (e.Name == "Special" && special.Length == 0) special = ReadPool(e, ids);
            else throw e.Error("Count、Normal、Special 以外の要素か、重複する設定です。");
        }
        if (counts.Count != Enum.GetValues<Rarity>().Length || normal.Length == 0 || special.Length == 0)
            throw root.Error("全希少度の個数と通常・専用効果の候補が必要です。");
    }

    static Pattern[] ReadPool(XElement pool, HashSet<string> ids)
    {
        pool.Only();
        List<Pattern> result = [];
        foreach (var e in pool.Elements())
        {
            if (e.HasElements || !Enum.TryParse<AffixKind>(e.Name.ToString(), out var kind))
                throw e.Error("未知の付与効果です。");
            e.Only("target", "min", "max", "weight", "chance", "whole", "id", "itemName");
            string? itemName = e.IfPresent("itemName");
            if (e.IfPresent("id") is { } key)
            {
                if (!ids.Add(key)) throw e.Error($"付与効果の ID「{key}」が重複しています。", "id");
                if (itemName != null) itemName = Loc.Xml("Enchantments", key, "itemName", itemName);
            }
            string target = e.Required("target");
            Essence? shared = kind == AffixKind.Burst && SharedEffects.Skill(target, out var id) ? id : null;
            int min = e.Number("min", -100, 100), max = e.Number("max", min, 100);
            if ((min <= 0 && max >= 0) || (kind is AffixKind.Burst or AffixKind.Slayer && min < 1))
                throw e.Error("値を正か負のどちらかに揃えてください。追加攻撃は正の値に限ります。");
            if (kind == AffixKind.Sense && (target is not ("赤外線" or "テレパシー") || min < 1 || max > 20))
                throw e.Error("Sense は赤外線かテレパシーを指定し、看破距離を 1～20 歩にしてください。");
            if (kind == AffixKind.Bonus && !bonuses.Contains(target) ||
                kind == AffixKind.Stat && !Enum.IsDefined(typeof(Stat), target) ||
                kind == AffixKind.Skill && !SkillDefinitions.Has(target) ||
                kind is AffixKind.Resist or AffixKind.Burst && shared == null && !ElementData.Names.Contains(target) ||
                kind == AffixKind.Slayer && !CreatureDefinitions.Enemies.Any(c => c.Name == target) &&
                    !Family.HasRace(target) &&
                    !CreatureDefinitions.Wildlife.SelectMany(row => row).Any(c => c.Name == target))
                throw e.Error($"未定義の対象「{target}」です。");
            if ((kind != AffixKind.Resist && e.Attribute("whole") != null) ||
                (kind != AffixKind.Burst && e.Attribute("chance") != null) ||
                (kind == AffixKind.Resist && (min < -20 || max > 20)))
                throw e.Error("whole は耐性のみ、chance は追加発動のみです。耐性は −20 ～ 20 です。");
            if (shared is { } effect && !SharedEffects.Allows(effect, EffectSource.Other)) continue;
            result.Add(new(kind, target, min, max, e.Number("weight", 1, 1000), e.Flag("whole"),
                kind == AffixKind.Burst ? e.Number("chance", 1, 100) : 0, shared, itemName));
        }
        if (!result.Any(p => p.Min > 0)) throw pool.Error("正の付与効果が必要です。");
        return result.ToArray();
    }

    static string Prefix(GearEffect effect, int level)
    {
        // Stat rolls are scaled after generation. Match the XML range before the level bonus.
        int roll = effect.Value - (effect.Kind == AffixKind.Stat && effect.Value > 0 ? level / 50 : 0);
        Pattern? match = null;
        foreach (var p in effect.Special ? special : normal)
        {
            if (p.Kind != effect.Kind || p.Target != effect.Target || p.Whole != effect.Whole ||
                Math.Sign(p.Min) != Math.Sign(effect.Value)) continue;
            match ??= p;
            if (roll < p.Min || roll > p.Max || p.Chance != effect.Chance) continue;
            match = p;
            break;
        }
        if (match?.ItemName is { } name) return name;
        if (effect.Kind == AffixKind.Burst && SharedEffects.Skill(effect.Target, out var id))
            return ItemPrefixes.Effect(id);
        string target = effect.Kind == AffixKind.Skill ? SkillLabel(effect.Target) : Loc.Label(effect.Target);
        return effect.Kind switch
        {
            AffixKind.Resist => Loc.T(effect.Value > 0 ? "Gear.Resistance" : "Gear.Weakness", target),
            AffixKind.Slayer => Loc.T("Gear.Slayer", target),
            _ => effect.Value < 0 ? Loc.T("Gear.Decrease", target) : target
        };
    }

    internal static IEnumerable<string> Prefixes(Item item)
    {
        // Keep one short name per resistance even though details show both scopes.
        var groups = item.Affixes.GroupBy(f => (f.Kind, f.Target))
            .Select(g => (Effects: g, Total: g.Sum(f => f.Value)))
            .Where(g => g.Total != 0)
            .OrderByDescending(g => g.Effects.Key.Kind switch
            {
                AffixKind.Burst or AffixKind.Slayer => 3,
                AffixKind.Sense => 2,
                AffixKind.Resist => 1,
                _ => 0
            })
            .ThenByDescending(g => g.Effects.Any(f => f.Whole))
            .ThenByDescending(g => Math.Abs(g.Total));
        foreach (var (effects, total) in groups)
        {
            var dominant = effects.Where(f => Math.Sign(f.Value) == Math.Sign(total))
                .MaxBy(f => (f.Special, f.Whole, Math.Abs(f.Value)))!;
            yield return Prefix(dominant, item.Level);
        }
    }

    // Keep equipment draws independent from the historical and combat random stream.
    public static void Enchant(Game g, Item item)
    {
        if (item.Kind is not (Kind.Weapon or Kind.Armor)) return;
        var rng = new Random(unchecked(g.Seed * 397 ^ item.Id * 7919 ^ item.Year));
        var count = counts[item.Rarity];
        List<GearEffect> affixes = [];
        void Draw(Pattern[] pool, bool first, bool unique)
        {
            // Admission precedes weighted selection and never replaces the on-hit roll.
            // A pool made entirely of gated effects may need another admission pass.
            Pattern[] eligible;
            do
            {
                eligible = pool.Where(p => (!first || p.Min > 0) &&
                    !affixes.Any(f => p.Kind == f.Kind && p.Target == f.Target && Math.Sign(p.Min) != Math.Sign(f.Value)) &&
                    (p.Shared is not { } id || SharedEffects.Admitted(id, rng.Next(100)))).ToArray();
            } while (eligible.Length == 0);
            int choice = rng.Next(eligible.Sum(p => p.Weight));
            var rolled = eligible.First(p => (choice -= p.Weight) < 0);
            affixes.Add(new(rolled.Kind, rolled.Target, rng.Next(rolled.Min, rolled.Max + 1), unique, rolled.Whole, rolled.Chance));
        }
        int ordinary = rng.Next(count.Min, count.Max + 1);
        int exclusive = count.SpecialMax > 0 ? rng.Next(count.SpecialMin, count.SpecialMax + 1) : 0;
        // Grant one benefit from each pool before allowing any penalties.
        // Otherwise even a valid XML pool with one benefit could become ineligible.
        for (int i = 0; i < Math.Max(ordinary, exclusive); i++)
        {
            if (i < ordinary) Draw(normal, i == 0, false);
            if (i < exclusive) Draw(special, i == 0, true);
        }
        item.Affixes = affixes.ToArray();
        ItemLevels.ScaleAffixes(item, 1);
    }

    public static bool Starter(string id) => shapes.TryGetValue(id, out var s) &&
        (s.Slot == WearSlot.Body || s.Slot == WearSlot.MainHand && s.Style != WeaponStyle.Bow);

    public static WearSlot Slot(Item item) => shapes.TryGetValue(item.BaseId, out var shape) ? shape.Slot :
        item.Kind == Kind.Weapon ? WearSlot.MainHand : WearSlot.Body;
    public static bool Bow(Item item) => shapes.TryGetValue(item.BaseId, out var s) && s.Style == WeaponStyle.Bow;
    public static bool TwoHands(Item? item) => item != null && shapes.TryGetValue(item.BaseId, out var s) && s.Hands == 2;
    public static int Range(Item? item) => item is { Durability: > 0 } && shapes.TryGetValue(item.BaseId, out var s) ? s.Range : 0;
    public static bool Cuts(Item? item) => item is { Durability: > 0 } && shapes.TryGetValue(item.BaseId, out var s) && s.Style != WeaponStyle.Blunt;

    public static WearSlot PreferredSlot(Actor a, Item item) => Slot(item) switch
    {
        WearSlot.MainHand when !TwoHands(item) && !Hands.Right(a) && Hands.Left(a) => WearSlot.OffHand,
        WearSlot.Ring when At(a, WearSlot.Ring) != null && At(a, WearSlot.LeftRing) == null => WearSlot.LeftRing,
        var slot => slot
    };

    public static string Label(WearSlot slot) => slot switch
    {
        WearSlot.MainHand => Loc.T("Text.Gear.Label.01"),
        WearSlot.OffHand => Loc.T("Text.Gear.Label.02"),
        WearSlot.Shield => Loc.T("Text.Gear.Label.03"),
        WearSlot.Head => Loc.T("Text.Gear.Label.04"),
        WearSlot.Body => Loc.T("Text.Gear.Label.05"),
        WearSlot.Arms => Loc.T("Text.Gear.Label.06"),
        WearSlot.Legs => Loc.T("Text.Gear.Label.07"),
        WearSlot.Feet => Loc.T("Text.Gear.Label.08"),
        WearSlot.Ring => Loc.T("Text.Gear.Label.09"),
        WearSlot.LeftRing => Loc.T("Text.Gear.Label.10"),
        WearSlot.Neck => Loc.T("Text.Gear.Label.11"),
        _ => Loc.T("Text.Gear.Label.12")
    };

    public static Item? At(Actor a, WearSlot slot) => slot switch
    {
        WearSlot.MainHand => a.Weapon,
        WearSlot.Body => a.Armor,
        _ => a.OtherGear.GetValueOrDefault(slot)
    };

    public static void Set(Actor a, WearSlot slot, Item? item)
    {
        if (slot == WearSlot.Shield && a.GuardTurns > 0 && item?.Id != a.GuardShieldId)
            a.GuardTurns = 0;
        if (slot == WearSlot.MainHand) a.Weapon = item;
        else if (slot == WearSlot.Body) a.Armor = item;
        else if (item == null) a.OtherGear.Remove(slot);
        else a.OtherGear[slot] = item;
    }

    public static WearSlot WornAt(Actor a, Item item)
    {
        if (At(a, WearSlot.OffHand) == item) return WearSlot.OffHand;
        if (At(a, WearSlot.LeftRing) == item) return WearSlot.LeftRing;
        return Slot(item);
    }

    public static string SlotLabel(Actor a, Item item) => TwoHands(item) ? Loc.T("Text.Gear.SlotLabel.01") : Label(WornAt(a, item));
    public static IEnumerable<Item> Equipped(Actor a)
    {
        if (a.Weapon != null) yield return a.Weapon;
        if (a.Armor != null) yield return a.Armor;
        foreach (var item in a.OtherGear.Values) yield return item;
    }

    public static string Details(Item item, bool includeStrikes = true)
    {
        if (!item.Identified || item.Kind is not (Kind.Weapon or Kind.Armor)) return "";
        string usage = item.Kind == Kind.Weapon && shapes.TryGetValue(item.BaseId, out var shape)
            ? (shape.Hands == 2 ? Loc.T("Text.Gear.Details.01") : Loc.T("Text.Gear.Details.02")) + (shape.Style switch
            {
                WeaponStyle.Bow => Loc.T("Text.Gear.Details.03", shape.Range),
                WeaponStyle.Blade => Loc.T("Text.Gear.Details.04"),
                _ => Loc.T("Text.Gear.Details.05")
            })
            : Slot(item) == WearSlot.Ring ? Loc.T("Text.Gear.Details.06") : Label(Slot(item));
        int specials = item.Affixes.Count(f => f.Special);
        List<string> lines = [Loc.T("Text.Gear.Details.07", usage, item.Affixes.Length - specials) + (specials == 0 ? "" : Loc.T("Text.Gear.Details.08", specials))];
        if (item.Kind == Kind.Armor)
            lines.Add(Loc.T("ItemPage.Warmth", item.Durability > 0 ? Society.Protection(item) : 0));
        var (stat, amount) = ItemLevels.Attribute(item);
        if (amount > 0)
            lines.Add(Loc.T("Gear.LevelBonus", BonusLabel(item.Kind == Kind.Weapon ? "攻撃" : "防御"),
                ItemLevels.PowerBonus(item), Stats.Label(stat), amount));
        foreach (var sense in item.Affixes.Where(f => f.Kind == AffixKind.Sense).GroupBy(f => f.Target))
            lines.Add(Loc.T("Gear.Detection", Loc.T(sense.Key == "赤外線" ? "Gear.Infrared" : "Gear.Telepathy"),
                Math.Min(20, sense.Sum(f => f.Value))));

        // The same target can mean spell power (Bonus) or the magic attribute (Stat).
        // Likewise, show only the local contribution here, not local + whole body.
        var modifiers = item.Affixes.Where(f => f.Kind is AffixKind.Bonus or AffixKind.Stat)
            .GroupBy(f => (f.Kind, f.Target))
            .OrderBy(g => g.Key.Kind == AffixKind.Bonus ? Array.IndexOf(bonuses, g.Key.Target) : bonuses.Length)
            .ToArray();
        if (modifiers.Length > 0) lines.Add(Loc.T("Gear.Modifiers"));
        foreach (var group in modifiers)
        {
            var (kind, target) = group.Key;
            string name = kind == AffixKind.Stat && Enum.TryParse<Stat>(target, out var attribute)
                ? Stats.Label(attribute) : BonusLabel(target);
            string unit = target == SpellAmplification.Target ? "%" : "";
            lines.Add($"{name} {group.Sum(f => f.Value):+0;-0;±0}{unit}");
        }
        foreach (var scope in item.Affixes.Where(f => f.Kind == AffixKind.Resist).GroupBy(f => f.Whole).OrderBy(g => g.Key))
        {
            lines.Add(Loc.T(scope.Key ? "Gear.WholeResist" : "Gear.LocalResist"));
            foreach (var group in scope.GroupBy(f => f.Target))
                lines.Add($"{Loc.Xml("Elements", group.Key, "name", group.Key)} {group.Sum(f => f.Value):+0;-0;±0}");
        }
        if (includeStrikes)
            lines.AddRange(item.Affixes.Where(f => f.Kind is AffixKind.Slayer or AffixKind.Burst).Select(StrikeText));
        return string.Join("\n", lines);
    }

    internal static string StrikeText(GearEffect effect)
    {
        if (effect.Kind == AffixKind.Slayer)
            return Loc.T("ItemPage.Slayer", Loc.Label(effect.Target), effect.Value);
        string name = effect.Target == "火炎" ? Loc.T("ItemPage.Pillar") : SharedEffects.SkillName(effect.Target);
        return Loc.T("ItemPage.Burst", Loc.T("ItemPage.Power", effect.Value, Loc.Label(name)), effect.Chance);
    }

    internal static string SkillLabel(string key)
    {
        string label = SkillDefinitions.Label(key);
        string suffix = Loc.T("ItemPage.SkillSuffix");
        return label.EndsWith(suffix, StringComparison.Ordinal) ? label : label + suffix;
    }

    internal static int SkillBonus(Actor actor, string key)
    {
        // Skill checks are frequent even for wildlife with no equipment.
        if (actor.Weapon == null && actor.Armor == null && actor.OtherGear.Count == 0) return 0;
        int bonus = 0;
        foreach (var item in Equipped(actor))
            if (item.Durability > 0)
                foreach (var effect in item.Affixes)
                    if (effect.Kind == AffixKind.Skill && effect.Target == key) bonus += effect.Value;
        return bonus;
    }

    internal static string BonusLabel(string target) => target switch
    {
        "攻撃" => Loc.T("Text.Gear.Details.09"),
        "防御" => Loc.T("Text.Gear.Details.10"),
        "命中" => Loc.T("Gear.Accuracy"),
        "回避" => Loc.T("Gear.Evasion"),
        "速度" => Loc.T("UI.Sidebar.Speed"),
        "再生" => Loc.T("Gear.Regen"),
        "魔力" => Loc.T("Gear.SpellPower"),
        SpellAmplification.Target => Loc.T("Gear.CastAmplification"),
        _ => Loc.Label(target)
    };
}
