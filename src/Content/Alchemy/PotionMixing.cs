namespace Resanagia;

internal static class PotionMixing
{
    internal static bool Failed(Item item) => item.Kind == Kind.Potion && item.Effect == "失敗" && item.Formula == null;

    static bool Available(Item item) => item.Rarity != Rarity.Unique && item.WonderId.Length == 0 &&
        !Markets.Unpaid(item) && ItemDefinitions.Behavior(item) is not Item_Usable;

    static Essence? FixedIngredient(string effect) => effect switch
    {
        "治癒" => Essence.Heal, "魔力" => Essence.Mana, "解毒" => Essence.Antidote,
        "変異" => Essence.Mutation, "火油" => Essence.Fire, "雷油" => Essence.Shock,
        "神経毒" => Essence.Paralysis, _ => null
    };

    internal static bool CanMix(Item item) => item.Kind == Kind.Potion && Available(item) &&
        (item.Formula is { Spell: false, Effects.Length: > 0 } || FixedIngredient(item.Effect) != null);

    internal static bool CanMix(Game g, Item item) =>
        CanMix(item) || Available(item) && Discipline.Contents(g, item) != null;

    internal static int FailureChance(Actor actor, Item first, Item second)
    {
        // At level 1, an average item level of 1..200 gives 50..90% failure.
        // Increasing proficiency closes the gap to 5% for every recipe.
        int baseRate = 50 + 40 * (first.Level + second.Level - 2) / (2 * ItemLevels.MaxLevel - 2);
        int remaining = Society.MaxWeaponLevel - Talents.Level(actor, Talent.製薬);
        int span = Society.MaxWeaponLevel - 1;
        return 5 + ((baseRate - 5) * remaining + span / 2) / span;
    }

    static IEnumerable<Dose> Ingredients(Game g, Item item)
    {
        if (item.Formula is { } f)
        {
            // Each ingredient has its own bonus, including enhancement. Apply it
            // once and retain its trigger, chance and original payload.
            int bonus = Discipline.Bonus(item);
            foreach (var dose in f.Effects)
                yield return dose with { Power = Math.Clamp(dose.Power + bonus, 1, 35) };
            yield break;
        }
        if (Discipline.Contents(g, item) is { } liquid)
        {
            yield return new(liquid.Effect, liquid.Power, 100, Delivery.薬液);
            yield break;
        }
        var effect = FixedIngredient(item.Effect)!.Value;
        int power = Math.Clamp(item.EffectivePower, 1, 35);
        yield return new(effect, power, 100, Delivery.薬液);
        if (effect == Essence.Antidote && power >= 2)
            yield return new(Essence.Heal, power / 2, 100, Delivery.薬液);
    }

    static Item Combine(Game g, Item first, Item second)
    {
        string key = $"mix-{g.NextId}";
        var doses = SharedEffects.Stamp(g, key, [.. Ingredients(g,first), .. Ingredients(g,second)]);
        var carrier = second.Formula ?? first.Formula;
        // Keep a lingering reagent usable even when combined with a splash.
        if (first.Formula is { Duration: > 0 } timed && timed.Duration > (carrier?.Duration ?? 0))
            carrier = timed;
        string name = Loc.T("Mix.Recipe", first.Label, second.Label);
        Formula mixture = new(key, name, g.Year, g.At(g.Player.X, g.Player.Y, g.Player.Z).SiteId,
            "", "", doses, "", false, doses.Any(d => Discipline.Harmful(d.Effect)), 0,
            carrier?.Range ?? 5, carrier?.Radius ?? 0, carrier?.Form ?? Shape.飛散, carrier?.Duration ?? 0)
            { Profile = carrier?.Profile ?? "飛散" };
        var result = Discipline.Potion(mixture, g.Year, 0);
        result.Recipe = name;
        result.Identified = first.Identified && second.Identified;
        return result;
    }

    static Item Spoil(Game g)
    {
        var vial = ItemDefinitions.All.Values.First(d => d.Kind == Kind.Potion && d.Effect == "治癒");
        var result = vial.Create(0, vial.Materials[0]);
        result.Effect = "失敗";
        result.Name = result.Recipe = Loc.T("Mix.Spoiled");
        result.Year = g.Year;
        result.Price = result.Power = 0;
        return result;
    }

    internal static bool Mix(Game g, Item first, Item second)
    {
        var p = g.Player;
        if (first == second || !p.Alive || p.Unconscious || !p.Bag.Contains(first) || !p.Bag.Contains(second) ||
            !CanMix(g, first) || !CanMix(second)) return false;
        if (Inventory.Count(p.Bag.Where(i => i != first && i != second)) >= Inventory.Limit)
        {
            g.Log(Inventory.Full);
            return false;
        }
        bool failed = g.Roll(100) < FailureChance(p, first, second);
        var result = failed ? Spoil(g) : Combine(g, first, second);
        result.Level = Math.Max(first.Level, second.Level);
        result.Stolen = first.Stolen || second.Stolen;
        p.Bag.Remove(first);
        p.Bag.Remove(second);
        p.ReceiveItem(ItemDefinitions.Materialize(g, result));
        ItemKnowledge.Learn(g, first);
        ItemKnowledge.Learn(g, second);
        Talents.Train(g, p, Talent.製薬);
        g.Log(failed ? Loc.T("Mix.Failure") : Loc.T("Mix.Success", result.Label));
        return true;
    }
}
