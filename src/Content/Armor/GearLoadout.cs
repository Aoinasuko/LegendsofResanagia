namespace Resanagia;

public static partial class Society
{
    public static IEnumerable<Item> Equipped(Actor a) => Gear.Equipped(a);
    static bool Unarmed(Actor a) => a.Weapon == null && a.Armor == null && a.OtherGear.Count == 0;

    public static int Bonus(Actor a, string stat)
    {
        if (Unarmed(a)) return 0;
        int result = 0;
        foreach (var i in Equipped(a))
            if (i.Durability > 0)
                foreach (var f in i.Affixes)
                    if (f.Kind == AffixKind.Bonus && f.Target == stat) result += f.Value;
        return result;
    }

    // Slots 2 and 4 designate the left side, 3 and 5 the right side.
    // Feet and lower leg share armor coverage. A pet suit wraps its whole body.
    public static bool Covers(Actor a, Item item, int slot) =>
        slot >= 0 && slot < a.Hp.Length && (CoversRegion(a, item, AnatomyRules.Region(a, slot)) ||
            slot == a.NeckSlot && Gear.WornAt(a, item) == WearSlot.Neck);
    static bool CoversRegion(Actor a, Item item, int slot)
    {
        var worn = Gear.WornAt(a, item);
        return worn is WearSlot actual && (PartRules.Covers(actual, slot) ||
            actual == WearSlot.MainHand && slot == 2 && Gear.TwoHands(item));
    }

    static int ItemResistance(Item item, string element, bool local)
    {
        int result = 0;
        foreach (var effect in item.Affixes)
            if (effect.Kind == AffixKind.Resist && effect.Target == element && (local || effect.Whole))
                result += effect.Value;
        return result;
    }

    public static int ResistanceOf(Item item, string element) =>
        item.Durability <= 0 ? 0 : ItemResistance(item, element, true);

    public static int Resistance(Actor a, int slot, string element)
    {
        if (Unarmed(a)) return 0;
        int result = 0;
        foreach (var item in Equipped(a))
            if (item.Durability > 0) result += ItemResistance(item, element, Covers(a, item, slot));
        return result; // Clamp once, after innate weaknesses and spell wards have also been added.
    }

    internal static bool PetInReach(Game g, Actor pet) => pet.Alive && pet.Companion && pet.Role == Role.Animal &&
        g.Actors.Contains(pet) && pet.Distance(g.Player) <= 1;

    // Fit can also be checked before picking up or purchasing the item.
    internal static string? EquipRestriction(Game g, Item item, WearSlot slot, Actor? pet)
    {
        if (item.Durability <= 0) return Loc.T("Log.GearLoadout.Equip.02");
        WearSlot original = Gear.Slot(item);
        if (slot != original && !(original == WearSlot.Ring && slot == WearSlot.LeftRing) &&
            !(original == WearSlot.MainHand && slot == WearSlot.OffHand && !Gear.TwoHands(item)))
            return Loc.T("Log.GearLoadout.Equip.03");
        if (slot == WearSlot.Pet)
        {
            if (pet == null || !PetInReach(g, pet)) return Loc.T("Log.GearLoadout.Equip.04");
        }
        else if (pet != null) return Loc.T("Log.GearLoadout.Equip.05");
        return Hands.Conflict(pet ?? g.Player, slot, item);
    }

    public static bool Equip(Game g, Item item, WearSlot? requested = null, Actor? pet = null)
    {
        Actor p = g.Player, wearer = pet ?? p;
        if (Markets.Unpaid(item)) return Fail(g, Loc.T("Log.GearLoadout.Equip.01"));
        if (!p.Bag.Contains(item) || item.Kind is not (Kind.Weapon or Kind.Armor)) return false;
        WearSlot slot = requested ?? Gear.PreferredSlot(wearer, item);
        if (EquipRestriction(g, item, slot, pet) is { } reason) return Fail(g, reason);
        Item? old = Gear.At(wearer, slot);
        if (old != null && !CanCarry(p, [old], [item])) return Fail(g, Inventory.Full);
        p.Bag.Remove(item);
        if (old != null) p.ReceiveItem(old);
        Gear.Set(wearer, slot, item);
        p.RecordAcquisition(item);
        ItemKnowledge.Learn(g, item);
        Stats.Refresh(wearer);
        if (old != null) ModHooks.Equipment(g, wearer, old, slot, false);
        ModHooks.Equipment(g, wearer, item, slot, true);
        string where = pet == null ? Gear.SlotLabel(wearer, item) : pet.Name;
        g.Log(Loc.T("Log.GearLoadout.Equip.06", where, item.Label));
        return true;
    }

    public static bool Unequip(Game g, Item item, Actor? pet = null)
    {
        Actor p = g.Player, wearer = pet ?? p;
        if (pet != null && !PetInReach(g, pet)) return Fail(g, Loc.T("Log.GearLoadout.Unequip.01"));
        WearSlot slot = Gear.WornAt(wearer, item);
        if (Gear.At(wearer, slot) != item) return false;
        if (item.Cursed) return Fail(g, EquipmentCurse.Blocked(item));
        if (!CanCarry(p, [item])) return Fail(g, Inventory.Full);
        Gear.Set(wearer, slot, null);
        Stats.Refresh(wearer);
        p.ReceiveItem(item);
        ModHooks.Equipment(g, wearer, item, slot, false);
        g.Log(Loc.T("Log.GearLoadout.Unequip.02", item.Label));
        return true;
    }

    public const int MaxWeaponLevel = 99;
    public static int UsesPerLevel => SkillDefinitions.DefaultPoints;
    public static int WeaponLevel(Actor a, string baseId) =>
        SkillDefinitions.Weapon(baseId)?.Level(a) ?? 1;
    public static int SkillDamage(int level) => (level + 2) / 4;
    public static int SkillAccuracy(int level) => level / 2;

    internal static void Practice(Game g, Actor a, Item? weapon)
    {
        if (weapon is not { Durability: > 0 }) return;
        SkillDefinitions.Weapon(weapon.BaseId)?.Practice(g, a, 1 + Guilds.PracticeBonus(g, a, weapon.BaseId));
    }

    internal static int WeaponPower(Actor a, Item? weapon) => weapon is { Durability: > 0 }
        ? weapon.EffectivePower + SkillDamage(WeaponLevel(a, weapon.BaseId)) : 0;

    public static int Attack(Actor a) => Stats.Attack(a) + Bonus(a, "攻撃") +
        (a.Weapon is not { Durability: > 0 } && Gear.At(a, WearSlot.OffHand) is not { Durability: > 0 }
            ? SkillDamage(Talents.Level(a, Talent.格闘)) : 0) +
        WeaponPower(a, a.Weapon) + WeaponPower(a, Gear.At(a, WearSlot.OffHand));

    // Ordinary armor absorbs blows as a set. Rings and neckwear contribute their
    // magical properties but don't behave like a second suit of plate.
    // Apply the flat enhancement after slot scaling, so even a +1 ring grants one point.
    static int Guard(Item item) => item.Enhancement + (Gear.Slot(item) switch
    {
        WearSlot.Pet or WearSlot.Body => item.Power,
        WearSlot.Ring or WearSlot.Neck => item.Power / 4,
        _ => (item.Power + 1) / 2
    });
    internal static int EquipmentPower(Item item) => item.Kind == Kind.Armor ? Guard(item) : item.EffectivePower;

    public static int Defense(Actor a)
    {
        int bonus = Stats.Defense(a) + (Unarmed(a) ? 0 : Bonus(a, "防御") +
            Equipped(a).Where(i => i.Kind == Kind.Armor && i.Durability > 0).Sum(Guard));
        if (MartialArts.Guarding(a)) bonus += Math.Max(1, (Math.Max(0, a.Defense + bonus) * a.GuardPercent + 50) / 100);
        // Combat and character profiles add the innate value to this modifier.
        return a.DivineWrath <= 0 ? bonus : bonus - (Math.Max(0, a.Defense + bonus) + 1) / 2;
    }

    internal static int Protection(Item armor)
    {
        int warmth = armor.Power * 2 + (MaterialDefinitions.Of(armor)?.Insulation ?? 0);
        return Gear.Slot(armor) switch
        {
            WearSlot.Body or WearSlot.Pet => warmth,
            WearSlot.Shield or WearSlot.Neck or WearSlot.Ring => 0,
            _ => warmth / 5
        };
    }

    public static int Insulation(Actor a) => Unarmed(a) ? 0 :
        Equipped(a).Where(i => i.Kind == Kind.Armor && i.Durability > 0).Sum(Protection);

    public static int SpellPower(Actor a) => a.SpellRanks.GetValueOrDefault("火矢") is > 0 and var power
        ? Talents.Power(a, "火矢", power) : 0;
}
