namespace Resanagia;

public partial class Item
{
    // Cooking removes PlantId (a dish is not a raw specimen). Keep ingredient
    // IDs for learning, including dishes put away for a later traveller.
    public string[]? PlantIngredients;
    internal Game? FloraWorld;
}

internal static class PlantKnowledge
{
    // Field notes already belong to one traveller and can be copied to a journal.
    // The original plant topic is a complete monograph bought from an informant.
    static string Taste(string id) => "PlantEffect/" + id;
    internal static bool KnowsEcology(Actor reader, Plant plant) =>
        reader.FieldNotes.Any(n => n.Topic == plant.Id);
    internal static bool KnowsEffect(Actor reader, Plant plant) => KnowsEffect(reader, plant.Id);
    static bool KnowsEffect(Actor reader, string id)
    {
        string taste = Taste(id);
        return reader.FieldNotes.Any(n => n.Topic == id || n.Topic == taste);
    }

    internal static IEnumerable<string> Species(Item item) => item.PlantId.Length > 0
        ? [item.PlantId] : item.PlantIngredients ?? [];

    internal static string NutId(WildFood nut) => "Nut/" + nut.Name;
    internal static bool KnowsNut(Actor reader, WildFood nut) => KnowsEffect(reader, NutId(nut));
    internal static void LearnNut(Game g, WildFood nut)
    {
        if (KnowsNut(g.Player, nut)) return;
        string effect = nut.Poison == 0 ? Loc.T("Flora.Harmless") : Flora.Amount(Essence.Poison, nut.Poison);
        g.Player.FieldNotes.Add(new(NutId(nut), Loc.T("Flora.Note", nut.Name), effect));
        g.Log(Loc.T("Flora.Tasted", nut.Name, effect));
    }

    internal static bool Hidden(Item item)
    {
        if (item.PlantId.Length == 0 && item.PlantIngredients == null) return false;
        return item.FloraWorld is not { } g || Species(item).Any(id => !KnowsEffect(g.Player, id));
    }

    internal static bool NeedsAppraisal(Game g, Item item)
    {
        if (!item.Identified) return true;
        if (item.PlantId.Length == 0 && item.PlantIngredients == null) return false;
        return Species(item).Any(id => !g.Player.FieldNotes.Any(n => n.Topic == id));
    }

    internal static string Details(Game g, Item item) =>
        item.PlantId.Length != 0 && g.Plants.Find(p => p.Id == item.PlantId) is { } plant
            ? Flora.Describe(plant, g.Player) : "";

    internal static FieldNote Note(Plant plant) =>
        new(plant.Id, Loc.T("Flora.Note", Loc.Label(plant.Name)), Flora.Describe(plant));

    internal static FieldNote EffectNote(Actor reader, Plant plant) =>
        new(Taste(plant.Id), Loc.T("Flora.Taste", Loc.Label(plant.Name)), Flora.Describe(plant, reader, tasted: true));

    // A complete entry supersedes an earlier taste report. Reading an older
    // field journal must not put the incomplete report back into the index.
    internal static bool Record(Actor reader, FieldNote note)
    {
        if (reader.FieldNotes.Any(n => n.Topic == note.Topic || Taste(n.Topic) == note.Topic)) return false;
        string partial = Taste(note.Topic);
        reader.FieldNotes.RemoveAll(n => n.Topic == partial);
        reader.FieldNotes.Add(note);
        return true;
    }

    internal static void Learn(Game g, Item item, bool appraisal)
    {
        if (item.PlantId.Length == 0 && item.PlantIngredients == null) return;
        item.FloraWorld = g;
        foreach (var id in Species(item))
        {
            if (g.Plants.Find(p => p.Id == id) is not { } plant)
            {
                if (g.WildFoods.Find(f => f.Type == "木の実" && NutId(f) == id) is { } nut) LearnNut(g, nut);
                continue;
            }
            if (KnowsEcology(g.Player, plant)) continue;
            if (appraisal)
            {
                Record(g.Player, Note(plant));
                g.Log(Loc.T("Flora.Appraised", Loc.Label(plant.Name)));
            }
            else if (!KnowsEffect(g.Player, plant))
            {
                g.Player.FieldNotes.Add(EffectNote(g.Player, plant));
                g.Log(Loc.T("Flora.Tasted", Loc.Label(plant.Name), Flora.Amount(plant.Effect, plant.Power)));
            }
        }
    }
}
