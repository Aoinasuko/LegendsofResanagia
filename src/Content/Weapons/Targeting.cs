namespace Resanagia;

public partial class Game
{
    // A temporary selection, never a reference in a world save or an heir's target.
    (Actor Hero, Actor Enemy)? targetLock;

    internal Actor? LockedTarget
    {
        get
        {
            if (targetLock is not { } pair) return null;
            if (pair.Hero == Player && Player.Alive && pair.Enemy is { Alive: true, Hostile: true, Companion: false } &&
                Sim.CanSee(this, pair.Enemy) && Actors.Contains(pair.Enemy)) return pair.Enemy;
            targetLock = null;
            return null;
        }
        set => targetLock = value == null ? null : (Player, value);
    }

    // Keep the selection even beyond weapon range. Each action validates range
    // again, so a nearer enemy can never silently replace a visible target.
    internal Actor? PreferredEnemy(int range) => LockedTarget ?? Actors.Where(a =>
        a.Alive && a.Hostile && !a.Companion && a.Distance(Player) <= range && Sim.CanSee(this, a))
        .MinBy(a => a.Distance(Player));
}
