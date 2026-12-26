using System.Xml.Linq;

namespace Resanagia;

// A price is set when the final formula is known. No world rolls or
// additional state are needed to keep a recipe's price stable.
internal static class EffectPrices
{
    const int Maximum = 20_000;
    internal readonly record struct Range(int Min, int Max)
    {
        // Use the same strength scale as Exposure.Apply.
        public int At(int power) => Min + ((Max - Min) * (Math.Clamp(power, 1, 35) - 1) + 17) / 34;
    }

    internal static Dictionary<(EffectSource, Shape?), Range> Read(XElement effect)
    {
        var ranges = new Dictionary<(EffectSource, Shape?), Range>();
        foreach (var row in effect.Elements())
        {
            if (row.Name != "Price" || row.HasElements) throw row.Error("Effect の子要素は Price です。");
            row.Only("source", "shape", "min", "max");
            var source = row.Choice<EffectSource>("source");
            if (source is EffectSource.All or EffectSource.Other)
                throw row.Error("価格の source は Potion Spell Wand Scroll Plant Skill のいずれかです。", "source");
            Shape? shape = row.Optional<Shape>("shape");
            if (shape != null && source is EffectSource.Plant or EffectSource.Skill)
                throw row.Error("shape は薬と魔法の形態にのみ指定できます。", "shape");
            int min = row.Number("min", 1, Maximum);
            int max = row.Number("max", min, Maximum);
            if (!ranges.TryAdd((source, shape), new(min, max)))
                throw row.Error("同じ用途・形態の Price が重複しています。");
        }
        return ranges;
    }

    internal static int? Value(Essence id, EffectSource source, int power, Shape? shape = null)
    {
        var prices = SharedEffects.Of(id).Prices;
        if (prices.TryGetValue((source, shape), out var range) ||
            shape != null && prices.TryGetValue((source, null), out range)) return range.At(power);
        return null;
    }

    static int Named(string key, EffectSource source, int power)
    {
        if (string.IsNullOrEmpty(key)) return 0;
        if (SharedEffects.Traditional(key) is { } id)
            return Value(id, source, power, Shape.通常) ?? 0;
        return SharedEffects.AttackEffects(key).Distinct().Sum(e => Value(e, source, power, Shape.通常) ?? 0);
    }

    internal static int Base(Kind kind, string effect, Formula? formula, int power, int fallback)
    {
        var source = kind switch
        {
            Kind.Book => EffectSource.Spell, Kind.Scroll => EffectSource.Scroll,
            Kind.Potion => EffectSource.Potion, Kind.Wand => EffectSource.Wand,
            _ => EffectSource.Other
        };
        if (source == EffectSource.Other) return fallback;
        if (formula is not { Effects.Length: > 0 })
        {
            int price = Named(effect, source, power);
            return price > 0 ? Math.Min(Maximum, price) : fallback;
        }
        int total = 0;
        int bonus = kind == Kind.Potion ? power - formula.Effects[0].Power : 0;
        foreach (var dose in formula.Effects)
        {
            if (dose.Chance <= 0) continue;
            total += Value(dose.Effect, source, dose.Power + bonus, formula.Form) ?? 0;
            if (total >= Maximum) return Maximum;
        }
        return total > 0 ? total : fallback;
    }

    internal static int Manual(MartialArt art, int fallback)
    {
        int Price(string key) => Named(key, EffectSource.Skill, art.Strength);
        int total = Price(art.OnUse) + Price(art.OnHit);
        return total > 0 ? Math.Min(Maximum, total) : fallback;
    }
}
