using System.Xml.Linq;
namespace Resanagia;

public abstract class Element_Behavior : DefinitionBehavior
{
    public abstract void OnImpact(Game game, Actor? source, Actor target, int part, string attack, int power, bool magic);
}

internal enum EffectOp
{
    Scorch, Ignite, BurnPaper, Acid, Venom, Choke, Soak, Taint, Frostbite, Conduct,
    Shatter, Stun, SlowPoison, Nerve, Dizzy, Petrify, HolyBurn, Mutate, Cut, Drain, Shared
}

internal sealed record EffectRule(EffectOp Op, int Chance, int Amount, int Threshold, bool Unguarded, Essence? Effect = null);

internal sealed record ElementAttack(string Name, string Element, string Wound, bool Magic,
    string Cloud, int Radius, int Turns, int Evaporate, EffectRule[] Touch, EffectRule[] Inhale);

internal static partial class ElementData
{
    static readonly string[] defaults = ["火炎", "氷結", "電撃", "毒", "精神", "神聖", "混沌", "物理", "魔法"];
    public static string[] Names { get; private set; } = defaults;
    static readonly Dictionary<string, Element_Behavior> handlers = [];
    public static void Index() => Index(XmlData.Root("Elements.xml", "Elements"));
    internal static void Index(XElement root)
    {
        var names = new HashSet<string>();
        foreach (var e in root.Elements())
        {
            string name = e.Required("name");
            if (e.Name != "Element" || name.Any(char.IsWhiteSpace) || !names.Add(name))
                throw e.Error($"不正または重複した属性 {name}");
        }
        if (defaults.Except(names).Any()) throw root.Error("九つの基本属性が必要です。");
        // Preserve the original roll order regardless of how overlays are sorted.
        Names = defaults.Concat(names.Except(defaults)).ToArray();
    }
    internal static void Impact(Game game, Actor? source, Actor target, int part, ElementAttack attack, int power, bool magic)
    {
        if (game.InCombatRule || !handlers.TryGetValue(attack.Element, out var handler) || !ModHooks.Enabled(handler)) return;
        game.InCombatRule = true;
        try { handler.OnImpact(game, source, target, part, attack.Name, power, magic); }
        catch (Exception error) { ModHooks.Failed(game, handler, error); }
        finally { game.InCombatRule = false; }
    }
    public static Dictionary<string, ElementAttack> Attacks { get; private set; } = [];
    public static Dictionary<string, MutationDef> Mutations { get; private set; } = [];

    static int Optional(XElement e, string key, int min, int max, int fallback) =>
        e.Attribute(key) == null ? fallback : e.Number(key, min, max);

    static ElementAttack ReadAttack(XElement e, string element, string wound)
    {
        if (e.Name != "Attack") throw e.Error("Attack を指定してください。");
        e.Only("name", "magic", "cloud", "radius", "turns", "evaporate");
        List<EffectRule> touch = [], inhale = [];
        foreach (var rule in e.Elements())
        {
            if (rule.Name != "Touch" && rule.Name != "Inhale" || rule.HasElements)
                throw rule.Error("Touch または Inhale を指定してください。");
            rule.Only("op", "effect", "chance", "amount", "threshold", "unguarded");
            Essence? shared = rule.Attribute("effect") != null ? rule.Choice<Essence>("effect") : null;
            if ((rule.Attribute("op") == null) != shared.HasValue) throw rule.Error("op か effect の一方を指定してください。");
            EffectOp op = shared.HasValue ? EffectOp.Shared : rule.Choice<EffectOp>("op");
            if (op == EffectOp.Shared && shared == null) throw rule.Error("共通効能には effect を指定してください。");
            if (rule.Name == "Touch" && op == EffectOp.Choke)
                throw rule.Error("Choke は吸入時専用です。");
            if (rule.Name == "Inhale" && op is not (EffectOp.Shared or EffectOp.Choke or EffectOp.Dizzy or EffectOp.Stun or EffectOp.SlowPoison
                or EffectOp.Venom or EffectOp.Nerve or EffectOp.Petrify or EffectOp.Mutate or EffectOp.Drain))
                throw rule.Error($"{op} は接触時専用です。");
            var target = rule.Name == "Touch" ? touch : inhale;
            target.Add(new(op, Optional(rule, "chance", 0, 100, 100), Optional(rule, "amount", 1, 1000, 1),
                Optional(rule, "threshold", 0, 9999, 0), rule.Flag("unguarded"), shared));
        }
        bool gas = inhale.Count > 0;
        if (!gas && (e.Attribute("cloud") != null || e.Attribute("radius") != null || e.Attribute("turns") != null || e.Attribute("evaporate") != null))
            throw e.Error("煙・蒸気には Inhale が必要です。");
        return new(e.Required("name"), element, wound, e.Flag("magic"), gas ? e.Required("cloud") : "",
            gas ? e.Number("radius", 0, 8) : 0, gas ? e.Number("turns", 1, 24) : 0, Optional(e, "evaporate", -100, 150, -999),
            touch.ToArray(), inhale.ToArray());
    }

    public static void Load() => Load(XmlData.Root("Elements.xml", "Elements"));
    internal static void Load(XElement root)
    {
        root.Only();
        handlers.Clear();
        Dictionary<string, ElementAttack> effects = [];
        HashSet<string> seen = [];
        foreach (var e in root.Elements())
        {
            e.Only("name", "wound", "id", "class");
            string name = e.Required("name");
            if (e.Name != "Element" || !Names.Contains(name) || !seen.Add(name))
                throw e.Error($"不明または重複した属性「{name}」です。");
            if (e.Attribute("id") != null && e.Required("id") != name) throw e.Error("属性の id と name は同じ識別子を指定してください。");
            if (ModHooks.Bind<Element_Behavior>(e) is { } handler) handlers.Add(name, handler);
            foreach (var child in e.Elements())
            {
                var effect = ReadAttack(child, name, e.Required("wound"));
                if (!effects.TryAdd(effect.Name, effect)) throw child.Error($"効能「{effect.Name}」が重複しています。");
            }
            if (!effects.TryGetValue(name, out var standard) || standard.Element != name)
                throw e.Error($"標準の Attack「{name}」がありません。");
        }
        if (seen.Count != Names.Length) throw root.Error("九つの属性を指定してください。");
        Attacks = effects;

        LoadMutations();
        EnemySkills.Load(XmlData.Root("EnemySkills.xml", "EnemySkills"));
    }
}
