namespace Resanagia;

internal sealed partial class Adventure
{
    static bool DirectDose(Dose d) => d.When is not (Trigger.滞在 or Trigger.吸入);

    // A research page uses the original strength, without a particular player's
    // alchemy bonus. Building a preview must not create an item in the world.
    static string PotionResearch(Formula formula)
    {
        var sample = new Item
        {
            Kind = Kind.Potion, Formula = formula, Effect = formula.Name,
            Power = formula.Effects[0].Power, Identified = true
        };
        return string.Join('\f', ItemEffectPages(PotionEffects(sample, null))
            .Prepend(string.Join('\n', PotionOverview(sample))));
    }

    static IEnumerable<string> PotionOverview(Item vial)
    {
        if (vial.Formula is not { Spell: false } f) yield break;
        yield return Loc.T("ItemPage.Potion");
        if (Effect_Enhance.Targeted(f))
        {
            yield return Arcana.AimHint(f);
            yield break;
        }
        yield return ArcText("Shape." + f.Form);
        yield return ScopeText(StepsText(f.Range), StepsText(f.Radius), f.Duration);
        if (vial.Rarity != Rarity.Unique)
            yield return Loc.T("ItemPage.Thrown");
    }

    static IEnumerable<string> CoatedEffects(Formula? formula, string effect, int power)
    {
        if (formula is { Effects.Length: > 0 })
        {
            int bonus = power - formula.Effects[0].Power;
            foreach (var d in formula.Effects.Where(DirectDose))
                yield return ReactionText(d, bonus);
            if (!formula.Effects.Any(DirectDose)) yield return Loc.T("Coat.NoContact");
            yield break;
        }
        yield return ArcLines(Potency(power, Arrows.CoatingName(effect)), OnStrike(effect));
    }

    static IEnumerable<(string Heading, string Text)> PotionEffects(Item vial, Actor? user)
    {
        if (vial.Formula is { Spell: false, Effects.Length: > 0 } f)
        {
            int bonus = Discipline.Bonus(vial);
            bool targeted = Effect_Enhance.Targeted(f);
            foreach (var d in f.Effects.Where(DirectDose))
                yield return (targeted ? "Use" : "Drink", ReactionText(d, bonus, Encounter.Swallow));
            if (!targeted && vial.Rarity != Rarity.Unique)
            {
                // A thrown vial reaches everyone nearby. Only a field that
                // persists long enough can apply the delayed exposure.
                foreach (var d in f.Effects.Where(d => d.When != Trigger.滞在))
                    yield return ("Splash", ReactionText(d, bonus));
                int delay = SpellShapes.Delay(f);
                if (f.Duration >= delay && f.Effects.Any(d => d.When == Trigger.滞在))
                {
                    string title = "#" + ArcText("Delay", delay);
                    foreach (var d in f.Effects.Where(d => d.When == Trigger.滞在))
                        yield return (title, ReactionText(d, bonus));
                    yield return (title, ArcText("Reenter"));
                }
            }
        }
        else if (!Arrows.Oil(vial.Effect))
        {
            int power = vial.EffectivePower;
            string text = vial.Effect switch
            {
                "治癒" => ArcLines(Potency(power, vial.Effect), Loc.T("ItemPage.Healing", 2 * power, power)),
                "解毒" => ArcLines(Potency(power, vial.Effect), Loc.T("ItemPage.Cleanse", power),
                    power >= 2 ? Loc.T("ItemPage.AntidoteHeal", power / 2, 2 * (power / 2)) : ""),
                "魔力" => ArcLines(Potency(power, vial.Effect), Loc.T("ItemPage.Mana", power)),
                "毒液" => Loc.T("ItemPage.Poison", Math.Max(3, power)),
                _ => Society.Describe(vial)
            };
            yield return ("Drink", text);
        }
        if (Arrows.HasRecipe(vial))
        {
            var (attack, power) = Arrows.CoatRecipe(vial, user);
            foreach (var text in CoatedEffects(vial.Formula, attack, power))
                yield return ("Coated", text);
        }
    }
}
