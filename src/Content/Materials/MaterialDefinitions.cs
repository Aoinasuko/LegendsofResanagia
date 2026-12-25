namespace Resanagia;

public abstract class Material_Behavior : DefinitionBehavior
{
    public virtual void OnGathered(Game game, Actor worker, Item tool, int x, int y, int z, int count) { }
    public virtual void OnForged(Game game, Actor worker, Item product) { }
    public virtual void OnRefined(Game game, Actor worker, Item ore, Item product) { }
}

public static partial class ModApi
{
    public static IEnumerable<string> MaterialIds => MaterialDefinitions.All.Keys;
    public static bool MaterialMatches(string id, string selector) =>
        MaterialDefinitions.All.TryGetValue(id, out var material) && (id == selector || material.Matches(selector));
}

internal sealed record MaterialDef(string Id, string Name, string Kana, string Group, int Attack, int Defense,
    int Insulation, bool Burns, bool Corrodes, bool Brittle, int WeightPercent, bool Conductive, bool WaterWeak)
{
    public Material_Behavior? Behavior { get; init; }
    public int CollapseDamage { get; init; } = Group switch { "wood" => 10, "stone" => 16, "metal" => 22, _ => 12 };
    public string[] Tags { get; init; } = [];
    internal bool Matches(string key) => key == Group || key.StartsWith('#') && Tags.Contains(key[1..]);
    public string Properties
    {
        get
        {
            List<string> traits = [];
            if (Burns) traits.Add("燃える");
            if (Corrodes) traits.Add("腐食する");
            if (Brittle) traits.Add("割れる");
            if (Conductive) traits.Add("通電");
            if (WaterWeak) traits.Add("水に弱い");
            return traits.Count == 0 ? Loc.T("Text.MaterialDefinitions.Properties.01") : string.Join("・", traits);
        }
    }
}

internal static class MaterialDefinitions
{
    public static IReadOnlyDictionary<string, MaterialDef> All { get; private set; } = new Dictionary<string, MaterialDef>();

    public static MaterialDef? Of(Item item) => All.GetValueOrDefault(item.MaterialId);
    static bool IsGroup(string value) => value is "wood" or "cloth" or "hide" or "stone" or "gem" or "metal" or "other";

    public static void Load()
    {
        var root = XmlData.Root("Materials.xml", "Materials");
        root.Only();
        var materials = new Dictionary<string, MaterialDef>();
        foreach (var e in root.Elements())
        {
            if (e.Name != "Material" || e.HasElements || !string.IsNullOrWhiteSpace(e.Value))
                throw e.Error("材質は <Material ... /> で指定してください。");
            e.Only("id", "name", "kana", "group", "attack", "defense", "insulation", "burns", "corrodes", "brittle",
                "weightPercent", "conductive", "waterWeak", "tags", "class", "collapseDamage");
            string id = e.Required("id"), group = e.Required("group");
            var tags = e.Attribute("tags") == null ? [] : e.Required("tags").Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (id.StartsWith('#') || tags.Any(t => t.StartsWith('#')) || tags.Distinct().Count() != tags.Length)
                throw e.Error("材質タグは # を付けずに空白で区切り、重複を避けてください。");
            if (!IsGroup(group)) throw e.Error($"不明な材質系統「{group}」です。");
            if (IsGroup(id) || id.Any(char.IsWhiteSpace)) throw e.Error($"材質 ID「{id}」には系統名や空白を使えません。");
            var material = new MaterialDef(id, e.Required("name"), e.Required("kana"), group,
                e.Number("attack", -2, 3), e.Number("defense", -2, 3), e.Number("insulation", 0, 12),
                e.Flag("burns"), e.Flag("corrodes"), e.Flag("brittle"), e.Number("weightPercent", 1, 1000),
                e.Flag("conductive"), e.Flag("waterWeak")) { Tags = tags, Behavior = ModHooks.Bind<Material_Behavior>(e) };
            if (e.Attribute("collapseDamage") != null) material = material with { CollapseDamage = e.Number("collapseDamage", 1, 200) };
            if (!materials.TryAdd(material.Id, material))
                throw e.Error($"材質 ID「{material.Id}」が重複しています。");
        }
        if (materials.Count == 0) throw root.Error("材質がありません。");
        All = materials;
    }
}
