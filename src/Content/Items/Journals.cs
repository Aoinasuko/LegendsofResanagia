namespace Resanagia;

public enum JournalTopic { Memo, Design, Item, Base, Craft, Cooking, Spell, Field }

// Text is the author's observation. Lessons use stable IDs or a design snapshot,
// never the translated text, a live Actor, or a reference to the original item.
public sealed record JournalEntry(JournalTopic Topic, string Key, string Title, string Text,
    ItemIdentity? Identity = null, FurnitureDesign? Design = null);

public partial class Item
{
    public List<JournalEntry>? Entries;
    internal List<JournalEntry>? Studies;
}

public partial class Game
{
    // Like KnownItems this is shared by the world's items, but only for this life.
    public List<JournalEntry> StudyNotes = [];
}

internal static class Journals
{
    internal const int MemoLimit = 240;
    internal static bool IsPage(Item item) => item.Kind == Kind.Journal ||
        item.Kind == Kind.Scroll && item.Effect == "白紙" && item.WonderId.Length == 0;

    internal static int Capacity(Item item) => !IsPage(item) ? 0 : item.Kind == Kind.Scroll ? 10 : item.Rarity switch
    {
        Rarity.Common => 50, Rarity.Uncommon => 100, Rarity.Rare => 150,
        Rarity.Epic => 200, Rarity.Legendary => 300, Rarity.Unique => int.MaxValue,
        _ => 0
    };

    internal static string Count(Item item) =>
        item.Kind == Kind.Scroll && item.Entries is not { Count: > 0 } ? "" :
        Loc.T("Journal.Count", item.Entries?.Count ?? 0,
            Capacity(item) == int.MaxValue ? Loc.T("Journal.Unlimited") : Capacity(item).ToString());

    internal static bool Accessible(Game g, Item item) => IsPage(item) && g.Player.Alive && !g.Player.Unconscious &&
        g.Player.Bag.Contains(item) && !Markets.Unpaid(item);

    internal static void Blank(Item page)
    {
        page.Entries = null;
        page.Formula = null;
        page.Effect = "白紙";
        page.Name = page.Appearance = "白紙";
        page.Identified = true;
        page.Price = 1;
        page.Power = 0;
        page.Recipe = "";
        page.Rarity = Rarity.Common;
        if (page.Kind != Kind.Scroll) return;
        page.BaseId = "blankScroll";
        page.Name = page.Appearance = ItemDefinitions.All[page.BaseId].Name;
    }

    // Plant knowledge is copied as a species entry (Field), never as an
    // uninformative "unknown" item report or a second note for every dish.
    static bool Reportable(Item item) => item.Identified && !IsPage(item) &&
        item.PlantId.Length == 0 && item.PlantIngredients == null &&
        item.Kind is Kind.Potion or Kind.Book or Kind.Scroll or Kind.Wand or Kind.Food or Kind.Weapon or Kind.Armor or Kind.Arrow;

    static JournalEntry Observation(Item item) =>
        new(JournalTopic.Item, "", item.Label, Society.Describe(item), item.Identity);

    internal static void Remember(Game g, Item item)
    {
        if (Reportable(item) && !g.StudyNotes.Any(e => e.Identity == item.Identity))
            g.StudyNotes.Add(Observation(item));
    }

    internal static string Reference(Item item) =>
        item.Studies?.Find(n => n.Identity == item.Identity) is { } note
            ? "\n\n" + Loc.T("Journal.Reference", note.Text) : "";

    internal static IEnumerable<JournalEntry> Known(Game g)
    {
        var p = g.Player;
        foreach (var design in p.Designs)
            yield return new(JournalTopic.Design, design.BaseId, design.Name, design.Description, Design: design);
        var possessions = p.Bag.Concat(Society.Equipped(p)).Where(i => !Markets.Unpaid(i) && Reportable(i));
        foreach (var note in g.StudyNotes.Concat(possessions.Select(Observation)).DistinctBy(e => e.Identity))
            yield return note;
        foreach (var id in p.KnownBases)
            if (ItemDefinitions.All.TryGetValue(id, out var def) && Creations.Allowed(def))
                yield return new(JournalTopic.Base, id, def.Label, Loc.T("Journal.Material"));

        var crafts = Discipline.Plans(g).Where(r => Smithing.Knows(p, r)).DistinctBy(r => r.Lesson);
        foreach (var r in crafts)
            yield return new(JournalTopic.Craft, r.Lesson, r.Binding ? Loc.T("Journal.Binding", r.Spell) : r.Name,
                r.Bench.Name + "\n" + string.Join(" + ", r.Costs.Select(c => $"{c.Label} × {c.Amount}")));
        foreach (var plan in Construction.Plans.Values.Where(r => p.Blueprints.Contains(r.Lesson)))
            yield return new(JournalTopic.Craft, plan.Lesson, plan.Name, plan.Description);
        foreach (var id in p.Blueprints)
            if (ItemDefinitions.All.TryGetValue(id, out var gear) && gear.Kind is Kind.Weapon or Kind.Armor)
                yield return new(JournalTopic.Craft, id, gear.Label, Loc.T("Journal.Smithing", Smithing.Units(gear)));

        foreach (var recipe in Cooking.Current(g).Where(r => p.KnownRecipes.Contains(r.Id)))
        {
            var dish = Cooking.Definition(recipe);
            yield return new(JournalTopic.Cooking, recipe.Id, dish.Name, Cooking.Ingredients(dish));
        }
        foreach (var name in p.Skills.Where(s => s != "渡りの術" && !SpellKnowledge.Unknown(p, s)))
        {
            string text = Discipline.Spell(g, name) is { } f ? Discipline.Describe(f) : Spellcraft.Details(name);
            yield return new(JournalTopic.Spell, name, Loc.Label(name), Loc.T("Journal.NoStock") + "\n" + text);
        }
        foreach (var field in p.FieldNotes)
            if (!p.Blueprints.Contains(field.Topic) && !p.KnownRecipes.Contains(field.Topic))
                yield return new(JournalTopic.Field, field.Topic, field.Title, field.Text);
    }

    internal static bool Contains(Item page, JournalEntry e) => page.Entries?.Any(n =>
        n.Topic == e.Topic && n.Key == e.Key && n.Identity == e.Identity && n.Design == e.Design) == true;

    internal static bool Write(Game g, Item page, JournalEntry entry)
    {
        if (!Accessible(g, page) || (page.Entries?.Count ?? 0) >= Capacity(page) ||
            entry.Topic == JournalTopic.Memo || Contains(page, entry) || !Known(g).Contains(entry)) return false;
        (page.Entries ??= []).Add(entry);
        g.Log(Loc.T("Journal.Written", entry.Title));
        return true;
    }

    internal static bool Memo(Game g, Item page, string text, JournalEntry? prior = null)
    {
        text = text.Trim();
        if (!Accessible(g, page) || text.Length is 0 or > MemoLimit || text.Any(char.IsControl)) return false;
        string title = text.Length > 20 ? text[..20] + "…" : text;
        JournalEntry entry = new(JournalTopic.Memo, "", title, text);
        if (prior == null)
        {
            if ((page.Entries?.Count ?? 0) >= Capacity(page)) return false;
            (page.Entries ??= []).Add(entry);
        }
        else
        {
            int index = page.Entries?.FindIndex(n => ReferenceEquals(n, prior)) ?? -1;
            if (prior.Topic != JournalTopic.Memo || index < 0) return false;
            page.Entries![index] = entry;
        }
        g.Log(Loc.T("Journal.MemoSaved"));
        return true;
    }

    internal static bool Erase(Game g, Item page, JournalEntry entry)
    {
        if (!Accessible(g, page) || page.Entries?.Remove(entry) != true) return false;
        g.Log(Loc.T("Journal.Deleted"));
        return true;
    }

    internal static bool Read(Game g, Item page, JournalEntry? chosen = null)
    {
        if (!Accessible(g, page) || page.Entries is not { Count: > 0 } entries ||
            chosen != null && !entries.Contains(chosen)) return false;
        int count = 0;
        foreach (var entry in entries)
            if ((chosen == null || entry == chosen) && Learn(g, entry)) count++;
        g.Log(Loc.T("Journal.Read", count));
        return true;
    }

    static bool Learn(Game g, JournalEntry entry)
    {
        var p = g.Player;
        string id = entry.Key;
        switch (entry.Topic)
        {
            case JournalTopic.Design when entry.Design is { } design:
                p.KnownBases.Add(design.BaseId);
                if (p.Designs.Contains(design)) return false;
                p.Designs.Add(design);
                return true;
            case JournalTopic.Base: return p.KnownBases.Add(id);
            case JournalTopic.Item when entry.Identity is { } identity:
                g.KnownItems.Add(identity);
                if (ItemDefinitions.All.ContainsKey(identity.Base)) p.KnownBases.Add(identity.Base);
                if (g.StudyNotes.Any(n => n.Identity == identity)) return false;
                g.StudyNotes.Add(entry);
                return true;
            case JournalTopic.Craft: return p.Blueprints.Add(id);
            case JournalTopic.Cooking: return p.KnownRecipes.Add(id);
            case JournalTopic.Spell:
                if (p.Skills.Contains(id)) return p.UntriedSpells.Remove(id);
                if (Discipline.Spell(g, id) is { } formula) Arcana.Study(p, formula);
                p.Skills.Add(id);
                p.SpellRanks.TryAdd(id, 1);
                p.SpellStocks[id] = 0;
                return true;
            case JournalTopic.Field:
                return PlantKnowledge.Record(p, new(id, entry.Title, entry.Text));
            default: return false;
        }
    }
}
