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
    internal static bool CanInscribe(Game g, string name, Kind kind) =>
        kind != Kind.Scroll || !g.Formulas.Any(f => f.Name == name && f.Spell && !SharedEffects.Allows(f, EffectSource.Scroll));

    // Some effects exist only on a physical medium. Only random workshop
    // products get these variants. Orders and copies preserve the named spell.
    internal static Formula Inscription(Game g, Formula original, EffectSource medium, int itemId)
    {
        var candidates = medium == EffectSource.Wand ? SharedEffects.WandOnly : SharedEffects.ScrollOnly;
        if (candidates.Length == 0 || original.Effects.Length >= 3) return original;
        var rng = ModApi.RandomFor(g, original.Id, itemId, (int)medium);
        var extra = SharedEffects.Draw(rng, candidates.Where(id => Harmful(id) == original.Offensive), medium);
        if (extra is not { } effect) return original;
        string key = $"{original.Id}-{medium}-{itemId}";
        var dose = original.Effects[0] with { Effect = effect, Seed = 0, Content = null };
        var stamped = SharedEffects.Stamp(g, key, [dose])[0];
        return original with { Id = key, Name = $"{original.Name}・{Flora.Label(effect)}",
            Parent = original.Id, Effects = [.. original.Effects, stamped] };
    }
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

    public static void Apply(Game g, Actor target, Formula f, int bonus, Actor? source = null, int? hitSlot = null)
    {
        using var impact = new ItemGuard.Impact(g);
        foreach (var d in f.Effects)
        {
            if (!target.Alive) break;
            var route = f.Spell ? Encounter.Spell : source != null ? Encounter.Arrow : Encounter.Swallow;
            // Drinking an explosive mixture can hurt bystanders as well as its user.
            Exposure.Apply(g, target, d, route, bonus, source ?? target, hitSlot: hitSlot);
        }
        FixedFormulas.Applied(g, target, source, f, bonus);
    }
}
