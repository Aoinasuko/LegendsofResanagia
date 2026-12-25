namespace Resanagia;

public partial class Actor
{
    public int CharmTurns, CharmRecovery;
    public int? CharmerId;
}

public sealed class Effect_Charm : Effect_Behavior
{
    public override void Apply(Game game, Actor target, int power, Actor? source, bool magic, int seed)
    {
        // Flora has already checked mental resistance and, for spells, magic resistance.
        if (target.Role == Role.Boss || target.CharmRecovery > 0 || Sim.Controlled(target)) return;
        bool party = source == game.Player || source is { Companion: true };
        bool directed = source is { Alive: true } && source != target;
        if (directed && party && target.CanBePet && !target.Companion && target.BandId == 0 &&
            target.CaravanId == 0 && !target.Detained)
        {
            target.CharmTurns = target.Alert = 0;
            target.CharmerId = null;
            target.Pursuit = null;
            target.ChargingSkill = null;
            Society.Join(game, target);
            return;
        }

        if (directed)
        {
            target.CharmTurns = Math.Clamp(power + 1, 2, 6);
            target.CharmerId = source!.Id;
            target.ChargingSkill = null;
        }
        else target.CharmTurns = Math.Max(target.CharmTurns, Math.Clamp(power * 2, 2, 12));

        if (Sim.Witnessed(game, source, target))
            game.Log(Loc.T(directed ? "Charm.Control" : "Charm.Daze",
                target == game.Player ? Loc.T("Text.SimCombat.Who.01") : target.DisplayName(game)));
    }
}

public static partial class Sim
{
    internal static bool Controlled(Actor a) => a.CharmTurns > 0 && a.CharmerId.HasValue;

    static void TickCharm(Game g, Actor a)
    {
        if (a.CharmRecovery > 0) a.CharmRecovery--;
        if (a.CharmTurns <= 0) return;
        if (--a.CharmTurns > 0 && (a.CharmerId == null || Originator(g, a.CharmerId) is { Alive: true })) return;
        ReleaseCharm(g, a);
    }

    static void ReleaseCharm(Game g, Actor a)
    {
        // Give the victim a chance to act even in a lingering cloud or under repeated casts.
        if (a.CharmerId.HasValue) a.CharmRecovery = 3;
        a.CharmTurns = 0;
        a.CharmerId = null;
        if (a == g.Player && a.Alive) g.Log(Loc.T("Charm.End"));
    }

    static bool CharmStalls(Game g, Actor a)
    {
        if (a.CharmTurns <= 0 || a.CharmerId != null || g.Roll(3) != 0) return false;
        if (a == g.Player) g.Log(Loc.T("Charm.Stall"));
        return true;
    }

    // Drain forced actions only after the original command unwinds. Tick itself
    // never recurses. Duration uses world time and each action costs normal time.
    internal static void ResolveCharm(Game g)
    {
        Actor p = g.Player;
        bool won = g.Won;
        // One very slow action may span both recovery and a new spell. Do
        // not chain a second spell into this batch of forced actions.
        long until = g.Turn + p.CharmTurns;
        while (p.Alive && Controlled(p) && !Immobilized(p) && p.Sleep == 0 && g.Won == won && g.Turn < until)
        {
            if (Originator(g, p.CharmerId) is not { Alive: true } caster)
            {
                ReleaseCharm(g, p);
                return;
            }
            int speed = Speed(p);
            // A hostile caster may turn us against a companion. Never bump an
            // unrelated bystander, fire a selected arrow or consume an item.
            var friend = caster.Hostile ? g.Actors.Find(a => a.Companion && a.Alive && a != caster &&
                p.Distance(a) == 1 && CanSee(g, a)) : null;
            if (friend != null) Strike(g, p, friend);
            else if (caster.Z == p.Z)
            {
                var steps = Steps.Where(s =>
                {
                    int x = p.X + s.X, y = p.Y + s.Y;
                    if (!g.Inside(x, y, p.Z)) return false;
                    var tile = g.At(x, y, p.Z);
                    return tile.Walkable && !tile.Aquatic && tile.Terrain != Terrain.Lava &&
                        (p.Z == 0 || WaterPassage(g.At(p.X, p.Y, p.Z), tile)) && g.Occupant(x, y, p.Z) == null;
                }).ToArray();
                if (steps.Length > 0)
                {
                    var step = steps.MinBy(s => caster.Distance(p.X + s.X, p.Y + s.Y, p.Z));
                    Move(g, step.X, step.Y);
                }
            }
            BaseKnowledge.Observe(g);
            Markets.Moved(g);
            Detention.Follow(g);
            SpendAction(g, speed);
            Scenarios.Evaluate(g);
        }
    }

    sealed partial class Neighborhood
    {
        bool CharmedAction(Actor a)
        {
            if (Originator(g, a.CharmerId) is not { Alive: true } caster)
            {
                ReleaseCharm(g, a);
                return false;
            }
            // Temporary control does not change ownership, justice or allegiance.
            Actor? foe;
            if (caster.Hostile && !caster.Companion)
            {
                foe = Nearest(a, 8, c => c.Companion && c != caster);
                if (p.Distance(a) <= (foe?.Distance(a) ?? 8) && !Perception.Hidden(a, p) &&
                    Clear(g, a.X, a.Y, p.X, p.Y, a.Z)) foe = p;
            }
            else foe = Nearest(a, 8, c => c.Hostile && !c.Companion && c != caster);
            var goal = foe ?? caster;
            if (foe != null && a.Distance(foe) <= 1) Strike(g, a, foe);
            else if (goal.Z == a.Z) Approach(a, goal.X, goal.Y);
            return true;
        }
    }
}
