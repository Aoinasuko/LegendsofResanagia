using System.Text;
using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace Resanagia;

// A fact is supplied only by the simulation. Narrative choices cannot change its
// participants, the event year, a landmark's origin or the world's random state.
internal static class HistoryStories
{
    static readonly (string Key, int Fields)[] Facts =
    [
        ("Capital", 2), ("Found", 3), ("Village", 2), ("Pact", 2), ("Abandon", 2),
        ("Fall", 1), ("Ruin", 2), ("War", 3), ("Treaty", 3), ("Revolt", 3),
        ("Mayor", 2), ("Refuge", 2), ("Building", 2), ("Dragon", 2), ("Memorial", 2),
        ("Road", 2), ("Learn", 3), ("Discover", 4), ("Recipe", 4), ("Improve", 4),
        ("Founder", 2), ("Council", 2), ("Crown", 3), ("Wedding", 3),
        ("Loss", 2), ("Heir", 4), ("Birth", 4)
    ];
    static readonly Regex Slots = new(@"\{([a-z]+|[0-9]+)\}", RegexOptions.CultureInvariant);
    sealed record Story(string[][] Facts, Dictionary<string, string[]> Vocabulary);
    sealed record Catalog(Dictionary<string, Story> Stories, string[][] Forms, int Count);
    static Catalog book = null!;
    internal static int Count => book.Count;

    public static void Load()
    {
        IEnumerable<XElement> Files()
        {
            foreach (var lang in new[] { "Japanese", Loc.Language }.Distinct())
                foreach (var pack in ContentPacks.Ordered)
                {
                    string path = Path.Combine(pack.Directory, "Language", lang, "Strings", "History.xml");
                    if (File.Exists(path)) yield return XmlData.ReadFile(path);
                }
        }
        Load(Files());
    }

    internal static void Load(IEnumerable<XElement> files) => book = Read(files);

    static Catalog Read(IEnumerable<XElement> files)
    {
        var groups = new Dictionary<string, Dictionary<string, XElement>>();
        var themes = new Dictionary<string, string>();
        foreach (var root in files)
        {
            if (root.Name != "Stories") throw root.Error("Stories");
            root.Only();
            var seen = new HashSet<string>();
            foreach (var group in root.Elements())
            {
                group.Only("id", "theme", "replace");
                string id = group.Required("id");
                if (group.Name != "Group" || !seen.Add(id)) throw group.Error(id);
                if (group.Attribute("theme") != null) themes[id] = group.Required("theme");
                if (!groups.TryGetValue(id, out var pool)) groups[id] = pool = [];
                if (group.Flag("replace")) pool.Clear();
                var keys = new HashSet<string>();
                foreach (var part in group.Elements())
                {
                    part.Only("id", "text");
                    string key = part.Required("id");
                    if (part.Name != "Part" || part.HasElements || !keys.Add(key)) throw part.Error($"{id}.{key}");
                    string value = part.Required("text");
                    if (value.Length > 512 || Slots.Replace(value, "").IndexOfAny(['{', '}']) >= 0)
                        throw part.Error($"{id}.{key} {value}");
                    pool[key] = part;
                }
                if (keys.Count == 0) throw group.Error(id);
            }
        }

        IEnumerable<XElement> Parts(string id) => groups.TryGetValue(id, out var group) ? group.Values :
            throw new InvalidDataException($"History.xml / {id}");
        // Split once at load. Odd positions are slot names; values inserted by the
        // game are opaque, including a player's literal braces and formatting.
        string[] Split(XElement e) => Slots.Split(e.Required("text"));
        IEnumerable<string> Keys(string[] parts) => parts.Where((_, i) => i % 2 != 0);
        var forms = Parts("layout").Select(e =>
        {
            var form = Split(e);
            if (Keys(form).Count(name => name == "fact") != 1) throw e.Error(e.Required("id"));
            return form;
        }).ToArray();
        var tokens = forms.SelectMany(Keys).Where(k => k != "fact").Distinct().ToArray();
        var stories = new Dictionary<string, Story>();
        foreach (var (key, n) in Facts)
        {
            string id = "event." + key;
            if (!themes.TryGetValue(id, out var theme)) throw new InvalidDataException($"History.xml / {id}.theme");
            var facts = Parts(id).Select(e =>
            {
                var fact = Split(e);
                if (!Keys(fact).Order().SequenceEqual(Enumerable.Range(0, n).Select(i => i.ToString())))
                    throw e.Error(id + " " + e.Required("text"));
                return fact;
            }).ToArray();
            var vocabulary = new Dictionary<string, string[]>();
            foreach (string slot in tokens)
            {
                string local = theme + "." + slot;
                vocabulary[slot] = Parts(groups.ContainsKey(local) ? local : slot).Select(e =>
                {
                    string value = e.Required("text");
                    if (value.Contains('{')) throw e.Error(value);
                    return value;
                }).ToArray();
            }
            stories[key] = new(facts, vocabulary);
        }
        return new(stories, forms, groups.Sum(pair => pair.Value.Count));
    }

    internal static string Compose(Game g, int year, string key, params string[] fields)
    {
        var rng = new Random(unchecked(g.Seed * 104729 + year * 3109 + g.History.Count * 157));
        var story = book.Stories[key];
        var fact = story.Facts[rng.Next(story.Facts.Length)];
        var form = book.Forms[rng.Next(book.Forms.Length)];
        var result = new StringBuilder();
        for (int i = 0; i < form.Length; ++i)
        {
            if (i % 2 == 0) result.Append(form[i]);
            else if (form[i] == "fact")
            {
                for (int j = 0; j < fact.Length; ++j)
                    result.Append(j % 2 == 0 ? fact[j] : fields[int.Parse(fact[j])]);
            }
            else
            {
                var choices = story.Vocabulary[form[i]];
                result.Append(choices[rng.Next(choices.Length)]);
            }
        }
        return result.ToString();
    }
}
