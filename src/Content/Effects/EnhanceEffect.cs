namespace Resanagia;

public partial class Actor
{
    // A single invocation may be routed through the common effect pipeline.
    // This is transient, like CareSlot, and is cleared before time advances.
    internal Item? InfusionTarget;
}

public sealed class Effect_Enhance : Effect_Behavior
{
    internal static bool Targeted(Formula f) => !f.Offensive &&
        f.Form is Shape.通常 or Shape.塗布 or Shape.接触 &&
        f.Effects.Any(d => d is { Effect: Essence.Enhance, Chance: 100, When: Trigger.接触 }) &&
        f.Effects.All(d => !Discipline.Harmful(d.Effect));

    internal static IEnumerable<Item> Candidates(Actor owner, Item? source) =>
        Society.Equipped(owner).Concat(owner.Bag).Where(i => i != source && Enhancement.CanEnhance(i));

    internal static Item? Resolve(Actor owner, Item? source)
    {
        var candidates = Candidates(owner, source);
        return owner.InfusionTarget is { } chosen ? candidates.FirstOrDefault(i => i == chosen) : candidates.FirstOrDefault();
    }

    internal static bool Use(Actor owner, Item target, Func<bool> perform)
    {
        var previous = owner.InfusionTarget;
        owner.InfusionTarget = target;
        try { return perform(); }
        finally { owner.InfusionTarget = previous; }
    }

    public override void Apply(Game game, Actor target, int power, Actor? source, bool magic, int seed)
    {
        if (Resolve(target, null) is { } chosen)
            Enhancement.Apply(game, target, chosen);
    }
}
