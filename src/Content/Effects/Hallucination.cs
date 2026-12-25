namespace Resanagia;

public partial class Actor
{
    public int Hallucination;
}

public sealed class Effect_Hallucination : Effect_Behavior
{
    public override void Apply(Game game, Actor target, int power, Actor? source, bool magic, int seed)
    {
        if (target == game.Player && target.Hallucination == 0)
            game.Log(Loc.T("Hallucination.Begin"));
        target.Hallucination = Math.Max(target.Hallucination, power * 2);
    }
}
