namespace Resanagia;

internal sealed partial class Adventure
{
    static string Potency(int power, string name) => Loc.T("ItemPage.Power", power, Loc.Label(name));

    // Read the same pool as combat. Opening or paging the panel never rolls a move.
    static string MethodDetails(AttackMethod[] moves, Actor? unarmed = null)
    {
        int total = moves.Sum(m => m.Weight);
        var labels = moves.Select(m =>
        {
            string form = Loc.T("Battle." + m.Form);
            return m.Name == form ? m.Name : m.Name + Loc.T("Battle.Form", form);
        }).ToArray();
        int width = Math.Min(20, labels.Max(s => Grid.Width(s)));
        return string.Join("\n", moves.Select((m, i) =>
        {
            string label = labels[i] + new string(' ', Math.Max(0, width - Grid.Width(labels[i])));
            string rate = (100.0 * m.Weight / total).ToString("0.#", System.Globalization.CultureInfo.InvariantCulture);
            string line = unarmed == null ? Loc.T("Battle.Method", label, m.Percent, rate) :
                Loc.T("Battle.NaturalPower", label, Loc.T("Battle.Part." + m.Part), m.PhysicalBase(unarmed), m.Percent, rate);
            if (m.Effect == "") return line;
            string effect = m.Effect switch
            {
                "出血" => Loc.T("Battle.BleedName"),
                "震盪" => Loc.T("Battle.ConcussName"),
                _ => Loc.Label(SharedEffects.SkillName(m.Effect))
            };
            string proc = Loc.T("Battle.Proc", effect, m.Chance);
            return Grid.Width(line + proc) <= 62 ? line + proc : line + "\n" + proc;
        }));
    }

    static string OnStrike(string id)
    {
        if (SharedEffects.Skill(id, out var effect)) return Loc.Label(SharedEffects.Of(effect).Description);
        return Spellcraft.Details(id, onHit: true).Trim();
    }

    // Use the portion on the item, including cooked and spoiled dishes, without
    // rolling any effects or revealing an ingredient that is still unknown.
    string FoodEffects(Item food)
    {
        if (PlantKnowledge.Hidden(food)) return Nutrition.Describe(food);
        var lines = new List<string> { Loc.T("ItemPage.Hunger", Math.Min(food.Power, 100)) };
        var nutrition = Nutrition.Of(food);
        if (nutrition.Length > 0)
        {
            lines.Add(Loc.T("ItemPage.Nutrition"));
            foreach (var n in nutrition)
                lines.Add($"{ItemAttribute(n.Stat)} {n.Xp}");
        }
        if (Cooking.Food(food) is { } portion)
        {
            if (portion.Raw) lines.Add(Loc.T("ItemPage.Raw"));
            if (portion.Human) lines.Add(Loc.T("ItemPage.Human"));
            if (portion.Poison > 0) lines.Add(Loc.T("ItemPage.Toxic", portion.Poison));
            if (portion.Detox && !food.Spoiled) lines.Add(Loc.T("ItemPage.CookSafe"));
            if (portion.Doses != null)
                foreach (var d in portion.Doses)
                    lines.Add(ReactionText(new(d.Effect, d.Power, 100) { Seed = d.Seed }));
            if (portion.Raw && food.PlantId.Length > 0 && g.Plants.Find(p => p.Id == food.PlantId) is { } plant)
                foreach (var d in plant.Reactions)
                    if (d is { Method: Delivery.分泌液, When: Trigger.体内 })
                        lines.Add(ReactionText(d));
        }
        return string.Join("\n", lines);
    }

    static IEnumerable<(string Heading, string Text)> EquippedEffects(Item item)
    {
        if (item.Durability <= 0)
        {
            yield return ("Equipped", Loc.T("Text.SocietyEquipment.DescribeGear.02"));
            yield break;
        }
        foreach (var affix in item.Affixes.Where(a => a.Kind is AffixKind.Slayer or AffixKind.Burst))
        {
            string text = Gear.StrikeText(affix);
            if (affix.Kind == AffixKind.Burst) text += "\n" + OnStrike(affix.Target);
            yield return ("Strike", text);
        }
        if (item.Kind == Kind.Armor)
            yield return ("Equipped", Loc.T("ItemPage.Warmth", Society.Protection(item)));
        foreach (var sense in item.Affixes.Where(f => f.Kind == AffixKind.Sense).GroupBy(f => f.Target))
            yield return ("Equipped", Loc.T("Gear.Detection", Loc.T(sense.Key == "赤外線" ? "Gear.Infrared" : "Gear.Telepathy"),
                Math.Min(20, sense.Sum(f => f.Value))));
        yield return ("Local", string.Join("\n", ResistanceLines(item, whole: false)));
    }

    IEnumerable<(string Heading, string Text)> ItemEffects(Item i, int attack)
    {
        if (i.Kind is Kind.Weapon or Kind.Arrow && i.Durability > 0)
        {
            string hit = i.Kind == Kind.Arrow ? Loc.T("ItemPage.Shoot", attack)
                : Loc.T("Battle.Base", attack) + "\n" + MethodDetails(AttackMethods.ForWeapon(i, Gear.Bow(i)));
            if (Gear.Bow(i)) hit += "\n" + Loc.T("ItemPage.Range", Gear.Range(i));
            if (i.Kind == Kind.Arrow && i.ArrowCount > 0)
                hit += "\n" + Loc.T("Text.Arrows.Describe.01", i.ArrowCount, Inventory.Kg(i.Weight / i.ArrowCount));
            yield return ("Strike", hit);
            if (i.Coating != "")
                foreach (var text in CoatedEffects(Arrows.AppliedFormula(i), i.Coating, i.CoatPower))
                    yield return ("Coated", text);
            else if (i.Kind == Kind.Arrow) yield return ("Strike", Loc.T("Text.Arrows.Describe.03"));
        }
        if (i.Kind is Kind.Weapon or Kind.Armor or Kind.Arrow)
        {
            if (i.Kind != Kind.Arrow)
                foreach (var part in EquippedEffects(i)) yield return part;
            yield break;
        }

        if (i.Kind == Kind.Seed)
        {
            if (g.Plants.Find(p => p.Id == i.PlantId) is { } seed) yield return ("", PlantPages(seed));
            yield break;
        }
        if (i.Kind == Kind.Food && i.WonderId.Length == 0)
        {
            yield return ("Eat", FoodEffects(i));
            if (!PlantKnowledge.Hidden(i) && i.PlantId.Length > 0 && g.Plants.Find(p => p.Id == i.PlantId) is { } plant)
                yield return ("", PlantContacts(plant));
            yield break;
        }
        if (i.Kind == Kind.Potion && i.WonderId.Length == 0)
        {
            foreach (var part in PotionEffects(i, P)) yield return part;
            yield break;
        }

        if (i.MaxReads > 0) yield return ("Read", ReadingNotes(i));
        if (i.Kind is Kind.Book or Kind.Scroll or Kind.Wand && i.WonderId.Length == 0 && i.Effect != "白紙")
        {
            if (i.Formula is { Spell: true, Effects.Length: > 0 } f)
            {
                string hint = i.Kind == Kind.Wand && MaterialDefinitions.All.ContainsKey(i.CatalystId)
                    ? Wands.MountNotes(i, f).Trim() : Arcana.AimHint(f);
                yield return ("Use", f.Name + "\n" + Discipline.DeliveryNotes(f, i.Kind is Kind.Scroll or Kind.Wand) + "\n" + hint);
                yield return ("", FormulaEffects(f, EffectRisk.Bonus(P, f, i)));
                yield break;
            }
            if (i.Kind == Kind.Scroll)
            {
                yield return ("Use", ScrollPreview(i));
                yield break;
            }
            if (i.Kind == Kind.Book)
            {
                yield return ("Use", SpellSummary(i.Effect, i.Power, book: true));
                yield break;
            }
        }
        if (Discipline.Contents(g, i) is { } liquid)
        {
            yield return ("Drink", ReactionText(new(liquid.Effect, liquid.Power, 100)));
            yield break;
        }
        if (i.WonderId.Length == 0)
        {
            if (i.Kind == Kind.Torch)
            {
                yield return ("Use", Loc.T("ItemPage.Light", i.EffectivePower));
                yield break;
            }
            if (ItemDefinitions.Behavior(i) is Item_Expedition { IsRope: true } rope)
            {
                yield return ("Use", Loc.T("ItemPage.Descend", rope.Strength(i)));
                yield return ("Burn", Loc.T("ItemPage.RopeBurns"));
                yield break;
            }
        }
        yield return (i.Kind == Kind.Container ? "Storage" : "Use", Society.Describe(i));
    }
}
