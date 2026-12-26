using System.Xml.Linq;
using System.Xml;

namespace Resanagia;

// Apply modifications before the normal, strict, per-table readers run.
// Always read a fresh tree. Several readers and validation tests edit their input.
internal static class XmlDefinitions
{
    internal sealed record Origin(string Pack, string File, int Line);
    sealed record Settings(XElement Element);
    sealed record Table(string Owner, string Root, Action<XElement> Read);
    static readonly Dictionary<string, Table> Custom = new(StringComparer.OrdinalIgnoreCase);
    static readonly Dictionary<string, string> Owners = [];
    internal static readonly HashSet<string> Conflicts = [];
    internal static void Register(string owner, string file, string root, Action<XElement> read)
    {
        if (!Files.TryAdd(file, [])) throw new InvalidDataException($"XML 名の重複 {file}");
        Custom.Add(file, new(owner, root, read));
    }

    public static void Finish()
    {
        foreach (var (file, table) in Custom)
        {
            try { table.Read(Load(file, table.Root)); }
            catch (Exception ex) { throw new InvalidDataException($"MOD {table.Owner} / {file} / {ex.GetBaseException().Message}"); }
        }
    }

    public static XElement WithSettings(XElement row)
    {
        var clone = new XElement(row);
        if (row.Annotation<Settings>() is { } settings) clone.Add(new XElement(settings.Element));
        return clone;
    }

    public static XElement Copy(string file)
    {
        if (!Files.TryGetValue(file, out var layers)) throw new KeyNotFoundException(file);
        return Load(file, Custom.GetValueOrDefault(file)?.Root ?? XmlData.ReadFile(layers[0]).Name.LocalName, false);
    }
    static readonly Dictionary<string, List<string>> Files = new(StringComparer.OrdinalIgnoreCase);
    static readonly string[] Identity = ["id", "name", "role", "biome", "slot", "material", "kind", "base", "type"];

    public static void Index()
    {
        Files.Clear();
        Conflicts.Clear();
        Custom.Clear();
        Owners.Clear();
        foreach (var path in Directory.EnumerateFiles(XmlData.DirectoryPath, "*.xml"))
            Files.Add(Path.GetFileName(path), [path]);
        ModHooks.RegisterTables();
        foreach (var pack in ContentPacks.Ordered.Skip(1).Where(p => p.HasDefinitions))
        {
            string directory = Path.Combine(pack.Directory, "XML");
            var files = Directory.GetFiles(directory, "*.xml", SearchOption.AllDirectories);
            pack.MusicOnly = files.Length > 0 && files.All(path =>
                Path.GetFileName(path).Equals("Bgm.xml", StringComparison.OrdinalIgnoreCase));
            foreach (var path in files.Order(StringComparer.Ordinal))
            {
                var file = Path.GetFileName(path);
                if (!Files.TryGetValue(file, out var layers))
                    throw new InvalidDataException($"{path} は XML または有効な DLL に対応する定義がありません。");
                Owners.Add(path, pack.Id);
                layers.Add(path);
            }
        }
    }

    public static XElement Load(string name, string expected, bool extract = true)
    {
        if (!Files.TryGetValue(name, out var layers)) throw new InvalidDataException($"{name} が見つかりません。");
        bool custom = Custom.ContainsKey(name);
        XElement? root = custom ? new XElement(expected) : null;
        foreach (string layer in layers)
        {
            var part = XmlData.ReadFile(layer);
            if (Owners.TryGetValue(layer, out var owner))
                foreach (var element in part.DescendantsAndSelf())
                {
                    element.AddAnnotation(new Origin(owner, layer, ((IXmlLineInfo)element).LineNumber));
                    foreach (var a in element.Attributes())
                        a.AddAnnotation(new Origin(owner, layer, ((IXmlLineInfo)a).LineNumber));
                }
            if (part.Name != expected) throw part.Error($"ルート要素は <{expected}> にしてください。");
            if (root == null) root = part;
            else Apply(root, part);
        }
        if (!custom && extract)
            foreach (var settings in root!.Descendants("ModSettings").ToArray())
            {
                var row = settings.Parent!;
                if (row.Attribute("class") == null || row.Annotation<Settings>() != null)
                    throw settings.Error("ModSettings は class のある定義に 1 つ指定できます。");
                settings.Remove();
                row.AddAnnotation(new Settings(settings));
            }
        return root!;
    }

    internal static void Apply(XElement target, XElement patch)
    {
        if (patch.Nodes().OfType<XText>().Any(t => !string.IsNullOrWhiteSpace(t.Value)))
            throw patch.Error("XML の値は属性に指定してください。");
        foreach (var a in patch.Attributes())
        {
            var old = target.Attribute(a.Name);
            if (old?.Value == a.Value) continue;
            var source = a.Annotation<Origin>();
            if (old?.Annotation<Origin>() is { } prev && source != null && source.Pack != prev.Pack)
                Conflicts.Add($"{prev.Pack} ({prev.File}:{prev.Line}) → {source.Pack} ({source.File}:{source.Line}) " +
                    $"<{target.Name}> {target.Attribute("id")} @{a.Name}");
            target.SetAttributeValue(a.Name, a.Value);
            if (source == null) continue;
            target.RemoveAnnotations<Origin>();
            target.AddAnnotation(source);
            var attr = target.Attribute(a.Name)!;
            attr.RemoveAnnotations<Origin>();
            attr.AddAnnotation(source);
        }
        foreach (var row in patch.Elements().ToArray())
        {
            string op = (string?)row.Attribute("op") ?? "add";
            string? match = (string?)row.Attribute("match");
            row.Attribute("op")?.Remove();
            row.Attribute("match")?.Remove();
            if (op == "add")
            {
                if (match != null) throw row.Error("追加に match は使えません。");
                row.Remove();
                target.Add(row);
                continue;
            }
            var candidates = target.Elements(row.Name);
            if (match != null)
            {
                int sep = match.IndexOf('=');
                if (sep <= 0) throw row.Error("match は 属性名=値 で指定してください。");
                candidates = candidates.Where(e => e.Attributes().Any(a =>
                    a.Name.LocalName == match[..sep] && a.Value == match[(sep + 1)..]));
            }
            else if (target.Name == "Effect" && row.Name == "Price")
            {
                string source = row.Required("source");
                candidates = candidates.Where(e => (string?)e.Attribute("source") == source &&
                    (string?)e.Attribute("shape") == (string?)row.Attribute("shape"));
            }
            else if (Identity.FirstOrDefault(k => row.Attribute(k) != null) is { } id)
                candidates = candidates.Where(e => (string?)e.Attribute(id) == row.Required(id));
            else throw row.Error("変更対象を id、name、match などで明示してください。");

            var matches = candidates.Take(2).ToArray();
            if (matches.Length != 1) throw row.Error("変更対象が存在しないか、複数あります。");
            var original = matches[0];
            switch (op)
            {
                case "remove": original.Remove(); break;
                case "replace": row.Remove(); original.ReplaceWith(row); break;
                case "merge": Apply(original, row); break;
                default: throw row.Error($"不明な操作「{op}」です。");
            }
        }
    }
}
