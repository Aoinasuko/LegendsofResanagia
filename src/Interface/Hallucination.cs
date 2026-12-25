namespace Resanagia;

internal sealed partial class Adventure
{
    // A projection for sight only. Never replace an Actor or Item, even temporarily:
    // descriptions and targeting callbacks can outlive the current draw.
    readonly record struct Mirage(char Glyph, int Color, string Name)
    {
        public string Hint => Loc.T("Hallucination.Inspect", Glyph, Name);
        public Row InspectRow() => new($"{Glyph}  {Name}", Hint, null, Color);
    }

    static readonly Kind[] mirageItems = Enum.GetValues<Kind>();
    static readonly Rarity[] mirageColors = Enum.GetValues<Rarity>();

    // Sampling by ID keeps the map, sidebar and cursor in sync across redraws
    // and saves, without consuming either the combat or the world random stream.
    uint VisionSeed(int id) => WorldGen.Sample(g.Seed, id, (int)(g.Turn ^ (g.Turn >> 32)));

    string TargetName(Actor actor) => Illusion(actor)?.Name ?? actor.DisplayName(g);

    Mirage? Illusion(Actor actor)
    {
        if (P.Hallucination <= 0 || actor == P || Perception.Hidden(P, actor)) return null;
        var forms = CreatureDefinitions.Enemies;
        int start = (int)(VisionSeed(actor.Id) % forms.Length);
        for (int i = 0; i < forms.Length; i++)
        {
            var form = forms[(start + i) % forms.Length];
            if (form.Glyph == actor.Glyph || form.Name == actor.Species) continue;
            return new(form.Glyph, form.Color, Loc.Xml("Creatures", form.Name, "name", Loc.Label(form.Name)));
        }
        return null;
    }

    Mirage? Illusion(Item item)
    {
        if (P.Hallucination <= 0) return null;
        uint sample = VisionSeed(~item.Id);
        int start = (int)(sample % mirageItems.Length);
        for (int i = 0; i < mirageItems.Length; i++)
        {
            Kind form = mirageItems[(start + i) % mirageItems.Length];
            char glyph = DisplayRules.Symbols[form];
            if (glyph == Symbol(item)) continue;
            var color = mirageColors[(int)((sample >> 16) % mirageColors.Length)];
            return new(glyph, DisplayRules.Colors[color], ItemPrefixes.KindName(form));
        }
        return null;
    }
}
