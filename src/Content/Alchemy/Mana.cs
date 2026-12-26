namespace Resanagia;

public partial class Actor
{
    // Only spells learned from books have entries. Keep zeroes so a spell
    // cannot become unlimited by spending its final use.
    public Dictionary<string, int> SpellStocks = [];
    public int Silenced;
}

internal static class SpellStock
{
    internal static int? Remaining(Actor caster, string name) =>
        caster.Role == Role.Player && caster.SpellStocks.TryGetValue(name, out int count) ? count : null;

    internal static bool Check(Game g, Actor caster, string name)
    {
        if (!caster.Alive) return false;
        if (caster.Silenced > 0)
        {
            if (caster == g.Player) g.Log(Loc.T("Log.Mana.Check.01"));
            return false;
        }
        if (caster != g.Player || Remaining(caster, name) != 0) return true;
        g.Log(Loc.T("Log.Mana.Check.02", SpellKnowledge.Label(caster, name)));
        return false;
    }
}

internal static class Mana
{
    const int HpPerMp = 5;
    static int BaseVitalCost(Actor caster, int cost) => Math.Max(0, cost - caster.Mp) * HpPerMp;
    internal static int VitalCost(Game g, Actor caster, int cost) => g.IncomingDamage(caster, BaseVitalCost(caster, cost));
    internal static bool CanPay(Game g, Actor caster, int cost) =>
        caster.Alive && caster.Silenced <= 0 && (caster.Mp >= cost || caster == g.Player && caster.HasVitality);

    // Call only once the spell and its target are valid. Reserve MP before
    // resolving any effects that might replenish the caster's mana.
    internal static int Reserve(Game g, Actor caster, string spell, int cost)
    {
        int loss = BaseVitalCost(caster, cost);
        caster.Mp = Math.Max(0, caster.Mp - cost);
        if (caster == g.Player)
        {
            SpellKnowledge.Reveal(g, spell);
            if (SpellStock.Remaining(caster, spell) is > 0 && --caster.SpellStocks[spell] == 0)
                g.Log(Loc.T("Log.Mana.Reserve.01", spell));
        }
        return loss;
    }

    // The spell has already taken effect (or missed). Its own healing cannot
    // erase this price, and passing out cannot cancel an accepted action.
    internal static bool Complete(Game g, int baseLoss)
    {
        if (baseLoss == 0) return true;
        var p = g.Player;
        bool awake = !p.Unconscious;
        int loss = g.IncomingDamage(p, baseLoss);
        p.VitalLoss += loss;
        Sim.SyncVitality(p);
        if (Sim.OrganDeath(g, p)) return true;
        g.Log(Loc.T("Log.Mana.Complete.01"));
        if (awake && p.Unconscious) g.Log(Loc.T("Log.Mana.Complete.02"));
        return true;
    }

    internal static bool Pay(Game g, Actor caster, string spell, int cost) =>
        Complete(g, Reserve(g, caster, spell, cost));
}
