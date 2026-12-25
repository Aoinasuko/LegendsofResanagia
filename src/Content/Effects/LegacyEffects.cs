namespace Resanagia;

public partial class Game
{
    internal int ReactionDepth;
}

public static partial class Sim
{
    // Elemental attacks can modify the wound made by their original hit.
    // A standalone dose instead makes the corresponding wound directly.
    internal static void LegacyEffect(Game g, Actor a, Essence effect, int power, Actor? source, bool magic)
    {
        var def = SharedEffects.Of(effect);
        void Hit(int slot, string wound) => Harm(g, source, a, slot, power, def.Name, wound: wound, impact: effect != Essence.Choke);
        switch (effect)
        {
            case Essence.Choke: Hit(1, "吸入傷"); return;
            case Essence.Frostbite: Hit(1, "凍傷"); return;
            case Essence.HolyBurn: Hit(1, "火傷"); return;
            case Essence.Cut: Hit(1, "切傷"); return;
            case Essence.DragonBreath: Hit(HitLocation(g, a), "打撲"); return;
            case Essence.Quake:
                ExposeGear(g, a, Hazard.Impact, power * 3);
                Hit(4, "打撲"); Hit(5, "打撲");
                return;
            case Essence.Vampire:
                Hit(1, "吸血");
                if (source is { Alive: true } && source != a) Heal(source, 2);
                return;
            case Essence.Conduct: Conduct(g, source, a, power, magic); return;
            case Essence.Identify:
                if (a.Bag.Concat(Society.Equipped(a)).FirstOrDefault(i => !Markets.Unpaid(i) &&
                    (a == g.Player ? PlantKnowledge.NeedsAppraisal(g, i) : !i.Identified)) is { } item)
                {
                    Society.RecallName(g, a, item);
                }
                return;
            case Essence.Charge:
                if (a.Bag.FirstOrDefault(Wands.NeedsCharge) is { } wand)
                    wand.Charges = Math.Min(wand.MaxCharges, wand.Charges + power);
                return;
            case Essence.Douse: Extinguish(g, a); return;
        }
        var op = Enum.Parse<EffectOp>(effect.ToString());
        var rule = new EffectRule(op, 100, power, 0, false);
        if (op is EffectOp.Scorch or EffectOp.Acid or EffectOp.Shatter or EffectOp.BurnPaper or EffectOp.Soak or EffectOp.Taint)
            AffectItems(g, a, ElementData.Attacks[def.Element], rule, 1, magic);
        else Ail(g, source, a, 1, rule, def.Name);
    }
}
