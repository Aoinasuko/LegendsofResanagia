using System.Globalization;
using System.Xml;
using System.Xml.Linq;

namespace Resanagia;

internal static class XmlData
{
    public static string DirectoryPath => Path.Combine(AppContext.BaseDirectory, "Data");

    public static void Load()
    {
        BiomeData.Load();
        StructureCatalog.Load();
        MaterialDefinitions.Load();
        ItemDefinitions.Load();
        Wands.Load();
        SharedEffects.Load();
        Passives.Load();
        ElementData.Load();
        CreatureDefinitions.Load();
        Family.Load();
        Personality.Load();
        Gear.Load();
        Arrows.Load();
        Guilds.Load();
        Speeds.Load();
        Society.LoadRelics();
        SkillDefinitions.Load();
        Cooking.Load();
        Workshop.Load();
        Construction.Load();
        Mining.Load();
        Flora.Load();
        Exposure.Load();
        Discipline.Load();
    }

    public static XElement Root(string fileName, string rootName)
    {
        string file = Path.Combine(DirectoryPath, fileName);
        if (!File.Exists(file)) throw new InvalidDataException($"{fileName} が見つかりません。");
        try
        {
            using var reader = XmlReader.Create(file, new XmlReaderSettings
            {
                DtdProcessing = DtdProcessing.Prohibit,
                XmlResolver = null,
                MaxCharactersInDocument = 8_000_000
            });
            var root = XElement.Load(reader, LoadOptions.SetLineInfo | LoadOptions.SetBaseUri);
            if (root.Name != rootName) throw root.Error($"ルート要素は <{rootName}> にしてください。");
            return root;
        }
        catch (XmlException ex) { throw new InvalidDataException($"{fileName} {ex.LineNumber}行目  {ex.Message}"); }
    }

    public static InvalidDataException Error(this XElement e, string message)
    {
        var file = Uri.TryCreate(e.BaseUri, UriKind.Absolute, out var uri) ? Path.GetFileName(uri.LocalPath) : e.BaseUri;
        return new InvalidDataException($"{file} {((IXmlLineInfo)e).LineNumber}行目  <{e.Name}> {message}");
    }

    public static void Only(this XElement e, params string[] attributes)
    {
        if (e.Nodes().OfType<XText>().Any(t => !string.IsNullOrWhiteSpace(t.Value)))
            throw e.Error("値は属性に記入してください。");
        foreach (var a in e.Attributes())
            if (!attributes.Contains(a.Name.ToString())) throw e.Error($"未定義の属性 {a.Name} があります。");
    }

    public static string Required(this XElement e, string name) =>
        e.Attribute(name)?.Value.Trim() is { Length: > 0 } s ? s : throw e.Error($"属性 {name} が必要です。");

    // The same mark must fit a single cell even in the compact world map.
    public static char Glyph(this XElement e) =>
        e.Attribute("glyph")?.Value is { Length: 1 } s && s[0] is >= '!' and <= '~'
            ? s[0] : throw e.Error("glyph は空白を除く半角英数字または記号 1 文字で指定してください。");

    public static int Number(this XElement e, string name, int min, int max) =>
        int.TryParse(e.Required(name), NumberStyles.Integer, CultureInfo.InvariantCulture, out int n) && n >= min && n <= max
        ? n : throw e.Error($"{name} は {min} ～ {max} の整数にしてください。");

    public static bool Flag(this XElement e, string name) => e.Attribute(name) == null ? false :
        bool.TryParse(e.Required(name), out bool flag) ? flag : throw e.Error($"{name} は true または false にしてください。");

    public static T Choice<T>(this XElement e, string name) where T : struct, Enum
    {
        string text = e.Required(name);
        return Enum.TryParse<T>(text, out var value) && value.ToString() == text && Enum.IsDefined(value)
            ? value : throw e.Error($"不明な {name}「{text}」です。");
    }
}
