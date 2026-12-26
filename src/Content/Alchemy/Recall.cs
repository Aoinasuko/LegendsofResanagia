namespace Resanagia;

internal static class Recall
{
    internal const string Spell = "帰還";
    internal const int Turns = 5;
    internal static bool IsScroll(Item item) => item.Kind == Kind.Scroll && item.Effect == Spell &&
        item.WonderId.Length == 0 && item.Formula == null;

    internal static bool Safe(Game g, int x, int y, int z) => g.Inside(x, y, z) &&
        g.At(x, y, z) is { Passable: true, Aquatic: false, Trap: null, Flood: null, Terrain: not (Terrain.Lava or Terrain.Water or Terrain.Fall) }
        && !Cooking.Burning(g, x, y, z) && Discipline.At(g, x, y, z) == null;

    static (int X, int Y)[] Landings(Game g, Site destination, int count)
    {
        var occupied = g.Actors.Append(g.Player).Where(a => a.Alive && a.Z == 0)
            .Select(a => (a.X, a.Y)).ToHashSet();
        return g.Cells(destination, 0).Where(c => !occupied.Contains((c.X, c.Y)) &&
                c.Tile.Facility == Facility.None && c.Tile.ShelfId == 0 && Safe(g, c.X, c.Y, 0))
            .OrderBy(c => Math.Abs(c.X - destination.X) + Math.Abs(c.Y - destination.Y))
            .Take(count).Select(c => (c.X, c.Y)).ToArray();
    }

    internal static bool Invoke(Game g, Site destination, Item? scroll)
    {
        var p = g.Player;
        bool Fail(string key) { g.Log(Loc.T(key)); return false; }
        if (!p.Alive || p.Unconscious || !g.VisitedSites.Contains(destination.Id) ||
            g.Site(destination.Id) != destination) return Fail("Recall.Unvisited");
        if (p.Bag.Any(Markets.Unpaid)) return Fail("Recall.Unpaid");
        int cost = Talents.Cost(p, Spell);
        if (scroll == null)
        {
            if (!p.Skills.Contains(Spell) || !SpellStock.Check(g, p, Spell) || !Mana.CanPay(g, p, cost)) return false;
        }
        else if (!p.Bag.Contains(scroll) || !IsScroll(scroll)) return false;

        Actor[] Party() => g.Actors.Where(a => a.Alive && a.Companion && a.Z == p.Z && p.Distance(a) <= 5).Prepend(p).ToArray();
        int count = Party().Length;
        if (Landings(g, destination, count).Length < count) return Fail("Recall.Blocked");
        int loss = 0;
        if (scroll == null) loss = Mana.Reserve(g, p, Spell, cost);
        else
        {
            p.Bag.Remove(scroll);
            ItemKnowledge.Learn(g, scroll);
            if (ModHooks.Active) ModHooks.Used(g, p, scroll);
        }
        g.Log(Loc.T("Recall.Begin", destination.Name));
        // Wind-up happens at the origin. Exactly five world ticks, no extra action tick.
        for (int n = 0; n < Turns; n++)
        {
            Sim.Tick(g);
            if (!p.Alive) return true;
            if (p.Sleep > 0 || Sim.Immobilized(p) || Sim.Controlled(p))
            {
                g.Log(Loc.T("Recall.Interrupted"));
                return Mana.Complete(g, loss);
            }
        }
        var party = Party();
        var spots = g.Site(destination.Id) == destination ? Landings(g, destination, party.Length) : [];
        if (spots.Length < party.Length)
        {
            g.Log(Loc.T("Recall.Blocked"));
            return Mana.Complete(g, loss);
        }
        for (int i = 0; i < party.Length; ++i)
            (party[i].X, party[i].Y, party[i].Z) = (spots[i].X, spots[i].Y, 0);
        foreach (var actor in party) Sim.Arrive(g, actor);
        if (scroll == null) Talents.TrainSpell(g, p, Spell);
        g.Log(Loc.T("Recall.Arrived", destination.Name));
        return Mana.Complete(g, loss);
    }
}
