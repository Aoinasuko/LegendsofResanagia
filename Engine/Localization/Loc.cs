using System.Globalization;
using System.Text;
using System.Xml.Linq;

namespace Resanagia;

// Display values never replace identifiers, names used for lookups, or simulation inputs.
public static class Loc
{
    public static string Language { get; private set; } = "Japanese";
    static readonly Dictionary<string, string> languages = new(StringComparer.Ordinal);
    static readonly Dictionary<string, string> texts = new(StringComparer.Ordinal);
    static readonly Dictionary<(string Table, string Id, string Field), string> labels = [];
    static readonly Dictionary<string, string> words = new(StringComparer.Ordinal);
    internal static IReadOnlyDictionary<string, string> Keys => texts;
    public static string DisplayName(string id) => languages.GetValueOrDefault(id ?? "") ?? id ?? Language;
    internal static string Next(string current)
    {
        var options = languages.Keys.Order(StringComparer.Ordinal).ToArray();
        return options[(Array.IndexOf(options, current) + 1) % options.Length];
    }

    internal static void Load(string language)
    {
        languages.Clear();
        languages.Add("Japanese", "日本語");
        foreach (var pack in ContentPacks.Ordered)
        {
            string root = Path.Combine(pack.Directory, "Language");
            if (!Directory.Exists(root)) continue;
            foreach (string path in Directory.EnumerateDirectories(root).Order(StringComparer.Ordinal))
            {
                string id = Path.GetFileName(path);
                string info = Path.Combine(path, "Language.xml");
                if (File.Exists(info))
                {
                    var header = XmlData.ReadFile(info);
                    if (header.Name != "Language") throw header.Error("Language が必要です。");
                    languages[id] = header.Required("name");
                }
                else languages.TryAdd(id, id);
            }
        }
        Language = language != null && languages.ContainsKey(language) ? language : "Japanese";
        texts.Clear();
        labels.Clear();
        words.Clear();
        foreach (string lang in Language == "Japanese" ? new[] { "Japanese" } : ["Japanese", Language])
            foreach (var pack in ContentPacks.Ordered)
            {
                string root = pack.LanguagePath(lang);
                ReadKeys(Path.Combine(root, "Keys"));
                ReadLabels(Path.Combine(root, "XML"));
            }
        // Resolve exact labels at the display boundary only. Use the qualified
        // API for ambiguous labels. Never search-and-replace parts of a sentence.
        if (labels.Count > 0)
        {
            var ambiguous = new HashSet<string>();
            void Record(string original, string value)
            {
                if (!words.TryAdd(original, value) && words[original] != value) ambiguous.Add(original);
            }
            foreach (var table in labels.Keys.Select(k => k.Table).Distinct())
            {
                string file = Path.Combine(XmlData.DirectoryPath, table + ".xml");
                if (!File.Exists(file)) continue;
                var root = XmlData.Root(table + ".xml", XmlData.ReadFile(file).Name.LocalName);
                foreach (var e in root.Descendants())
                {
                    var id = (string?)e.Attribute("id") ?? (string?)e.Attribute("name") ?? (string?)e.Attribute("slot");
                    if (id == null) continue;
                    if (e.Attribute("name") == null && labels.TryGetValue((table, id, "name"), out var display))
                        Record(id, display);
                    foreach (var a in e.Attributes())
                        if (labels.TryGetValue((table, id, a.Name.LocalName), out var translated))
                            Record(a.Value, translated);
                }
            }
            foreach (string s in ambiguous) words.Remove(s);
        }
    }

    static IEnumerable<(string Table, XElement Row)> Rows(string directory)
    {
        if (!Directory.Exists(directory)) yield break;
        foreach (var file in Directory.EnumerateFiles(directory, "*.xml", SearchOption.AllDirectories).Order(StringComparer.Ordinal))
        {
            var root = XmlData.ReadFile(file);
            if (root.Name != "Language") throw root.Error("ルートは Language です。");
            foreach (var row in root.Elements()) yield return (Path.GetFileNameWithoutExtension(file), row);
        }
    }

    static void ReadKeys(string directory)
    {
        HashSet<string> seen = [];
        foreach (var (_, row) in Rows(directory))
        {
            if (row.Name != "Text" || row.HasElements) throw row.Error("Text を指定してください。");
            string key = row.Required("key");
            if (string.IsNullOrWhiteSpace(row.Value)) throw row.Error($"翻訳キー {key} が空です。");
            if (!seen.Add(key)) throw row.Error($"翻訳キー {key} が重複しています。");
            try
            {
                var format = CompositeFormat.Parse(row.Value);
                if (texts.TryGetValue(key, out var fallback) && CompositeFormat.Parse(fallback).MinimumArgumentCount != format.MinimumArgumentCount)
                    throw row.Error($"翻訳キー {key} の引数の数が日本語と一致しません。");
            }
            catch (FormatException ex) { throw row.Error($"翻訳キー {key} の書式が不正です。{ex.Message}"); }
            texts[key] = row.Value;
        }
    }

    static void ReadLabels(string directory)
    {
        HashSet<(string, string, string)> seen = [];
        foreach (var (table, row) in Rows(directory))
        {
            if (row.Name != "Def" || row.HasElements) throw row.Error("Def を指定してください。");
            string id = row.Required("id");
            foreach (var attr in row.Attributes().Where(a => a.Name != "id"))
            {
                var tuple = (table, id, attr.Name.LocalName);
                if (attr.Name == "glyph" || !seen.Add(tuple)) throw row.Error($"翻訳できない属性、または重複した定義 {tuple} です。");
                labels[tuple] = attr.Value;
            }
        }
    }

    public static string T(string key, params object?[] args)
    {
        if (!texts.TryGetValue(key, out var format)) return "[" + key + "]";
        if (args.Length == 0 && !format.Contains('{') && !format.Contains('}')) return format;
        // A name typed by the player can coincide with an XML label. Only translate
        // labels at explicitly marked call sites, never arbitrary arguments.
        try { return string.Format(CultureInfo.CurrentCulture, format, args); }
        catch (FormatException) { return "[" + key + "]"; }
    }

    public static string Xml(string table, string id, string field, string fallback) =>
        labels.GetValueOrDefault((table, id, field)) ?? fallback;
    public static string Label(string value) => words.GetValueOrDefault(value) ?? value;

    internal static string ItemLabel(Item item, bool known)
    {
        string raw = known ? item.Name : item.Appearance;
        if (labels.Count == 0 || !ItemDefinitions.All.TryGetValue(item.BaseId, out var def)) return raw;
        if (!known) return raw == def.Appearance ? Xml("Items", def.Id, "appearance", raw) : Label(raw);
        string table = def.Kind switch { Kind.Weapon => "Weapons", Kind.Armor => "Armor", _ => "Items" };
        if (raw == def.Name) return Xml(table, def.Id, "name", raw);
        return Label(raw);
    }
}
