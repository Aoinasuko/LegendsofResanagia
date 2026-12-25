namespace Resanagia;

// Core XML and installed XML go through exactly the same type and timing checks.
public sealed class Passive_Regenerate : Passive_Behavior
{
    public override void OnTick(Game game, Actor owner)
    {
        if (game.Turn % 6 == 0) Sim.NaturalHeal(owner);
    }
}

public sealed class Passive_FastMind : Passive_Behavior
{
    public override void OnTick(Game game, Actor owner)
    {
        if (game.Turn % 3 == 0) owner.Mp = Math.Min(owner.MaxMp, owner.Mp + 1);
    }
}

public sealed class Item_Torch : Item_Usable
{
    public override UseResult OnUse(Game game, Actor user, Item item)
    {
        user.Torch += item.EffectivePower;
        game.Log(Loc.T("Core.Torch.Lit", user.Torch));
        return UseResult.Consume;
    }
}

public sealed class Effect_Regrow : Effect_Behavior
{
    public override void Apply(Game game, Actor target, int power, Actor? source, bool magic, int seed)
    {
        int healed = AnatomyRules.Regrow(target, game);
        if (healed >= 0 && Sim.Witnessed(game, source, target))
            game.Log(Loc.T("Core.Regrow.Part", target.DisplayName(game), Loc.Label(Sim.BodyPart(target, healed))));
        else if (target == game.Player) game.Log(Loc.T("Core.Regrow.None"));
    }
}
