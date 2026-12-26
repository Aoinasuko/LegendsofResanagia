namespace Resanagia;

// Keep the design's original name in Item.Name. Two recipes can have the same
// two leading effects without sharing knowledge, inventory slots or history.
internal static class ItemPrefixes
{
    internal static string Effect(Essence effect) => SharedEffects.Of(effect).ItemName;

    internal static string KindName(Kind kind) => kind is Kind.Book or Kind.Scroll or Kind.Potion
        ? Loc.T("Items.Formula." + kind) : Loc.T("Items.Kind." + kind);

    internal static string Label(Item item) => item.Cursed ? Loc.T("GearCurse.Label", Name(item)) : Name(item);

    static string Name(Item item)
    {
        if (item.Kind == Kind.Gold) return Loc.T("Gold.Amount", item.Coins);
        if (item.Spoiled) return Loc.T("Freshness.RottenName", item.Identified ? IdentifiedName(item) : KindName(item.Kind));
        if (item.Identified) return IdentifiedName(item);

        // Neither a remembered recipe nor a previously seen copy appraises this one.
        string type = item.Kind switch
        {
            Kind.Weapon or Kind.Armor when ItemDefinitions.All.TryGetValue(item.BaseId, out var def) => def.Label,
            Kind.Food when Cooking.Food(item)?.Type == "パン" => Loc.T("Items.Bread"),
            _ => KindName(item.Kind)
        };
        return Loc.T("Items.Unidentified", type);
    }

    static string IdentifiedName(Item item)
    {
        if (PotionMixing.Failed(item)) return Loc.T("Mix.Spoiled");
        var def = ItemDefinitions.All.GetValueOrDefault(item.BaseId);
        string Original() => def != null && item.Name == def.Name ? def.Label : Loc.Label(item.Name);

        if (item.Egg is { } egg)
            return Loc.T("Egg.Fertile", Original(), Loc.Label(egg.Species));
        if (item.Kind == Kind.Food && Cooking.Food(item)?.Type == "卵") return Loc.T("Egg.Infertile", Original());
        if (item.Kind == Kind.Manual && item.ArtId != 0)
            return Loc.T("Manual.Title", def?.Label ?? KindName(item.Kind), item.Name);
        if (item.Kind == Kind.Potion && item.Effect is "水" or "毒液")
            return Loc.T(item.Effect == "水" ? "Water.Plain" : "Water.Tainted");
        if (item.Rarity >= Rarity.Legendary || item.Effect == "白紙") return Original();
        switch (item.Kind)
        {
            case Kind.Weapon or Kind.Armor:
                string basis = def != null && MaterialDefinitions.Of(item) is { } m ? def.FullName(m, 2) : Original();
                return Compose(basis, Gear.Prefixes(item));
            case Kind.Potion or Kind.Book or Kind.Scroll or Kind.Wand:
                if (item.Formula == null && item.Effect.Length == 0) return Original();
                return Compose(KindName(item.Kind), Magic(item, item.Effect));
            case Kind.Arrow when item.Coating.Length > 0:
                var material = Loc.Xml("Materials", item.MaterialId, "name", item.Material);
                return Compose(Loc.T("Items.ArrowBundle", material, item.ArrowCount), Magic(item, item.Coating));
            case Kind.Food when !PlantKnowledge.Hidden(item) && Cooking.Food(item) is { } food && (food.Poison > 0 || food.Doses is { Length: > 0 }):
                return Compose(food.Type == "パン" ? Loc.T("Items.Bread") : Original(), Food(food));
            default:
                return Original();
        }
    }

    static string Compose(string basis, IEnumerable<string> candidates)
    {
        using var names = candidates.Where(n => !string.IsNullOrWhiteSpace(n)).Distinct(StringComparer.Ordinal).GetEnumerator();
        if (!names.MoveNext()) return basis;
        string first = names.Current;
        return names.MoveNext() ? Loc.T("Items.TwoEffects", first, names.Current, basis)
            : Loc.T("Items.OneEffect", first, basis);
    }

    static IEnumerable<string> Food(Portion food)
    {
        if (food.Poison > 0) yield return Effect(Essence.Poison);
        if (food.Doses == null) yield break;
        foreach (var dose in food.Doses) yield return Effect(dose.Effect);
    }

    static IEnumerable<string> Magic(Item item, string skill)
    {
        if (item.Formula is { } formula)
        {
            foreach (var dose in formula.Effects)
                if (dose.Chance > 0) yield return Effect(dose.Effect);
            yield break;
        }

        if (SharedEffects.Skill(skill, out var shared) || SharedEffects.TryResolve(skill, out shared))
        {
            yield return Effect(shared);
            yield break;
        }

        // Elemental scrolls and coated arrows can carry an attack instead of a formula.
        if (ElementData.Attacks.TryGetValue(skill, out var attack))
        {
            bool found = false;
            foreach (var rule in attack.Touch.Concat(attack.Inhale))
            {
                if (rule.Chance <= 0) continue;
                Essence? effect = rule.Op switch
                {
                    EffectOp.Shared => rule.Effect,
                    EffectOp.Venom => Essence.Poison,
                    EffectOp.Nerve => Essence.Paralysis,
                    EffectOp.Mutate => Essence.Mutation,
                    _ => SharedEffects.TryResolve(rule.Op.ToString(), out var id) ? id : null
                };
                if (effect == null) continue;
                found = true;
                yield return Effect(effect.Value);
            }
            if (found) yield break;
        }

        yield return skill switch
        {
            "治癒" => Effect(Essence.Heal),
            "魔力" => Effect(Essence.Mana),
            "解毒" => Effect(Essence.Antidote),
            "変異" => Effect(Essence.Mutation),
            "神経毒" => Effect(Essence.Paralysis),
            "灯明" => Effect(Essence.Light),
            "守護" => Effect(Essence.Ward),
            "鑑定" => Effect(Essence.Identify),
            Wands.ChargeSpell => Effect(Essence.Charge),
            "火矢" => Loc.T("Items.FireArrow"),
            "火油" => Loc.T("Items.FireOil"),
            "雷油" => Loc.T("Items.StormOil"),
            _ => Loc.Label(skill)
        };
    }
}
