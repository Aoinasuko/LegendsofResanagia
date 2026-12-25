using System.Globalization;
using System.Text;

namespace Resanagia;

// The same word IDs reproduce a title in any installed language, independently
// of the world simulation RNG. A form constrains compatible nouns and links.
internal static class ItemNames
{
    sealed record Word(string Text, string Group);
    sealed record Form(string[] Groups, string[] Joins, string Pattern);
    static readonly Dictionary<string, Word> first = [], second = [];
    static readonly Dictionary<string, Form> forms = [];
    static readonly Dictionary<string, string[]> compatible = [];
    static string[] starts = [];
    internal static int FirstCount => first.Count;
    internal static int SecondCount => second.Count;

    public static void Load()
    {
        first.Clear(); second.Clear(); forms.Clear(); compatible.Clear();
        foreach (string lang in new[] { "Japanese", Loc.Language }.Distinct())
            foreach (var pack in ContentPacks.Ordered)
            {
                string file = Path.Combine(pack.LanguagePath(lang), "Strings", "ItemNames.xml");
                if (!File.Exists(file)) continue;
                var root = XmlData.ReadFile(file);
                if (root.Name != "ItemNames") throw root.Error("ItemNames が必要です。");
                HashSet<string> seen = [];
                foreach (var row in root.Elements())
                {
                    string id = row.Required("id");
                    if (!seen.Add(id) || row.HasElements) throw row.Error($"語彙 {id} が重複しているか不正です。");
                    if (row.Name == "Form")
                    {
                        row.Only("id", "groups", "joins", "pattern");
                        var pattern = row.Required("pattern");
                        if (CompositeFormat.Parse(pattern).MinimumArgumentCount != 3 ||
                            !pattern.Contains("{0}") || !pattern.Contains("{1}") || !pattern.Contains("{2}"))
                            throw row.Error("pattern には {0}、{1}、{2} を指定してください。");
                        forms[id] = new(row.Required("groups").Split(' ', StringSplitOptions.RemoveEmptyEntries),
                            ((string?)row.Attribute("joins") ?? "").Split('|'), pattern);
                    }
                    else
                    {
                        row.Only("id", "text", "group");
                        var dict = row.Name.LocalName switch
                        {
                            "First" => first, "Second" => second, _ => throw row.Error("Form、First、Second を使ってください。")
                        };
                        dict[id] = new(row.Required("text"), (string?)row.Attribute("group") ??
                            dict.GetValueOrDefault(id)?.Group ?? throw row.Error("語の group が必要です。"));
                    }
                }
            }
        starts = first.Keys.Order(StringComparer.Ordinal).ToArray();
        if (starts.Length == 0) throw new InvalidDataException("Strings/ItemNames.xml に語彙が必要です。");
        foreach (string form in first.Values.Select(w => w.Group).Distinct())
        {
            if (!forms.TryGetValue(form, out var rule)) throw new InvalidDataException($"未定義の接続 {form}");
            compatible[form] = second.Keys.Where(k => rule.Groups.Contains(second[k].Group)).Order(StringComparer.Ordinal).ToArray();
            if (compatible[form].Length == 0) throw new InvalidDataException($"接続 {form} に対応する後半語がありません。");
        }
    }

    internal static string Compose(string left, string right, int join)
    {
        var a = first[left];
        var form = forms[a.Group];
        var b = second[right];
        if (!form.Groups.Contains(b.Group)) throw new InvalidDataException($"接続できない語 {left} / {right}");
        return string.Format(CultureInfo.InvariantCulture, form.Pattern, a.Text, form.Joins[join % form.Joins.Length], b.Text);
    }

    internal static string Title(Game g, Item item, int variant = 0)
    {
        var rng = new Random(unchecked(g.Seed * 397 ^ item.Id * 1000003 ^ variant * 1777));
        string left = starts[rng.Next(starts.Length)];
        var pool = compatible[first[left].Group];
        return Compose(left, pool[rng.Next(pool.Length)], rng.Next());
    }

    internal static string Named(Game g, Item item, string basis) => Loc.T("Items.Named", Title(g, item), basis);

    internal static string Unique(Game g, Item item, string basis)
    {
        for (int n = 0; n < 32; n++)
        {
            string name = Loc.T("Items.Unique", basis, Title(g, item, n));
            if (!g.Ground.Any(i => i.Name == name) && !g.Rumors.Any(r => r.ItemId != 0 && r.Name == name)) return name;
        }
        return Loc.T("Items.Unique", basis, Title(g, item) + " " + item.Id);
    }
}
