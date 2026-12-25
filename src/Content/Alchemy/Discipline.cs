namespace Resanagia;

public enum Shape { 通常, 罠, 発射物, 接触, 光線, 自己中心, 霧, 飛散, 液溜まり, 塗布 }
public sealed record Dose(Essence Effect, int Power, int Chance, Delivery Method = Delivery.直接, Trigger When = Trigger.接触)
{
    public int Seed { get; init; }
    public Essence? Content { get; init; }
}
public sealed record Formula(string Id, string Name, int Year, int SiteId, string PlantId, string LiquidId,
    Dose[] Effects, string Parent, bool Spell, bool Offensive, int Cost, int Range, int Radius, Shape Form = Shape.通常, int Duration = 0)
{
    public string Profile { get; init; } = "";
}
public sealed record Liquid(string Id, string Name, string Source, Essence Effect, int Power);

public partial class Game
{
    public List<Formula> Formulas = [];
    public List<Liquid> Liquids = [];
}

public partial class Item
{
    // Keep the actual formula on a physical item so that later discoveries
    // cannot change potions, books, scrolls or coated arrows already in play.
    public Formula? Formula;
}

internal static partial class Discipline
{
    public static IEnumerable<Formula> Spells(Game g) => g.Formulas.Where(f => f.Spell && f.Year <= g.Year);
    public static Formula? Spell(Game g, string name) =>
        g.Formulas.Find(f => f.Spell && f.Year <= g.Year && f.Name == name) ?? FixedFormulas.Spell(g, name);
    public static IEnumerable<Formula> Potions(Game g) => g.Formulas.Where(f => !f.Spell && f.Year <= g.Year);

    public static string Describe(Formula f, int bonus = 0, bool fromWand = false) =>
        DeliveryNotes(f, fromWand) + "\n" + string.Join("\n", f.Effects.Select(d => Exposure.Description(d, bonus)));

    internal static string DeliveryNotes(Formula f, bool noMana)
    {
        string area = f.Form == Shape.光線 ? Loc.T("Text.Discipline.Describe.01") : f.Radius > 0 ? Loc.T("Text.Discipline.Describe.02", f.Radius) : Loc.T("Text.Discipline.Describe.03");
        string text = f.Spell ? Loc.T("Text.Discipline.Describe.04", f.Form, (noMana ? 0 : f.Cost), f.Range, area) : Loc.T("Text.Discipline.Describe.05", f.Form, f.Range, area);
        if (f.Duration > 0) text += Loc.T("Text.Discipline.Describe.06", f.Duration) + (f.Form == Shape.罠 ? Loc.T("Text.Discipline.Describe.07") : "");
        if (f.Effects.Any(d => d.When == Trigger.滞在))
            text += Loc.T("Text.Discipline.Describe.08");
        return text;
    }

    public static void Apply(Game g, Actor target, Formula f, int bonus, Actor? source = null)
    {
        using var impact = new ItemGuard.Impact(g);
        foreach (var d in f.Effects)
        {
            if (!target.Alive) break;
            var route = f.Spell ? Encounter.Spell : source != null ? Encounter.Arrow : Encounter.Swallow;
            // Drinking an explosive mixture can hurt bystanders as well as its user.
            Exposure.Apply(g, target, d, route, bonus, source ?? target);
        }
        FixedFormulas.Applied(g, target, source, f, bonus);
    }
}
