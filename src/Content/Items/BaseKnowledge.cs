namespace Resanagia;

public partial class Actor
{
    public HashSet<string> KnownBases = [];
}

internal static class BaseKnowledge
{
    // Knowledge belongs to the character. Never look through closed containers,
    // unidentified stock or the full world catalogue to populate this list.
    public static void Learn(Actor actor, Item item)
    {
        if (Smithing.IsBench(item) && item.NameKnown && !Markets.Unpaid(item))
            actor.Blueprints.Add(Construction.Plans[item.BaseId].Lesson);
        else if (ItemDefinitions.All.ContainsKey(item.BaseId)) actor.KnownBases.Add(item.BaseId);
    }

    public static void Observe(Game g)
    {
        var actor = g.Player;
        foreach (var item in actor.Bag.Concat(Society.Equipped(actor)))
        {
            if (!item.NameKnown || Markets.Unpaid(item)) continue;
            Learn(actor, item);
            // A known potion can become a lamp or go into storage before it is used.
            Journals.Remember(g, item);
        }
    }
}
