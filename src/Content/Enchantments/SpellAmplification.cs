namespace Resanagia;

// Apply the sum of the equipped percentages once, after additive bonuses.
// The caster's equipment at the time of casting determines lingering effects.
internal static class SpellAmplification
{
    public const string Target = "詠唱増幅";

    public static int Rate(Actor caster) => Society.Bonus(caster, Target);

    static int Scale(int amount, int percent) => amount <= 0 ? amount :
        Math.Max(1, amount + (int)Math.Ceiling(amount * (double)percent / 100));

    public static int Apply(Actor caster, int amount) => Scale(amount, Rate(caster));

    public static int Strength(Actor caster, string spell, int power, bool fromItem)
    {
        int amount = spell switch
        {
            "火矢" => fromItem ? 12 + 2 * power : 9 + power,
            "治癒" => 8 + 2 * power,
            "守護" => 30 + 5 * power,
            "灯明" => 120 + 15 * power,
            Wands.ChargeSpell => 1 + power,
            _ => 7 + 2 * power
        };
        return fromItem ? amount : Apply(caster, amount);
    }

    public static Formula ForCast(Actor caster, Formula formula, int bonus, Item? source)
    {
        if (!formula.Spell || source != null) return formula;
        int percent = Rate(caster);
        if (percent == 0) return formula;
        // Exposure adds bonus when each dose actually lands. Store only the
        // difference on a cast-local copy so fields and aim previews agree.
        return formula with
        {
            Effects = formula.Effects.Select(d => d with
            {
                Power = Scale(d.Power + bonus, percent) - bonus
            }).ToArray()
        };
    }
}
