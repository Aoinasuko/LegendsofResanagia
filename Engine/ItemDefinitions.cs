using System.Xml.Linq;

namespace Resanagia;

internal readonly record struct Nutrient(Stat Stat, int Xp);

internal sealed record ItemDef(string Id, Kind Kind, string Name, string Kana, int Power, int Price,
    string Effect, string Appearance, MaterialDef[] Materials, int Weight, bool Waterproof)
{
    public Nutrient[] Nutrients { get; init; } = [];

    public int Modifier(MaterialDef material) => Kind switch
    {
        Kind.Weapon => material.Attack,
        Kind.Armor => material.Defense,
        _ => 0
    };

    public string FullName(MaterialDef material, int style) => style switch
    {
        0 => $"{material.Name}の{Name}",
        1 => $"{material.Name}製の{Name}",
        _ => material.Kana + Kana
    };

    public Item Create(Game g, MaterialDef material) => ItemKnowledge.Track(g, Create(g.Id(), material));

    public Item Create(int instanceId, MaterialDef material) => new()
    {
        Id = instanceId,
        BaseId = Id,
        Kind = Kind,
        Name = Name,
        MaterialId = material.Id,
        Material = material.Name,
        Weight = (int)Math.Max(1, (long)Weight * material.WeightPercent / 100),
        Waterproof = Waterproof,
        Price = Price,
        Power = Power,
        MaterialBonus = Modifier(material),
        Effect = Effect,
        Appearance = Appearance,
        Identified = true
    };
}

internal static class ItemDefinitions
{
    public static IReadOnlyDictionary<string, ItemDef> All { get; private set; } = new Dictionary<string, ItemDef>();
    public static ItemDef[] Tributes { get; private set; } = [];
    public static string[] Spells { get; private set; } = [];
    public static ItemDef[] Foods { get; private set; } = [];

    public static void Load()
    {
        var defs = new Dictionary<string, ItemDef>();
        void Read(XElement root, params Kind[] allowed)
        {
            root.Only();
            foreach (var e in root.Elements())
            {
                if (e.HasElements || !string.IsNullOrWhiteSpace(e.Value) ||
                    !Enum.TryParse<Kind>(e.Name.ToString(), out var kind) || !allowed.Contains(kind))
                    throw e.Error("不明な品目か、余分な内容があります。");
                var gear = kind is Kind.Weapon or Kind.Armor;
                var magic = kind is Kind.Potion or Kind.Scroll or Kind.Book;
                if (kind is Kind.Arrow or Kind.Wand) e.Only("id", "name", "power", "price", "materials", "weight");
                else if (gear) e.Only("id", "name", "kana", "power", "price", "materials", "weight", "slot", "hands", "style", "range");
                else if (magic) e.Only("id", "name", "power", "price", "material", "effect", "weight");
                else if (kind == Kind.Tool) e.Only("id", "name", "power", "price", "material", "effect", "weight", "appearance");
                else if (kind == Kind.Container) e.Only("id", "name", "power", "price", "material", "weight", "waterproof");
                else if (kind == Kind.Food) e.Only("id", "name", "power", "price", "material", "appearance", "weight", "nutrition");
                else e.Only("id", "name", "power", "price", "material", "appearance", "weight");
                string id = e.Required("id"), name = e.Required("name");
                string effect = magic || kind == Kind.Tool ? e.Required("effect") :
                    kind == Kind.Weapon ? "攻撃" : kind == Kind.Armor ? "防御" : "";
                if (magic && !Supported(kind).Contains(effect))
                    throw e.Error($"効果「{effect}」は {kind} に設定できません。");
                var def = new ItemDef(id, kind, name, gear ? e.Required("kana") : "",
                    e.Number("power", 1, 9999), e.Number("price", kind == Kind.Blood ? 0 : 1, 9999),
                    effect, (string?)e.Attribute("appearance") ?? name, Resolve(e, gear || kind is Kind.Arrow or Kind.Wand), e.Number("weight", 1, 1000000), e.Flag("waterproof"))
                {
                    Nutrients = ReadNutrients(e)
                };
                if (!defs.TryAdd(id, def)) throw e.Error($"品物 ID「{id}」が重複しています。");
            }
            foreach (var kind in allowed)
                if (!defs.Values.Any(d => d.Kind == kind)) throw root.Error($"{kind} の定義が必要です。");
        }

        var items = XmlData.Root("Items.xml", "Items");
        Read(items, Kind.Potion, Kind.Book, Kind.Scroll, Kind.Food, Kind.Torch, Kind.Material, Kind.Blood, Kind.Container, Kind.Arrow, Kind.Sign, Kind.Cage, Kind.Tool, Kind.Wand);
        Read(XmlData.Root("Weapons.xml", "Weapons"), Kind.Weapon);
        Read(XmlData.Root("Armor.xml", "Armors"), Kind.Armor);
        foreach (string container in new[] { "bag", "box", "chest", "dryBag" })
            if (!defs.TryGetValue(container, out var c) || c.Kind != Kind.Container)
                throw items.Error($"Container に ID「{container}」が必要です。");
        foreach (var (id, kind) in new[] { ("rations", Kind.Food), ("meat", Kind.Food), ("torch", Kind.Torch), ("immortal", Kind.Blood), ("arrow", Kind.Arrow), ("sign", Kind.Sign), ("cage", Kind.Cage) })
            if (!defs.TryGetValue(id, out var def) || def.Kind != kind) throw items.Error($"{kind} に ID「{id}」が必要です。");
        foreach (var kind in new[] { Kind.Potion, Kind.Book, Kind.Scroll })
        {
            var designs = defs.Values.Where(d => d.Kind == kind).ToArray();
            if (designs.Length > Society.WorkshopCount) throw items.Error($"{kind} は工房の数まで登録できます。");
            foreach (var effect in Supported(kind))
                if (!designs.Any(d => d.Effect == effect)) throw items.Error($"{kind} に「{effect}」の定義が必要です。");
        }
        foreach (string id in new[] { Restoration.Arm, Restoration.Leg })
            if (!defs.TryGetValue(id, out var prosthesis) || prosthesis.Kind != Kind.Tool)
                throw items.Error($"義肢用の Tool に ID「{id}」が必要です。");
        Tributes = defs.Values.Where(d => d.Kind == Kind.Material).ToArray();
        if (Tributes.DistinctBy(d => d.Name).Count() != Tributes.Length) throw items.Error("交換品の名前が重複しています。");
        Foods = defs.Values.Where(d => d.Kind == Kind.Food && d.Id != "meat").ToArray();
        Spells = defs.Values.Where(d => d.Kind == Kind.Book).Select(d => d.Effect).Distinct().ToArray();
        All = defs;
    }

    static string[] Supported(Kind kind) => kind == Kind.Potion ? ["治癒", "魔力", "解毒", "変異", "火油", "雷油", "神経毒"] : ["火矢", "治癒", "灯明", "鑑定", "守護", Wands.ChargeSpell];

    internal static Nutrient[] ReadNutrients(XElement e)
    {
        if (e.Attribute("nutrition") == null) return [];
        List<Nutrient> result = [];
        foreach (string entry in e.Required("nutrition").Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries))
        {
            var fields = entry.Split(':');
            if (fields.Length != 2 || !Enum.TryParse<Stat>(fields[0], out var stat) || !Enum.IsDefined(stat) ||
                stat.ToString() != fields[0] || !int.TryParse(fields[1], out int xp) || xp is < 1 or > 100 ||
                result.Any(n => n.Stat == stat))
                throw e.Error($"栄養「{entry}」は 能力名:経験値（1 ～ 100）で能力ごとに一度だけ指定してください。");
            result.Add(new(stat, xp));
        }
        return result.ToArray();
    }

    static MaterialDef[] Resolve(XElement e, bool gear)
    {
        string[] keys = gear ? e.Required("materials").Split(' ', StringSplitOptions.RemoveEmptyEntries) : [e.Required("material")];
        List<MaterialDef> result = [];
        foreach (var key in keys)
        {
            if (MaterialDefinitions.All.TryGetValue(key, out var material)) result.Add(material);
            else if (gear && MaterialDefinitions.All.Values.Any(m => m.Group == key))
                result.AddRange(MaterialDefinitions.All.Values.Where(m => m.Group == key));
            else throw e.Error($"材質「{key}」は Materials.xml にありません。");
        }
        return result.Distinct().ToArray();
    }

    public static Item Supply(Game game, string id)
    {
        var def = All[id];
        if (def.Kind == Kind.Wand) return Wands.Make(game, new Random(game.Roll(int.MaxValue)), design: def);
        var item = def.Create(game, def.Materials.Single());
        if (def.Kind == Kind.Blood)
        {
            item.Rarity = Rarity.Unique;
            item.Year = game.Year;
            ItemLevels.Apply(item, ItemLevels.DragonLevel);
        }
        return item;
    }
}
