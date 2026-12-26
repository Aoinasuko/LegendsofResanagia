using System.Text.Json.Serialization;

namespace Resanagia;

public partial class Actor
{
    // Merchant bags also double as shop stock or cargo. NPC funds stay separate
    // until an heir becomes the player. The player has no second balance.
    [JsonInclude] internal int NpcGold;
    [JsonIgnore]
    public int Gold
    {
        get => Role == Role.Player ? Coinage.Balance(Bag) : NpcGold;
        set
        {
            int next = Math.Max(0, value);
            if (Role != Role.Player) { NpcGold = next; return; }
            int delta = next - Gold;
            if (delta > 0) Coinage.Add(null, this, delta);
            else if (delta < 0) Coinage.Spend(Bag, -delta);
        }
    }

    public void ReceiveGold(Game game, int amount)
    {
        if (amount <= 0) return;
        if (Role == Role.Player) Coinage.Add(game, this, amount);
        else NpcGold = (int)Math.Min(int.MaxValue, (long)NpcGold + amount);
    }
}

internal static class Coinage
{
    static bool Spendable(Item i) => i.Kind == Kind.Gold && i.Coins > 0 && !Markets.Unpaid(i);

    public static int Balance(List<Item> items)
    {
        long total = 0;
        foreach (var i in items)
            if (Spendable(i)) total += i.Coins;
        return (int)Math.Min(int.MaxValue, total);
    }

    public static void Spend(List<Item> items, int amount)
    {
        for (int j = items.Count - 1; j >= 0 && amount > 0; --j)
        {
            var pile = items[j];
            if (!Spendable(pile)) continue;
            int paid = Math.Min(pile.Coins, amount);
            pile.Coins -= paid;
            amount -= paid;
            if (pile.Coins == 0) items.RemoveAt(j);
        }
    }

    public static void Add(Game? game, Actor owner, int amount)
    {
        var items = owner.Bag;
        amount = Math.Min(amount, int.MaxValue - Balance(items));
        if (amount <= 0) return;
        var pile = items.Find(i => Spendable(i) && !i.Stolen);
        if (pile != null)
        {
            pile.Coins += amount;
            if (pile.Id == 0 && game != null) ItemDefinitions.Materialize(game, pile);
            return;
        }
        owner.ReceiveItem(Create(game, amount, false));
    }

    internal static Item Create(Game? game, int amount, bool stolen)
    {
        // Setting Gold on an unplaced actor has no Game ID allocator. Assign
        // the ID when the draft enters the world via a grant, transfer or drop.
        var def = ItemDefinitions.All["gold"];
        var fresh = def.Create(0, def.Materials.Single());
        fresh.Coins = amount;
        fresh.Stolen = stolen;
        return game == null ? fresh : ItemDefinitions.Materialize(game, fresh);
    }

    // The caller has checked ownership, distance, traps and destination capacity.
    // Moving the last coin transfers the pile itself. A split receives a new ID.
    public static bool Move(Game g, List<Item> from, List<Item> to, Item pile, int count, Item? merge)
    {
        if (!Spendable(pile) || count <= 0 || count > pile.Coins || !from.Contains(pile)) return false;
        if (to == g.Player.Bag && count > int.MaxValue - Balance(to) ||
            merge != null && count > int.MaxValue - merge.Coins)
        {
            g.Log(Loc.T("Gold.TooMany"));
            return false;
        }
        var moved = pile;
        if (count == pile.Coins) from.Remove(pile);
        else
        {
            pile.Coins -= count;
            if (merge == null) moved = Create(g, count, pile.Stolen);
        }
        if (merge != null) merge.Coins += count;
        else
        {
            if (moved.Id == 0) ItemDefinitions.Materialize(g, moved);
            if (to == g.Ground) (moved.X, moved.Y, moved.Z) = (g.Player.X, g.Player.Y, g.Player.Z);
            if (to == g.Player.Bag) g.Player.ReceiveItem(moved);
            else to.Add(moved);
        }
        return true;
    }

    public static Item? Matching(List<Item> items, Item incoming, Actor? at = null) =>
        items.Find(i => Spendable(i) && i.Stolen == incoming.Stolen && (at == null || at.Distance(i.X, i.Y, i.Z) == 0));
}
