using System.Globalization;
using System.Xml;
using System.Xml.Linq;

namespace Resanagia;

internal static class XmlData
{
    public static string DirectoryPath => Path.Combine(ContentPacks.CorePath(ContentPacks.Root), "XML");

    public static void Load(string language = "Japanese", string? directory = null)
    {
        ContentPacks.Load(directory);
        ModHooks.Load();
        XmlDefinitions.Index();
        Loc.Load(language);
        Vocabulary.Load();
        ItemNames.Load();
        Difficulty.Load();
        DisplayRules.Load();
        CombatVisuals.Load();
        Bgm.Load();

        BiomeData.Load();
        StructureCatalog.Load();
        PrimitiveVillage.Load();
        MaterialDefinitions.Load();
        ItemDefinitions.Load();
        Wands.Load();
        ToolUses.Load();
        StockRules.Load();
        ElementData.Index();
        SharedEffects.Load();
        Passives.Load();
        ElementData.Load();
        AttackMethods.Load();
        CreatureDefinitions.Load();
        Ecology.Load();
        Family.Load();
        Personality.Load();
        SmallTalk.Load();
        Arrows.Load();
        Guilds.Load();
        Speeds.Load();
        Society.LoadRelics();
        SkillDefinitions.Load();
        CreatureDefinitions.ResolveSkills();
        Gear.Load();
        MartialArts.Load();
        Faiths.Load();
        FaithOrigins.Load();
        Altars.Load();
        Cooking.Load();
        Workshop.Load();
        Construction.Load();
        Mining.Load();
        Flora.Load();
        Exposure.Load();
        Discipline.Load();
        HistoryStories.Load();
        Fishing.Load();
        ActionDefinitions.Load();
        LootData.Load();
        Scenarios.Load();
        StartingKits.Load();
        CombatExtensions.Load();
        SocietyExtensions.Load();
        XmlDefinitions.Finish();
        ModHooks.Ready();
    }

    public static XElement Root(string fileName, string rootName) => XmlDefinitions.Load(fileName, rootName);

    public static XElement ReadFile(string file)
    {
        try
        {
            using var reader = XmlReader.Create(file, new XmlReaderSettings
            {
                DtdProcessing = DtdProcessing.Prohibit,
                XmlResolver = null,
                MaxCharactersInDocument = 8_000_000
            });
            return XElement.Load(reader, LoadOptions.SetLineInfo | LoadOptions.SetBaseUri | LoadOptions.PreserveWhitespace);
        }
        catch (XmlException ex) { throw new InvalidDataException($"{file} {ex.LineNumber}行目  {ex.Message}"); }
    }

    public static InvalidDataException Error(this XElement e, string message, string? attribute = null)
    {
        if (((attribute == null ? null : e.Attribute(attribute)?.Annotation<XmlDefinitions.Origin>()) ??
            e.Annotation<XmlDefinitions.Origin>()) is { } origin)
            return new InvalidDataException($"MOD {origin.Pack} / {origin.File} {origin.Line}行目  <{e.Name}> {message}");
        var file = Uri.TryCreate(e.BaseUri, UriKind.Absolute, out var uri) && uri.IsFile ? uri.LocalPath : e.BaseUri;
        return new InvalidDataException($"{file} {((IXmlLineInfo)e).LineNumber}行目  <{e.Name}> {message}");
    }

    public static void Only(this XElement e, params string[] attributes)
    {
        if (e.Nodes().OfType<XText>().Any(t => !string.IsNullOrWhiteSpace(t.Value)))
            throw e.Error("値は属性に記入してください。");
        foreach (var a in e.Attributes())
            if (!attributes.Contains(a.Name.ToString())) throw e.Error($"未定義の属性 {a.Name} があります。", a.Name.LocalName);
    }

    public static string Required(this XElement e, string name) =>
        e.Attribute(name)?.Value.Trim() is { Length: > 0 } s ? s : throw e.Error($"属性 {name} が必要です。", name);

    // The same mark must fit a single cell even in the compact world map.
    public static char Glyph(this XElement e) =>
        e.Attribute("glyph")?.Value is { Length: 1 } s && s[0] is >= '!' and <= '~'
            ? s[0] : throw e.Error("glyph は空白を除く半角英数字または記号 1 文字で指定してください。", "glyph");

    public static int IntOr(this XElement e, string name, int fallback, int min, int max) =>
        e.Attribute(name) == null ? fallback : e.Number(name, min, max);

    public static int Number(this XElement e, string name, int min, int max) =>
        int.TryParse(e.Required(name), NumberStyles.Integer, CultureInfo.InvariantCulture, out int n) && n >= min && n <= max
        ? n : throw e.Error($"{name} は {min} ～ {max} の整数にしてください。", name);

    public static bool Flag(this XElement e, string name) => e.Attribute(name) == null ? false :
        bool.TryParse(e.Required(name), out bool flag) ? flag : throw e.Error($"{name} は true または false にしてください。");

    public static T Choice<T>(this XElement e, string name) where T : struct, Enum
    {
        string text = e.Required(name);
        if (typeof(T) == typeof(Essence) && SharedEffects.TryResolve(text, out var customEffect)) return (T)(object)customEffect;
        return Enum.TryParse<T>(text, out var value) && value.ToString() == text && Enum.IsDefined(value)
            ? value : throw e.Error($"不明な {name}「{text}」です。", name);
    }
}
