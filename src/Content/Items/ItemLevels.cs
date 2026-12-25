namespace Resanagia;

public partial class Item
{
    public int Level { get; set => field = ItemLevels.Clamp(value); } = 1;
}

public partial class Actor
{
    public int Level { get; set => field = ItemLevels.Clamp(value); } = 1;
}

internal static class ItemLevels
{
    public const int MaxLevel = 200, DragonLevel = 50;
    public static int Clamp(int level) => Math.Clamp(level, 1, MaxLevel);

    // Power includes the level bonus. Keep material, rarity, discoveries and other
    // changes intact when applying a new level to a finished item or its copy.
    public static int PowerBonus(Item item) => item.Kind switch
    {
        Kind.Weapon => item.Level / 10,
        Kind.Armor => item.Level / 15,
        Kind.Wand => item.Level / 35,
        _ => 0
    };

    public static void Apply(Item item, int level)
    {
        int previous = PowerBonus(item), oldLevel = item.Level;
        item.Level = level;
        item.Power += PowerBonus(item) - previous;
        ScaleAffixes(item, oldLevel);
    }

    public static void ScaleAffixes(Item item, int oldLevel)
    {
        int delta = item.Level / 50 - oldLevel / 50;
        if (delta == 0 || item.Kind is not (Kind.Weapon or Kind.Armor)) return;
        // MakeCopy initially shares the template's array. Never edit it in place.
        item.Affixes = item.Affixes.Select(e => e.Kind == AffixKind.Stat && e.Value > 0
            ? e with { Value = e.Value + delta } : e).ToArray();
    }

    // This intrinsic bonus is separate from the fixed number of enchantments.
    public static (Stat Stat, int Amount) Attribute(Item item)
    {
        if (item.Level < 10) return (default, 0);
        Stat stat = Gear.Slot(item) switch
        {
            WearSlot.MainHand when item.BaseId == "staff" => Stat.魔力,
            WearSlot.MainHand when item.BaseId == "dagger" || Gear.Bow(item) => Stat.器用,
            WearSlot.MainHand => Stat.筋力,
            WearSlot.Arms or WearSlot.Feet => Stat.器用,
            WearSlot.Head => Stat.知力,
            WearSlot.Ring => Stat.魔力,
            WearSlot.Neck => Stat.魅力,
            _ => Stat.耐久
        };
        return (stat, 1 + (item.Level - 10) / 40);
    }

    public static int Floor(int danger) => Clamp(1 + Math.Max(0, danger - 1) * 3);

    public static void Merchandise(Actor trader, Item item)
    {
        if (item.Kind is Kind.Weapon or Kind.Armor or Kind.Potion or Kind.Book or Kind.Scroll or Kind.Wand)
            Apply(item, trader.Level + (int)item.Rarity * 4);
    }

    // A local draw prevents equipment choices from advancing the simulation RNG.
    public static void Spawn(Game g, Actor a, bool armed, CreatureDefinition? species = null)
    {
        var random = new Random(unchecked(g.Seed * 1999 + a.Id * 8191));
        var site = g.Site(a.SiteId);
        int floor = Floor((site?.Difficulty ?? 1) + Math.Max(0, Math.Abs(a.Z) - 1));
        a.Level = a.Role switch
        {
            Role.Boss => DragonLevel,
            Role.Giant or Role.Demon => floor + 12,
            Role.Monster when a.BandId == 0 => floor + random.Next(5),
            Role.Monster => random.Next(5, 11),
            Role.Beast or Role.Animal => Math.Max(1, a.Attack * 2 - 4),
            Role.Guard => floor + random.Next(12, 19),
            Role.Recruit => floor + random.Next(6, 13),
            Role.Merchant => floor + random.Next(5, 12),
            _ => floor + random.Next(1, 8)
        };
        if (a.IsBoss) a.Level += 10;
        if (site is { IsTown: false } && a.Role != Role.Boss) a.Level = site.BoundLevel(a.Level);
        if (!armed || g.Catalog.Count == 0) return;

        Item? Make(Kind kind)
        {
            var options = g.Catalog.Where(i => i.Kind == kind &&
                (species is { Archer: true } && kind == Kind.Weapon ? Gear.Bow(i) : Gear.Starter(i.BaseId)) &&
                i.Rarity != Rarity.Unique).ToArray();
            if (options.Length == 0) return null;
            int rank = Math.Min((int)Rarity.Legendary, a.Level / 35);
            int closest = options.Min(i => Math.Abs((int)i.Rarity - rank));
            var choices = options.Where(i => Math.Abs((int)i.Rarity - rank) == closest).ToArray();
            var pattern = choices[random.Next(choices.Length)];
            Item? item = null;
            if (site is { Primitive: true, IsTown: true } && a.CaravanId == 0 &&
                a.Role is Role.Resident or Role.Merchant or Role.Recruit or Role.Guard)
                item = Society.HuntingGear(g, site, a, kind, pattern.Rarity);
            if (item == null)
            {
                item = pattern.MakeCopy(g, true);
                Gear.Enchant(g, item);
            }
            Apply(item, a.Level);
            return item;
        }

        bool newWeapon = a.Weapon == null, newArmor = a.Armor == null;
        a.Weapon ??= Make(Kind.Weapon);
        if (newWeapon && a.Weapon != null && Gear.Bow(a.Weapon))
        {
            var arrows = Arrows.Make(g, random.Next(), species?.ArrowAttack ?? "");
            a.Bag.Add(arrows);
            a.QuiverId = arrows.Id;
        }
        a.Armor ??= Make(Kind.Armor);
        Stats.Refresh(a, true);
        if (newWeapon && a.Weapon != null) ModHooks.Equipment(g, a, a.Weapon, WearSlot.MainHand, true);
        if (newArmor && a.Armor != null) ModHooks.Equipment(g, a, a.Armor, WearSlot.Body, true);
    }
}
