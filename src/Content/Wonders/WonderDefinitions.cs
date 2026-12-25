using System.Xml.Linq;

namespace Resanagia;

// A wonder is defined by two independent rules, not a numbered power tier.
// Persist the symbolic pair so reordering XML never changes an existing item.
internal static partial class Wonders
{
    internal enum Blessing { Heal, Mana, Antidote, Meal, Lamp, Air, Ward, Repair, Map, Rescue, Shelter }
    internal enum Window { Always, Day, Night, Underground, Above, Town, Wilderness, Journey, Alone, Winter, Summer, Rest }

    internal sealed record Boon(Blessing Effect, int Power)
    {
        public string Text => Effect switch
        {
            Blessing.Heal => Loc.T("Text.WonderDefinitions.Text.01", Power),
            Blessing.Mana => Loc.T("Text.WonderDefinitions.Text.02", Power),
            Blessing.Antidote => Loc.T("Text.WonderDefinitions.Text.03", Power),
            Blessing.Meal => Loc.T("Text.WonderDefinitions.Text.04", Power),
            Blessing.Lamp => Loc.T("Text.WonderDefinitions.Text.05", Power),
            Blessing.Air => Loc.T("Text.WonderDefinitions.Text.06", Power),
            Blessing.Ward => Loc.T("Text.WonderDefinitions.Text.07", Power),
            Blessing.Repair => Loc.T("Text.WonderDefinitions.Text.08", Power),
            Blessing.Map => Loc.T("Text.WonderDefinitions.Text.09", Power),
            Blessing.Rescue => Loc.T("Text.WonderDefinitions.Text.10", Power),
            Blessing.Shelter => Loc.T("Text.WonderDefinitions.Text.11", Power),
            _ => throw new InvalidOperationException()
        };
    }

    internal sealed record Rule(string Id, string Title, ItemDef Basis, Boon? Boon = null,
        string Element = "", Kind? Favored = null, ItemDef? Product = null, Window When = Window.Always)
    {
        public ToolType? Tool { get; init; }
        public string TypeId => Tool?.Id ?? Id;
        public bool AncientOnly => Tool?.AncientOnly == true;
    }

    public static IReadOnlyDictionary<string, Rule> All { get; private set; } = new Dictionary<string, Rule>();
    static int flaskDamage, range, slots, favored, normal, blessingInterval, productionInterval, stock;

    public static void Load()
    {
        var root = XmlData.Root("Wonders.xml", "Wonders");
        root.Only();
        foreach (var node in root.Elements())
            if (node.Name.ToString() is not ("Blessings" or "Flask" or "Satchel" or "Parchment" or "Journal"))
                throw node.Error("不明な唯一品の系列です。");

        XElement Section(string tag)
        {
            if (root.Elements(tag).Count() != 1) throw root.Error($"{tag} を一度だけ定義してください。");
            return root.Element(tag)!;
        }
        static ItemDef Basis(XElement e, params Kind[] kinds)
        {
            string id = e.Required("base");
            if (!ItemDefinitions.All.TryGetValue(id, out var d) || !kinds.Contains(d.Kind))
                throw e.Error($"使用できない品物「{id}」です。");
            return d;
        }
        static void Row(XElement e, string tag, params string[] keys)
        {
            if (e.Name != tag || e.HasElements) throw e.Error($"{tag} を定義してください。");
            e.Only(keys);
        }
        Dictionary<string, Rule> result = [];
        HashSet<string> titles = [];
        void Add(XElement node, Rule rule)
        {
            if (!result.TryAdd(rule.Id, rule) || !titles.Add(rule.Title))
                throw node.Error($"唯一品「{rule.Title}」の条件か名前が重複しています。");
        }

        var blessings = Section("Blessings");
        blessings.Only();
        List<(string Name, Boon Boon)> boons = [];
        foreach (var e in blessings.Elements())
        {
            Row(e, "Boon", "effect", "name", "power");
            boons.Add((e.Required("name"), new(e.Choice<Blessing>("effect"), e.Number("power", 1, 999))));
        }

        var flask = Section("Flask");
        flask.Only("base", "power", "range");
        var bottle = Basis(flask, Kind.Potion);
        flaskDamage = flask.Number("power", 1, 999);
        range = flask.Number("range", 1, 12);
        foreach (var e in flask.Elements())
        {
            Row(e, "Strike", "element", "name");
            string element = e.Required("element"), name = e.Required("name");
            if (element is not ("火炎" or "氷結" or "電撃" or "毒" or "精神" or "神聖" or "混沌" or "物理" or "魔法"))
                throw e.Error($"未定義の属性「{element}」です。");
            foreach (var (gift, boon) in boons)
                Add(e, new($"Flask/{boon.Effect}/{element}", $"{name}と{gift}の尽きぬ霊薬", bottle, boon, element));
        }

        var satchel = Section("Satchel");
        satchel.Only("base", "capacity", "interval", "normalPercent", "favoredPercent");
        var bag = Basis(satchel, Kind.Container);
        slots = satchel.Number("capacity", 1, 100);
        blessingInterval = satchel.Number("interval", 1, 9999);
        normal = satchel.Number("normalPercent", 2, 99);
        favored = satchel.Number("favoredPercent", 1, normal - 1);
        foreach (var e in satchel.Elements())
        {
            Row(e, "Cargo", "kind", "name");
            Kind kind = e.Choice<Kind>("kind");
            if (kind is Kind.Blood or Kind.Container) throw e.Error("収納可能な種類を指定してください。");
            foreach (var (gift, boon) in boons)
                Add(e, new($"Satchel/{boon.Effect}/{kind}", $"{gift}を宿す{e.Required("name")}の鞄", bag, boon, Favored: kind));
        }

        var scroll = Section("Parchment");
        scroll.Only("base", "interval", "stock");
        var parchment = Basis(scroll, Kind.Scroll);
        productionInterval = scroll.Number("interval", 1, 9999);
        stock = scroll.Number("stock", 1, 9999);
        List<(Window Window, string Name)> windows = [];
        List<(XElement Xml, ItemDef Product)> products = [];
        foreach (var e in scroll.Elements())
        {
            if (e.Name == "When")
            {
                Row(e, "When", "condition", "name");
                windows.Add((e.Choice<Window>("condition"), e.Required("name")));
            }
            else
            {
                Row(e, "Product", "base");
                products.Add((e, Basis(e, Kind.Food, Kind.Torch, Kind.Material, Kind.Potion, Kind.Scroll, Kind.Book)));
            }
        }
        foreach (var (e, product) in products)
            foreach (var (when, title) in windows)
                Add(e, new($"Parchment/{when}/{product.Id}", $"{title}の巻物・{product.Name}", parchment,
                    Product: product, When: when));
        var journal = Section("Journal");
        Row(journal, "Journal", "base", "name");
        Add(journal, new("Journal/Endless", journal.Required("name"), Basis(journal, Kind.Journal)));
        foreach (var kind in new[] { Kind.Scroll, Kind.Container, Kind.Potion })
            if (!result.Values.Any(d => d.Basis.Kind == kind)) throw root.Error($"{kind} の効能がありません。");
        LoadTools(result);
        All = result;
    }
}
