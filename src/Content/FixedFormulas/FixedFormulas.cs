using System.Xml.Linq;

namespace Resanagia;

public abstract class Formula_Behavior : DefinitionBehavior
{
    public virtual void Applied(Game game, Actor target, Actor? source, Formula formula, int bonus) { }
}

public abstract partial class GameMod
{
    public virtual void OnArrowCoated(Game game, Actor actor, Item arrow, Item vial) { }
    public virtual void OnWeaponCoated(Game game, Actor actor, Item weapon, Item vial) { }
    public virtual void OnArrowHit(Game game, Actor attacker, Actor target, Item arrow, int part) { }
}

internal static partial class ModHooks
{
    internal static void Coated(Game g, Item target, Item vial)
    {
        if (target.Kind == Kind.Weapon)
            Notify(g, (mod, game) => mod.OnWeaponCoated(game, game.Player, target, vial));
        else Notify(g, (mod, game) => mod.OnArrowCoated(game, game.Player, target, vial));
    }
    internal static void ArrowHit(Game g, Actor attacker, Actor target, Item arrow, int part)
    {
        if (g.InCombatRule) return;
        g.InCombatRule = true;
        try { Notify(g, (mod, game) => mod.OnArrowHit(game, attacker, target, arrow, part)); }
        finally { g.InCombatRule = false; }
    }
}

internal static class FixedFormulas
{
    internal sealed record Entry(bool Spell, bool Workshop, XElement Source)
    {
        public Formula? Definition;
        public Formula_Behavior? Handler;
    }

    static readonly Dictionary<string, Entry> recipes = [];
    public static void Index(XElement root)
    {
        root.Only();
        recipes.Clear();
        foreach (var e in root.Elements())
        {
            e.Only("id", "spell", "offensive", "shape", "range", "radius", "duration", "cost", "workshop", "class");
            string id = e.Required("id");
            if (e.Name != "Formula" || !e.HasElements || id.Contains(' ') || id is "水" or "毒液" or "白紙" ||
                !recipes.TryAdd(id, new(e.Flag("spell"), e.Flag("workshop"), e)))
                throw e.Error($"固定処方 {id} の重複または内容を確認してください。");
        }
    }
    // Items are indexed before the shared effects table. Keep the source row for precise errors at resolution.
    internal static void SimplePotion(XElement item, string key)
    {
        recipes.TryAdd(key, new(false, true, item));
    }
    internal static bool Has(string key) => recipes.ContainsKey(key);
    internal static bool Is(Kind kind, string key) => recipes.TryGetValue(key, out var r) &&
        (r.Spell ? kind is Kind.Scroll or Kind.Book : kind == Kind.Potion);
    internal static bool Circulates(string key) => !recipes.TryGetValue(key, out var r) || r.Workshop;
    internal static bool Stock(string key, Kind medium) => !recipes.TryGetValue(key, out var r) ||
        r.Workshop && ItemDefinitions.All.Values.Any(i => i.Kind == medium && i.Effect == key);
    internal static Formula? Template(string key) => recipes.GetValueOrDefault(key)?.Definition;
    internal static Formula? Spell(Game g, string key) => Template(key) is { Spell: true } f ? Stamp(g, f) : null;
    internal static Formula Stamp(Game g, Formula f) => f with { Effects = SharedEffects.Stamp(g, f.Id, f.Effects) };

    internal static void Load()
    {
        foreach (var (id, entry) in recipes)
        {
            var e = entry.Source;
            if (ElementData.Attacks.ContainsKey(id) || EnemySkills.Custom(id) || SharedEffects.Skill(id, out _) ||
                !ItemDefinitions.All.Values.Any(d => d.Effect == id && Is(d.Kind, id)))
                throw e.Error($"固定処方 {id} は技名と重複するか、Items.xml に対応する品目がありません。");
            if (e.Name == "Potion")
            {
                var effect = e.Choice<Essence>("effect");
                int power = Math.Min(35, e.Number("power", 1, 9999));
                entry.Definition = new("fixed-" + id, id, 0, 0, "", "", [new(effect, power, 100, Delivery.薬液)], "",
                    false, Discipline.Harmful(effect), 0, 5, 0, Shape.塗布) { Profile = "塗布" };
                continue;
            }
            var profile = SpellShapes.Find(e, e.Required("shape"), entry.Spell);
            int range = e.IntOr("range", !entry.Spell && profile.PotionRange is { } r ? r : profile.MaxRange, 0, 20);
            int duration = e.IntOr("duration", profile.Form is Shape.罠 or Shape.霧 or Shape.液溜まり ? profile.MinTurns : 0, 0, 200);
            if ((range == 0) != (profile.Form == Shape.自己中心) || profile.Form == Shape.接触 && range != 1 ||
                duration == 0 && profile.Form is Shape.罠 or Shape.霧 or Shape.液溜まり)
                throw e.Error("固定処方の射程または持続時間を確認してください。");
            var doses = e.Elements().Select(d =>
            {
                d.Only("effect", "power", "chance", "method", "trigger");
                var method = d.Attribute("method") == null ? entry.Spell ? Delivery.魔力波 : Delivery.薬液 : d.Choice<Delivery>("method");
                var trigger = d.Attribute("trigger") == null ? Trigger.接触 : d.Choice<Trigger>("trigger");
                if (d.Name != "Dose" || d.HasElements || trigger == Trigger.滞在 && duration < profile.Delay ||
                    trigger == Trigger.吸入 && !Exposure.Air(method) && method != Delivery.飛沫)
                    throw d.Error("固定処方の発生手段と発動条件を確認してください。");
                return new Dose(d.Choice<Essence>("effect"), d.Number("power", 1, 35),
                    d.IntOr("chance", 100, 1, 100), method, trigger);
            }).ToArray();
            bool offensive = e.Attribute("offensive") == null ? doses.Any(d => Discipline.Harmful(d.Effect)) : e.Flag("offensive");
            entry.Definition = new("fixed-" + id, id, 0, 0, "", "", doses, "", entry.Spell, offensive,
                entry.Spell ? e.IntOr("cost", 4, 1, 100) : 0, range, e.IntOr("radius", profile.MinRadius, 0, 8),
                profile.Form, duration) { Profile = profile.Id };
            entry.Handler = ModHooks.Bind<Formula_Behavior>(e);
        }
    }

    internal static void Applied(Game game, Actor target, Actor? source, Formula f, int bonus)
    {
        if (game.InFormulaHandler || !f.Id.StartsWith("fixed-", StringComparison.Ordinal) ||
            recipes.GetValueOrDefault(f.Id[6..])?.Handler is not { } handler || !ModHooks.Enabled(handler)) return;
        game.InFormulaHandler = true;
        try { handler.Applied(game, target, source, f, bonus); }
        catch (Exception ex) { ModHooks.Failed(game, handler, ex); }
        finally { game.InFormulaHandler = false; }
    }
}

public partial class Game
{
    internal bool InFormulaHandler;
}
