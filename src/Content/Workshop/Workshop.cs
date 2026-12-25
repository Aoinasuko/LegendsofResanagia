using System.Globalization;
using System.Xml.Linq;

namespace Resanagia;

internal sealed record WorkshopPart(string Id, string Name, MaterialDef Material, int Weight, int Price,
    string Bench = "", Facility[]? Shops = null)
{
    public string BaseId => (Shops == null ? "stock-" : "bench-") + Id;
    public Item Create(Game g) => new()
    {
        Id = g.Id(),
        BaseId = this.BaseId,
        Name = Name,
        Appearance = Name,
        Kind = Shops == null ? Kind.Resource : Kind.Tool,
        Effect = Shops == null ? "[Shift+F] 製作で使う材料。" : Loc.T("Station.Portable"),
        MaterialId = Material.Id,
        Material = Material.Name,
        Power = 1,
        Identified = true,
        Weight = Math.Max(1, Weight * Material.WeightPercent / 100),
        Price = Price
    };
}

public abstract class Recipe_Behavior : DefinitionBehavior
{
    public virtual void OnProduced(Game game, Actor worker, IReadOnlyList<Item> inputs, IReadOnlyList<Item> products) { }
}

internal record PartCost(WorkshopPart Part, int Amount)
{
    public WorkshopPart[] Alternatives { get; init; } = [];
    public IEnumerable<WorkshopPart> Choices => Alternatives.Prepend(Part);
    public string Label => string.Join("/", Choices.Select(p => p.Name));
    public IEnumerable<Item> Supply(Actor p) => Choices.SelectMany(part => Smithing.Supply(p, part)).OrderBy(i => i.Stolen);
}
internal record CraftPlan(string Id, string Name, Talent Skill, WorkshopPart Bench, PartCost[] Costs,
    Facility[] Teachers, string Spell, Kind Kind, int? Power = null, Formula? Research = null)
{
    public bool Binding => Kind is Kind.Scroll or Kind.Book;
    public string Output { get; init; } = Id;
    public int Count { get; init; } = 1;
    public int RequiredLevel { get; init; } = 1;
    public Recipe_Behavior? Behavior { get; init; }
    // One notation lesson covers both writing media.
    public string Lesson => Binding ? "spell-" + Spell : Id;
}

internal static class Workshop
{
    public static readonly Dictionary<string, WorkshopPart> Benches = [], Parts = [];
    public static readonly Dictionary<string, CraftPlan> Plans = [];
    public static readonly List<BuildingPlan> Fixtures = [];
    public static readonly Dictionary<Facility, PartCost[]> Deliveries = [];
    public static readonly List<WorkshopPart[]> Rotating = [];

    public static IEnumerable<Facility> Suppliers(WorkshopPart part)
    {
        foreach (var (shop, costs) in Deliveries)
            if (costs.Any(c => c.Part == part) || shop == Facility.Smith && Rotating.Any(group => group.Contains(part)))
                yield return shop;
    }

    static string[] Words(XElement e, string key) =>
        e.Required(key).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);

    static Facility[] Shops(XElement e, string key)
    {
        var shops = new List<Facility>();
        foreach (var value in Words(e, key))
        {
            if (!Enum.TryParse<Facility>(value, out var shop) || shop.ToString() != value ||
                shop is not (Facility.Smith or Facility.Market or Facility.Magic) || shops.Contains(shop))
                throw e.Error($"店舗「{value}」は不正または重複しています。");
            shops.Add(shop);
        }
        return shops.ToArray();
    }

    static PartCost[] Costs(XElement e)
    {
        var costs = new List<PartCost>();
        HashSet<string> used = [];
        foreach (var value in Words(e, "parts"))
        {
            var fields = value.Split(':');
            if (fields.Length != 2 || !int.TryParse(fields[1], out int count) || count is < 1 or > 99)
                throw e.Error($"材料「{value}」は 素材ID:個数 で重複なく指定してください。");
            var choices = new List<WorkshopPart>();
            foreach (string token in fields[0].Split('|'))
            {
                var options = token.StartsWith('#') ? Parts.Values.Where(p => p.Material.Matches(token)).ToArray() :
                    Parts.TryGetValue(token, out var part) ? [part] : Array.Empty<WorkshopPart>();
                if (options.Length == 0 || options.Any(p => !used.Add(p.Id)))
                    throw e.Error($"素材「{token}」が不明または重複しています。");
                choices.AddRange(options);
            }
            if (e.Name != "Recipe" && choices.Count != 1) throw e.Error("代替素材は Recipe 専用です。");
            costs.Add(new(choices[0], count) { Alternatives = choices.Skip(1).ToArray() });
        }
        return costs.ToArray();
    }

    static WorkshopPart Station(XElement e) => Benches.GetValueOrDefault(e.Required("bench"))
        ?? throw e.Error("未定義の作業台です。");

    static WorkshopPart Read(XElement e)
    {
        var mat = MaterialDefinitions.All.GetValueOrDefault(e.Required("material")) ?? throw e.Error("不明な材質です。");
        string id = e.Required("id");
        string name = e.Name == "Bench" ? Loc.Xml("Workshop", id, "name", e.Required("name")) : e.Required("name");
        return new(id, name, mat, e.Number("weight", 1, 100000),
            e.Number("price", 1, 9999), Shops: e.Name == "Bench" ? Shops(e, "shops") : null);
    }

    public static void Load() => Load(XmlData.Root("Workshop.xml", "Workshop"));
    internal static void Load(XElement root)
    {
        root.Only();
        Benches.Clear(); Fixtures.Clear(); Parts.Clear(); Deliveries.Clear(); Rotating.Clear(); Plans.Clear();
        foreach (var e in root.Elements())
        {
            if (e.HasElements) throw e.Error("子要素は指定できません。");
            if (e.Name == "Bench")
            {
                e.Only("id", "name", "material", "weight", "price", "shops", "glyph", "color", "units", "parts", "class");
                var entry = Read(e);
                if (!Benches.TryAdd(entry.Id, entry)) throw e.Error("作業台 ID の重複です。");
            }
            else if (e.Name == "Supply")
            {
                e.Only("id", "name", "material", "weight", "price");
                var entry = Read(e);
                if (!Parts.TryAdd(entry.Id, entry)) throw e.Error("素材 ID の重複です。");
            }
            else if (e.Name != "Stock" && e.Name != "Delivery" && e.Name != "Recipe" && e.Name != "Binding")
                throw e.Error("不明な定義です。");
        }
        var regular = new List<PartCost>();
        foreach (var e in root.Elements("Stock"))
        {
            e.Only("group", "name", "bench", "weight", "price", "regular");
            var group = e.Required("group");
            var fixedIds = Words(e, "regular").ToHashSet();
            var rotating = new List<WorkshopPart>();
            foreach (var m in MaterialDefinitions.All.Values.Where(m => m.Group == group))
            {
                var part = new WorkshopPart(m.Id, m.Name + "の" + e.Required("name"), m,
                    e.Number("weight", 1, 100000), e.Number("price", 1, 9999), Station(e).Id);
                if (!Parts.TryAdd(part.Id, part)) throw e.Error($"素材 ID「{part.Id}」の重複です。");
                if (fixedIds.Remove(m.Id)) regular.Add(new(part, 4));
                else rotating.Add(part);
            }
            if (fixedIds.Count != 0) throw e.Error("常備品にこの系統の材質 ID を指定してください。");
            if (rotating.Count > 0) Rotating.Add(rotating.ToArray());
        }
        foreach (var d in ItemDefinitions.All.Values.Where(d => d.Kind is Kind.Weapon or Kind.Armor))
            foreach (var m in d.Materials)
                if (Parts.GetValueOrDefault(m.Id)?.Bench is null or "")
                    throw root.Error($"{d.Name} の材質「{m.Id}」に対応する Stock がありません。");
        // Resolve the recipe after Stock so each bench has one portable and one installed form.
        foreach (var e in root.Elements("Bench"))
        {
            var bench = Benches[e.Required("id")];
            if (!Parts.TryGetValue(bench.Material.Id, out var main) || main.Bench == "")
                throw e.Error("作業台の材質に対応する Stock が必要です。");
            var extras = e.Attribute("parts") == null ? [] : Costs(e);
            if (extras.Any(c => c.Part == main)) throw e.Error("作業台の主材は units にまとめてください。");
            string rgb = e.Required("color");
            if (rgb.Length != 6 || !int.TryParse(rgb, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var color))
                throw e.Error("color は RGB ６桁で指定してください。");
            Fixtures.Add(new(bench.BaseId, bench.Name, BuildingKind.Workstation, e.Glyph(), color,
                [main], e.Number("units", 1, 99), extras, bench.Shops!, 0, 0)
            {
                Station = bench,
                Behavior = ModHooks.Bind<Furniture_Behavior>(e)
            });
        }
        Deliveries.Add(Facility.Smith, regular.ToArray());
        foreach (var e in root.Elements("Delivery"))
        {
            e.Only("shop", "parts");
            if (Shops(e, "shop") is not [var shop] || !Deliveries.TryAdd(shop, Costs(e)))
                throw e.Error("入荷先には鍛冶屋以外の店を一つずつ指定してください。");
        }
        foreach (var e in root.Elements("Recipe"))
        {
            e.Only("id", "item", "bench", "teachers", "spell", "parts", "name", "power", "minLevel", "count", "class");
            var def = ItemDefinitions.All.GetValueOrDefault(e.Required("item"));
            if (def == null || def.Kind is not (Kind.Potion or Kind.Container or Kind.Sign or Kind.Cage or Kind.Torch or Kind.Tool))
                throw e.Error("Items.xml の薬または道具の ID が必要です。");
            string spell = e.Required("spell");
            if (!Guilds.Spells.Contains(spell)) throw e.Error($"呪文「{spell}」が未定義です。");
            var name = e.Attribute("name") == null ? def.Name : e.Required("name");
            int? power = e.Attribute("power") == null ? null : e.Number("power", 1, 9999);
            string id = e.Attribute("id") == null ? def.Id : e.Required("id");
            if (id.Any(char.IsWhiteSpace) || id.StartsWith("spell-") || id != def.Id && ItemDefinitions.All.ContainsKey(id))
                throw e.Error("製法 ID は空白、接頭辞 spell-、別の品目 ID を避けてください。");
            var plan = new CraftPlan(id, name,
                def.Kind == Kind.Potion ? Talent.製薬 : Talent.道具製作, Station(e), Costs(e), Shops(e, "teachers"), spell, def.Kind, power)
            {
                Output = def.Id, Count = e.IntOr("count", 1, 1, 50), RequiredLevel = e.IntOr("minLevel", 1, 1, 99),
                Behavior = ModHooks.Bind<Recipe_Behavior>(e)
            };
            if (!Plans.TryAdd(id, plan)) throw e.Error("製法が重複しています。");
        }
        foreach (var e in root.Elements("Binding"))
        {
            e.Only("kind", "bench", "parts");
            var kind = e.Choice<Kind>("kind");
            if (kind is not (Kind.Book or Kind.Scroll)) throw e.Error("Book または Scroll を指定してください。");
            var costs = Costs(e);
            foreach (var spell in Guilds.Spells)
            {
                string id = kind + "-" + spell;
                string name = spell + (kind == Kind.Book ? "の魔法書" : "の巻物");
                if (!Plans.TryAdd(id, new(id, name, Talent.製本, Station(e), costs, [Facility.Magic], spell, kind)))
                    throw e.Error("術式が重複しています。");
            }
        }
        foreach (var cost in Plans.Values.SelectMany(p => p.Costs))
            if (!cost.Choices.Any(part => Suppliers(part).Any()))
                throw root.Error($"「{cost.Label}」がどの店にも入荷しません。");
    }
}
