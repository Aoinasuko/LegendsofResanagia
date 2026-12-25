namespace Resanagia;

internal sealed partial class Adventure
{
    static string Potency(int power, string name) => Loc.T("ItemPage.Power", power, Loc.Label(name));

    static string DoseText(Dose dose, int bonus)
    {
        var effect = SharedEffects.Of(dose.Effect);
        string strength = Potency(Math.Clamp(dose.Power + bonus, 1, 35), effect.Name);
        return Exposure.DeliveryText(dose, strength) + "\n" + Loc.Label(effect.Description);
    }

    static string OnStrike(string id)
    {
        if (SharedEffects.Skill(id, out var effect)) return Loc.Label(SharedEffects.Of(effect).Description);
        return Spellcraft.Details(id).Trim();
    }

    IEnumerable<(string Heading, string Text)> ItemEffects(Item i, int attack)
    {
        if (i.Kind is Kind.Weapon or Kind.Arrow && i.Durability > 0)
        {
            string mode = i.Kind == Kind.Arrow || Gear.Bow(i) ? "Shoot" : Gear.Cuts(i) ? "Cut" : "Blunt";
            string hit = Loc.T("ItemPage." + mode, attack);
            if (Gear.Bow(i)) hit += "\n" + Loc.T("ItemPage.Range", Gear.Range(i));
            if (i.Kind == Kind.Arrow && i.ArrowCount > 0)
                hit += "\n" + Loc.T("Text.Arrows.Describe.01", i.ArrowCount, Inventory.Kg(i.Weight / i.ArrowCount));
            yield return ("Strike", hit);
        }
        if (i.Kind is Kind.Weapon or Kind.Armor)
        {
            foreach (var affix in i.Affixes.Where(a => a.Kind is AffixKind.Slayer or AffixKind.Burst))
            {
                string text = affix.Kind == AffixKind.Slayer
                    ? Loc.T("ItemPage.Slayer", Loc.Label(affix.Target), affix.Value)
                    : Loc.T("ItemPage.Burst", Potency(affix.Value,
                        affix.Target == "火炎" ? Loc.T("ItemPage.Pillar") : SharedEffects.SkillName(affix.Target)), affix.Chance) +
                      "\n" + OnStrike(affix.Target);
                yield return ("Strike", (affix.Special ? "★ " : "") + text);
            }
            var notes = Gear.Details(i, includeStrikes: false);
            if (i.Kind == Kind.Armor) notes += "\n" + Loc.T("ItemPage.Warmth", i.Durability > 0 ? Society.Protection(i) : 0);
            yield return ("Equipped", notes);
            yield break;
        }

        if (PlantKnowledge.Details(g, i) is { Length: > 0 } plant) yield return ("Plant", plant);
        if (PlantKnowledge.Hidden(i))
        {
            if (i.PlantId.Length == 0) yield return ("Eat", Nutrition.Describe(i));
            yield break;
        }
        if (i.Kind == Kind.Seed) yield break;
        if (i.Kind == Kind.Food)
        {
            yield return ("Eat", Nutrition.Describe(i, includeDoses: false) + Nutrition.Preview(P, i));
            if (Cooking.Food(i)?.Doses is { } doses)
                foreach (var d in doses)
                    yield return ("Eat", DoseText(new(d.Effect, d.Power, 100) { Seed = d.Seed }, 0));
            yield break;
        }

        if (i.MaxReads > 0) yield return ("Read", ReadingNotes(i));
        if (i.Formula is { Effects.Length: > 0 } f && i.Kind is Kind.Book or Kind.Scroll or Kind.Wand or Kind.Potion or Kind.Arrow)
        {
            bool arrow = i.Kind == Kind.Arrow;
            if (!arrow)
            {
                string hint = i.Kind == Kind.Wand && MaterialDefinitions.All.ContainsKey(i.CatalystId)
                    ? Wands.MountNotes(i, f).Trim() : Arcana.AimHint(f);
                yield return ("Use", f.Name + "\n" + Discipline.DeliveryNotes(f, i.Kind is Kind.Scroll or Kind.Wand) + "\n" + hint);
            }
            int bonus = arrow ? i.CoatPower - f.Effects[0].Power : EffectRisk.Bonus(P, f, i);
            foreach (var d in f.Effects)
                yield return (arrow ? "Strike" : d.When == Trigger.滞在 ? "Linger" : "Use", DoseText(d, bonus));
            yield break;
        }

        if (i.Kind == Kind.Arrow)
        {
            if (i.Coating != "")
                yield return ("Strike", Loc.T("ItemPage.Coating", Potency(i.CoatPower, SharedEffects.SkillName(i.Coating))) +
                    "\n" + OnStrike(i.Coating));
            else yield return ("Strike", Loc.T("Text.Arrows.Describe.03"));
            yield break;
        }

        if (Discipline.Contents(g, i) is { } liquid)
        {
            yield return ("Use", DoseText(new(liquid.Effect, liquid.Power, 100), 0));
            yield break;
        }

        string description = Society.Describe(i);
        if (i.Kind is Kind.Potion or Kind.Book or Kind.Scroll && i.Effect is not ("" or "白紙") && i.WonderId == "")
            description = Potency(i.EffectivePower, i.Effect) + "\n" + description;
        if (i.Kind == Kind.Scroll && i.Effect != "白紙" && i.WonderId == "") description += ScrollPreview(i);
        yield return (i.Kind == Kind.Container ? "Storage" : "Use", description);
    }
}
