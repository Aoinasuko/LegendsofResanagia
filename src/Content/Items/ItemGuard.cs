namespace Resanagia;

public partial class Game
{
    // A single blow may also apply a coating, a spell and several elemental rules.
    // These fields belong to the current call stack only, never to a save.
    internal int ItemImpactDepth;
    internal HashSet<Item>? ProtectedInImpact;
    internal HashSet<Item>? OiledInImpact;
    internal HashSet<(int X, int Y, int Z)>? BurningRopes;
}

internal static class ItemGuard
{
    // One point per affected item per impact, including the last point at +1.
    // Separate attacks on the same turn must each be able to cause damage.
    internal readonly struct Impact : IDisposable
    {
        readonly Game game;
        public Impact(Game g)
        {
            game = g;
            game.ItemImpactDepth++;
        }

        public void Dispose()
        {
            if (--game.ItemImpactDepth != 0) return;
            game.ProtectedInImpact?.Clear();
            game.OiledInImpact?.Clear();
            // Finish every dose of the hit before a fall can move the target.
            if (game.BurningRopes is not { } ropes) return;
            game.BurningRopes = null;
            foreach (var (x, y, z) in ropes) Sim.BurnRope(game, x, y, z);
        }
    }

    // A single waterproof coating protects a container and all its contents.
    // Even if it washes off, the entire current exposure is covered.
    internal static bool RepelsWater(Game? g, Actor owner, Item item)
    {
        if (item.Waterproof || g?.OiledInImpact?.Contains(item) == true) return true;
        if (!item.Oiled) return false;
        if (g == null) return true;
        if (g.ItemImpactDepth > 0) (g.OiledInImpact ??= []).Add(item);
        if (Sim.EffectRoll(g, 100) < 5)
        {
            item.Oiled = false;
            if (owner == g.Player || owner.Companion) g.Log(Loc.T("Water.OilLost", item.Label));
        }
        return true;
    }

    internal static bool Blocks(Game? g, Actor owner, Item item)
    {
        if (item.Rarity == Rarity.Unique || g?.ProtectedInImpact?.Contains(item) == true) return true;
        if (item.Enhancement <= 0) return false;
        if (g is { ItemImpactDepth: > 0 }) (g.ProtectedInImpact ??= []).Add(item);
        if (g != null && (owner == g.Player || owner.Companion))
            g.Log(Loc.T("ItemGuard.Absorb", item.Label, item.Enhancement - 1));
        item.Enhancement--;
        return true;
    }

    internal static bool Damage(Game g, Actor owner, Item item, int amount)
    {
        if (amount <= 0 || item.Durability <= 0 || Blocks(g, owner, item)) return false;
        item.Durability = Math.Max(0, item.Durability - amount);
        if (item.Durability == 0 && item.Kind is Kind.Weapon or Kind.Armor) Stats.Refresh(owner);
        return true;
    }
}
