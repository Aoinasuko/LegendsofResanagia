namespace Resanagia;

// The title identifies a design, not a physical copy. Changing an item's level,
// durability or random enchantments must not erase a learned name.
public readonly record struct ItemIdentity(Kind Kind, string Base, string Name, string Effect, string Formula, int Relic);

public partial class Game
{
    public HashSet<ItemIdentity> KnownItems = [];
}

public partial class Item
{
    // Shared with this world only. Catalog copies inherit the reference, and
    // the save stores one set of names, never one copy per physical item.
    internal HashSet<ItemIdentity>? Names;
    internal ItemIdentity Identity => new(Kind, BaseId, Name, Effect,
        Kind == Kind.Manual ? ArtId.ToString() : Formula?.Id ?? "", Rarity == Rarity.Unique ? Id : 0);
    public bool NameKnown => Identified || Names?.Contains(Identity) == true;
}

internal static class ItemKnowledge
{
    public static Item Track(Game g, Item item)
    {
        item.Names = g.KnownItems;
        item.Studies = g.StudyNotes;
        if (item.PlantId.Length > 0 || item.PlantIngredients != null) item.FloraWorld = g;
        foreach (var inside in item.Contents) Track(g, inside);
        return item;
    }

    public static void Restore(Game g)
    {
        foreach (var i in g.Ground.Concat(g.Catalog)) Track(g, i);
        foreach (var a in g.Actors.Append(g.Player).Concat(g.Branches.SelectMany(b => b.People)))
            foreach (var i in a.Bag.Concat(Society.Equipped(a))) Track(g, i);
        foreach (var branch in g.Branches)
            foreach (var i in branch.Goods) Track(g, i);
        foreach (var camp in g.Camps)
            foreach (var i in camp.Spoils) Track(g, i);
        foreach (var discovery in g.Discoveries) Track(g, discovery.Product);
        foreach (var work in g.Furnishings.Values)
        {
            if (work.StationItem != null) Track(g, work.StationItem);
            foreach (var i in work.Suits.Values) Track(g, i);
        }
    }

    // Only a successful action, never a preview, should call this method.
    public static void Learn(Game g, Item item)
    {
        if (item.Name.Length == 0) return;
        if (item.Names != g.KnownItems)
        {
            Track(g, item);
            foreach (var held in g.Player.Bag) Track(g, held);
        }
        BaseKnowledge.Learn(g.Player, item);
        Journals.Remember(g, item);
        if (!g.KnownItems.Add(item.Identity) || item.Identified || item.Kind == Kind.Book) return;
        g.Log(Loc.T("Items.Learned", item.Label));
    }
}

public partial class Actor
{
    public Dictionary<string, int> UntriedSpells = [];
    public int LastUntriedSpell;
}

internal static class SpellKnowledge
{
    public static bool Unknown(Actor actor, string name) => actor.UntriedSpells.ContainsKey(name);
    public static string Label(Actor actor, string name) =>
        actor.UntriedSpells.TryGetValue(name, out int number) ? $"不明な魔法 #{number}" : name;

    // A description in a journal or a conversation conveys the spell's
    // identity and school. It never supplies charges or changes its power.
    internal static bool LearnTheory(Game g, string name)
    {
        var p = g.Player;
        if (p.Skills.Contains(name)) return p.UntriedSpells.Remove(name);
        if (Discipline.Spell(g, name) is { } formula) Arcana.Study(p, formula);
        p.Skills.Add(name);
        p.SpellRanks.TryAdd(name, 1);
        p.SpellStocks[name] = 0;
        return true;
    }

    public static void Reveal(Game g, string name)
    {
        if (g.Player.UntriedSpells.Remove(name, out int number))
            g.Log($"【魔法の知識】不明な魔法 #{number} は「{name}」だった。");
    }
}
