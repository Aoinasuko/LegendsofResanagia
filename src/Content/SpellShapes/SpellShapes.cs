using System.Xml.Linq;

namespace Resanagia;

// Coordinates are relative to impact. The host always applies bounds, walls and the primary impact first.
public abstract class Shape_Behavior : DefinitionBehavior
{
    public abstract bool Contains(int dx, int dy, int radius);
}

internal static class SpellShapes
{
    internal enum Area { Square, Diamond, Cross, Circle }
    internal sealed record Profile(string Id, Shape Form, int MinRadius, int MaxRadius, int Odds,
        int MinRange, int MaxRange, int? PotionRange, int MinTurns, int MaxTurns, int Delay, Area Area, Shape_Behavior? Handler,
        string? School, string? Liquid, bool? Offensive, int Weight)
    {
        public int Chance(Formula f) =>
            (Liquid == null || Liquid == f.LiquidId) && (Offensive == null || Offensive == f.Offensive) ? Weight : 0;
        public int Radius(Random rng) => Odds > 0 ? rng.Next(Odds) == 0 ? MaxRadius : MinRadius :
            MinRadius == MaxRadius ? MinRadius : rng.Next(MinRadius, MaxRadius + 1);
        public int Range(Random rng, bool spell) => !spell && PotionRange is { } r ? r :
            MinRange == MaxRange ? MinRange : rng.Next(MinRange, MaxRange + 1);
    }
    static readonly Dictionary<string, Profile> profiles = [];

    internal static Profile Find(XElement e, string key, bool spell)
    {
        if (!profiles.TryGetValue(key, out var p) ||
            (spell ? p.Form is Shape.飛散 or Shape.液溜まり or Shape.塗布 :
                     p.Form is not (Shape.霧 or Shape.飛散 or Shape.液溜まり or Shape.塗布)))
            throw e.Error($"形態 {key} の定義と用途を確認してください。");
        return p;
    }
    internal static void Load(XElement root)
    {
        profiles.Clear();
        root.Only();
        foreach (var e in root.Elements())
        {
            e.Only("id", "form", "minRadius", "maxRadius", "radiusOdds", "minRange", "maxRange",
                "potionRange", "minDuration", "maxDuration", "delay", "area", "class", "school", "liquid", "offensive", "weight");
            int minRadius = e.Number("minRadius", 0, 8);
            int minRange = e.Number("minRange", 0, 20);
            int maxRange = e.Number("maxRange", minRange, 20);
            int minDuration = e.IntOr("minDuration", 4, 1, 200);
            var form = e.Choice<Shape>("form");
            var id = e.Required("id");
            string? school = (string?)e.Attribute("school");
            if (school != null && !SkillDefinitions.HasSpell(school)) throw e.Error($"未知の流派 {school} です。");
            if (e.Name != "Shape" || e.HasElements || id.Any(char.IsWhiteSpace) ||
                form == Shape.通常 || form == Shape.自己中心 && maxRange != 0 ||
                form == Shape.接触 && maxRange != 1 || form != Shape.自己中心 && minRange == 0 ||
                !profiles.TryAdd(id, new(id, form, minRadius, e.Number("maxRadius", minRadius, 8),
                    e.IntOr("radiusOdds", 0, 0, 10000), minRange, maxRange,
                    e.Attribute("potionRange") != null ? e.Number("potionRange", 1, 20) : null,
                    minDuration, e.IntOr("maxDuration", 9, minDuration, 200), e.IntOr("delay", 2, 1, 200),
                    e.Attribute("area") != null ? e.Choice<Area>("area") : Area.Square, ModHooks.Bind<Shape_Behavior>(e),
                    school, (string?)e.Attribute("liquid"), e.Attribute("offensive") == null ? null : e.Flag("offensive"),
                    e.IntOr("weight", 1, 1, 10000))))
                throw e.Error($"形態 {id} の射程または重複を確認してください。");
        }
    }

    internal static string? School(Formula f) => profiles.GetValueOrDefault(f.Profile)?.School;
    internal static int Delay(Formula f) => profiles.GetValueOrDefault(f.Profile)?.Delay ?? 2;
    internal static bool Contains(Game g, Formula f, int dx, int dy)
    {
        int radius = f.Radius;
        if (dx == 0 && dy == 0) return true;
        if (Math.Max(Math.Abs(dx), Math.Abs(dy)) > radius) return false;
        if (!profiles.TryGetValue(f.Profile, out var p)) return true;
        if (p.Handler is { } handler && ModHooks.Enabled(handler))
        {
            try { return handler.Contains(dx, dy, radius); }
            catch (Exception ex) { ModHooks.Failed(g, handler, ex); }
        }
        return p.Area switch
        {
            Area.Cross => dx == 0 || dy == 0,
            Area.Diamond => Math.Abs(dx) + Math.Abs(dy) <= radius,
            Area.Circle => dx * dx + dy * dy <= radius * radius,
            _ => true
        };
    }
}
