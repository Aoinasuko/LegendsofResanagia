namespace Resanagia;

public partial class Actor
{
    // The projection is read only apart from these slots. In particular, never call
    // Stats.Refresh, hooks, item discovery or inventory transfers on the preview.
    internal Actor ProjectGear(WearSlot slot, Item? replacement)
    {
        var copy = (Actor)MemberwiseClone();
        copy.OtherGear = new(OtherGear);
        Gear.Set(copy, slot, replacement);
        return copy;
    }
}

internal sealed record GearChange(string Label, int Before, int After, string? Part = null, string Unit = "")
{
    public int Delta => After - Before;
}

internal sealed record GearAbility(string Label, string Detail, int Change);
internal sealed record GearPreview(string? Problem, int AttackBefore, int AttackAfter, int DefenseBefore, int DefenseAfter,
    GearChange[] Resistances, GearChange[] Modifiers, GearAbility[] Abilities);

internal static class GearComparison
{
    public static GearPreview Evaluate(Game g, Actor wearer, Item candidate, WearSlot slot, bool remove = false)
    {
        static GearPreview Blocked(string why) => new(why, 0, 0, 0, 0, [], [], []);
        if (candidate.Kind is not (Kind.Weapon or Kind.Armor))
            return Blocked(Loc.T("Log.GearLoadout.Equip.03"));
        if (!candidate.Identified) return Blocked(Loc.T("Comparison.Unidentified"));
        if (Gear.Equipped(wearer).Any(i => !i.Identified && i.Durability > 0))
            return Blocked(Loc.T("Comparison.UnknownGear"));

        var pet = wearer == g.Player ? null : wearer;
        if (remove)
        {
            if (pet != null && !Society.PetInReach(g, pet)) return Blocked(Loc.T("Log.GearLoadout.Unequip.01"));
            if (Gear.At(wearer, slot) != candidate) return Blocked(Loc.T("Log.GearLoadout.Equip.03"));
            if (candidate.Cursed) return Blocked(EquipmentCurse.Blocked(candidate));
            if (!Society.CanCarry(g.Player, [candidate])) return Blocked(Inventory.Full);
        }
        else
        {
            if (Society.EquipRestriction(g, candidate, slot, pet) is { } why) return Blocked(why);
            if (Gear.Equipped(wearer).Contains(candidate) && Gear.At(wearer, slot) != candidate)
                return Blocked(Loc.T("Comparison.AlreadyWorn"));
            if (g.Player.Bag.Contains(candidate) && Gear.At(wearer, slot) is { } old &&
                !Society.CanCarry(g.Player, [old], [candidate])) return Blocked(Inventory.Full);
        }

        var after = wearer.ProjectGear(slot, remove ? null : candidate);
        static int Attack(Actor a) => a.Attack + Society.Attack(a);
        static int Defense(Actor a) => a.Defense + Society.Defense(a);
        return new(null, Attack(wearer), Attack(after), Defense(wearer), Defense(after),
            Resistances(wearer, after).ToArray(), Modifiers(wearer, after).Where(x => x.Delta != 0).ToArray(),
            Abilities(wearer, after).OrderByDescending(x => x.Change).ToArray());
    }

    static IEnumerable<Item> Active(Actor a) => Gear.Equipped(a).Where(i => i.Durability > 0);

    // Whole-body ratings use the combat cap. The separate local value is the
    // equipment bonus on that region, not a second copy of the whole-body rating.
    static IEnumerable<GearChange> Resistances(Actor before, Actor after)
    {
        foreach (var element in ElementData.Names)
        {
            string name = element == "氷結" ? Loc.T("ItemPage.Cold") : Loc.Xml("Elements", element, "name", element);
            int initial = Sim.Resistance(before, -1, element), final = Sim.Resistance(after, -1, element);
            if (initial != final) yield return new(name, initial, final);
            int oldGlobal = Society.Resistance(before, -1, element), newGlobal = Society.Resistance(after, -1, element);
            var parts = Enumerable.Range(0, before.Hp.Length)
                .Where(i => !AnatomyRules.Missing(before, i))
                .GroupBy(i => (Old: Society.Resistance(before, i, element) - oldGlobal,
                               New: Society.Resistance(after, i, element) - newGlobal));
            foreach (var part in parts)
            {
                var (oldValue, newValue) = part.Key;
                if (oldValue == newValue) continue;
                var regions = part.Select(i => i == before.NeckSlot ? i : AnatomyRules.Region(before, i)).Distinct();
                string area = string.Join("/", regions.Select(i => Loc.Label(Sim.BodyPart(before, i))));
                yield return new(name, oldValue, newValue, area);
            }
        }
    }

    static IEnumerable<GearChange> Modifiers(Actor before, Actor after)
    {
        foreach (var stat in Stats.All)
            yield return new(stat == Stat.知力 ? Loc.T("ItemPage.Intellect") : Stats.Label(stat),
                Stats.Value(before, stat), Stats.Value(after, stat));

        var effects = Active(before).Concat(Active(after)).SelectMany(i => i.Affixes)
            .Select(f => (f.Kind, f.Target)).Distinct();
        foreach (var (kind, target) in effects)
        {
            if (kind == AffixKind.Bonus && target is not ("攻撃" or "防御"))
                yield return new(Gear.BonusLabel(target), Society.Bonus(before, target), Society.Bonus(after, target),
                    Unit: target == SpellAmplification.Target ? "%" : "");
            if (kind == AffixKind.Skill && SkillDefinitions.All.FirstOrDefault(d => d.Key == target) is { } skill)
                yield return new(Gear.SkillLabel(target), skill.Level(before), skill.Level(after));
        }
    }

    static IEnumerable<GearAbility> Abilities(Actor before, Actor after)
    {
        foreach (bool infrared in new[] { true, false })
        {
            string key = infrared ? "赤外線" : "テレパシー";
            int Range(Actor a) => Math.Min(20, Active(a).SelectMany(i => i.Affixes)
                .Where(f => f.Kind == AffixKind.Sense && f.Target == key).Sum(f => f.Value));
            int oldRange = Range(before), newRange = Range(after);
            if (oldRange == 0 && newRange == 0) continue;
            string label = Loc.T(infrared ? "Gear.Infrared" : "Gear.Telepathy");
            yield return new(label, Loc.T("Comparison.Range", label, oldRange, newRange), newRange.CompareTo(oldRange));
        }

        // Match identical effects one by one. Two independent on-hit rolls must
        // not be merged into one higher chance, even if their names match.
        var previous = Strikes(before).ToList();
        foreach (var effect in Strikes(after))
            yield return new(effect.Label, effect.Detail, previous.Remove(effect) ? 0 : 1);
        foreach (var lost in previous) yield return new(lost.Label, lost.Detail, -1);
    }

    static IEnumerable<(string Label, string Detail)> Strikes(Actor actor)
    {
        foreach (var item in Active(actor))
        {
            foreach (var effect in item.Affixes)
            {
                if (effect.Kind is not (AffixKind.Slayer or AffixKind.Burst)) continue;
                string label = effect.Kind == AffixKind.Slayer
                    ? Loc.T("Gear.Slayer", Loc.Label(effect.Target))
                    : effect.Target == "火炎" ? Loc.T("ItemPage.Pillar") : Loc.Label(SharedEffects.SkillName(effect.Target));
                yield return (label, Gear.StrikeText(effect));
            }
            if (item.Kind == Kind.Weapon && item.CoatHits > 0 && item.Coating.Length > 0)
            {
                string label = Arrows.CoatingName(item.Coating);
                yield return (Loc.T("Comparison.Coated", label), Loc.T("Comparison.Coat", label, item.CoatPower, item.CoatHits));
            }
        }
    }
}
