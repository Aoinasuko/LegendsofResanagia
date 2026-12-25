using System.Xml.Linq;
namespace Resanagia;

internal enum EffectOp
{
    Scorch, Ignite, BurnPaper, Acid, Venom, Choke, Soak, Taint, Frostbite, Conduct,
    Shatter, Stun, SlowPoison, Nerve, Dizzy, Petrify, HolyBurn, Mutate, Cut, Drain, Shared
}

internal sealed record EffectRule(EffectOp Op, int Chance, int Amount, int Threshold, bool Unguarded, Essence? Effect = null);

internal sealed record ElementAttack(string Name, string Element, string Wound, bool Magic,
    string Cloud, int Radius, int Turns, int Evaporate, EffectRule[] Touch, EffectRule[] Inhale);

internal enum Change { HP, MP, Attack, Defense, Speed, Accuracy, Evasion, Regen, Cold, Heat, Resist, Ability }
internal sealed record MutationDef(string Name, Change Kind, int Amount, int Slot, string Element, Stat Target)
{
    public string Effect(Actor a)
    {
        string label = Kind switch
        {
            Change.HP => (Slot < 0 ? "全部位" : Sim.BodyPart(a, Slot)) + "の最大HP",
            Change.MP => "最大MP",
            Change.Attack => "攻撃",
            Change.Defense => "防御",
            Change.Speed => "速度",
            Change.Accuracy => "命中",
            Change.Evasion => "回避",
            Change.Regen => "自然治癒力",
            Change.Cold => "耐寒",
            Change.Heat => "耐暑",
            Change.Ability => Target.ToString(),
            _ => Element + "耐性"
        };
        string unit = Kind switch
        {
            Change.Cold or Change.Heat => "℃",
            Change.Regen or Change.Accuracy or Change.Evasion => "%",
            Change.Resist => "段階",
            _ => ""
        };
        return $"{label} {Amount:+0;-0;0}{unit}";
    }
}

internal static class ElementData
{
    public static readonly string[] Names = ["火炎", "氷結", "電撃", "毒", "精神", "神聖", "混沌", "物理", "魔法"];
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

    public static void Load()
    {
        var root = XmlData.Root("Elements.xml", "Elements");
        root.Only();
        Dictionary<string, ElementAttack> effects = [];
        HashSet<string> seen = [];
        foreach (var e in root.Elements())
        {
            e.Only("name", "wound");
            string name = e.Required("name");
            if (e.Name != "Element" || !Names.Contains(name) || !seen.Add(name))
                throw e.Error($"不明または重複した属性「{name}」です。");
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

        var mutations = XmlData.Root("Mutations.xml", "Mutations");
        mutations.Only();
        Dictionary<string, MutationDef> pool = [];
        foreach (var e in mutations.Elements())
        {
            if (e.Name != "Mutation" || e.HasElements) throw e.Error("Mutation を指定してください。");
            e.Only("name", "stat", "amount", "slot", "element", "target");
            Change stat = e.Choice<Change>("stat");
            Stat target = stat == Change.Ability ? e.Choice<Stat>("target") : default;
            if (stat != Change.Ability && e.Attribute("target") != null)
                throw e.Error("target は Ability のみ指定可能です。");
            int slot = Optional(e, "slot", 0, 5, -1);
            if (slot >= 0 && stat != Change.HP) throw e.Error("slot は HP のみ指定可能です。");
            string element = stat == Change.Resist ? e.Required("element") : "";
            if (stat == Change.Resist && !Names.Contains(element) || stat != Change.Resist && e.Attribute("element") != null)
                throw e.Error("element は Resist で九属性から選択してください。");
            string name = e.Required("name");
            int amount = e.Number("amount", -100, 100);
            if (amount == 0 || !pool.TryAdd(name, new(name, stat, amount, slot, element, target)))
                throw e.Error($"変異「{name}」が重複、または量が 0 です。");
        }
        if (pool.Count == 0) throw mutations.Error("変異がありません。");
        Mutations = pool;
    }
}
