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
        caster.Role == Role.Player && name != "渡りの術" && caster.SpellStocks.TryGetValue(name, out int count) ? count : null;

    internal static bool Check(Game g, Actor caster, string name)
    {
        if (!caster.Alive) return false;
        if (caster.Silenced > 0)
        {
            if (caster == g.Player) g.Log("沈黙しているため詠唱できない。");
            return false;
        }
        if (caster != g.Player || Remaining(caster, name) != 0) return true;
        g.Log($"{SpellKnowledge.Label(caster, name)}のストックがない。魔法書を読み直そう。");
        return false;
    }
}

internal static class Mana
{
    const int HpPerMp = 5;
    internal static int VitalCost(Actor caster, int cost) => Math.Max(0, cost - caster.Mp) * HpPerMp;
    internal static bool CanPay(Game g, Actor caster, int cost) =>
        caster.Alive && caster.Silenced <= 0 && (caster.Mp >= cost || caster == g.Player && caster.HasVitality);

    // Call only once the spell and its target are valid. Reserve MP before
    // resolving any effects that might replenish the caster's mana.
    internal static int Reserve(Game g, Actor caster, string spell, int cost)
    {
        int loss = VitalCost(caster, cost);
        caster.Mp = Math.Max(0, caster.Mp - cost);
        if (caster == g.Player)
        {
            SpellKnowledge.Reveal(g, spell);
            if (SpellStock.Remaining(caster, spell) is > 0 && --caster.SpellStocks[spell] == 0)
                g.Log($"{spell}のストックを使い切った。魔法書を読むと補充できる。");
        }
        return loss;
    }

    // The spell has already taken effect (or missed). Its own healing cannot
    // erase this price, and passing out cannot cancel an accepted action.
    internal static bool Complete(Game g, int loss)
    {
        if (loss == 0) return true;
        var p = g.Player;
        bool awake = !p.Unconscious;
        p.VitalLoss += loss;
        Sim.SyncVitality(p);
        if (Sim.OrganDeath(g, p)) return true;
        g.Log($"魔力が {loss / HpPerMp} MP 足りず、全体HPを {loss} 失った。");
        if (awake && p.Unconscious) g.Log("あなたは意識を失った。" + Sim.VitalStatus(p));
        return true;
    }

    internal static bool Pay(Game g, Actor caster, string spell, int cost) =>
        Complete(g, Reserve(g, caster, spell, cost));
}
