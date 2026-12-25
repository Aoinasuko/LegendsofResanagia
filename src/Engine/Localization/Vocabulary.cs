namespace Resanagia;

// Keep the original positions when translating. A new ID extends the pool.
internal static class Vocabulary
{
    static readonly Dictionary<string, string[]> lists = [];

    public static string[] Get(string key) => lists[key];
    public static string[] PolityIds { get; private set; } = [];

    internal static void Load()
    {
        Dictionary<string, Dictionary<string, string>> pools = [];
        foreach (string language in new[] { "Japanese", Loc.Language }.Distinct())
            foreach (var pack in ContentPacks.Ordered)
            {
                var path = Path.Combine(pack.LanguagePath(language), "Strings", "Vocabulary.xml");
                if (!File.Exists(path)) continue;
                var root = XmlData.ReadFile(path);
                if (root.Name != "Vocabulary") throw root.Error("Vocabulary が必要です。");
                root.Only();
                HashSet<(string, string)> seen = [];
                foreach (var group in root.Elements())
                {
                    if (group.Name != "List") throw group.Error("List を指定してください。");
                    group.Only("key");
                    var key = group.Required("key");
                    if (!pools.TryGetValue(key, out var words)) pools[key] = words = [];
                    foreach (var row in group.Elements())
                    {
                        if (row.Name != "Word" || row.HasElements) throw row.Error("Word を指定してください。");
                        row.Only("id", "text");
                        string id = row.Required("id");
                        if (!seen.Add((key, id))) throw row.Error($"語彙 {key} / {id} が重複しています。");
                        words[id] = row.Required("text");
                    }
                }
            }

        lists.Clear();
        PolityIds = pools.TryGetValue("WorldHistory.Polities", out var polities) ? polities.Keys.ToArray() : [];
        foreach (var (key, words) in pools)
            lists.Add(key, words.Values.ToArray());
        // Rerolls for distinct people, nations and motifs require a sufficiently large pool.
        (string Key, int Minimum)[] required =
        [
            ("SocietyTown.NamesStart", 22),
            ("SocietyTown.NamesEnd", 21),
            ("SocietyTown.ClanEnd", 15),
            ("SocietyTown.Skin", 6),
            ("SocietyTown.Traits", 12),
            ("SocietyTown.Bio", 10),
            ("WorldHistory.First", 30),
            ("WorldHistory.Middle", 18),
            ("WorldHistory.End", 20),
            ("WorldHistory.Polities", 7),
            ("WorldHistory.Omens", 18),
            ("WorldHistory.Tokens", 21),
            ("TradeRoutes.Inscriptions", 8),
            ("Lineage.First", 16),
            ("Lineage.Last", 16),
            ("Alchemy.Colours", 12),
            ("Alchemy.Omens", 16),
            ("Alchemy.Methods", 6),
            ("Alchemy.Forms", 6),
            ("Alchemy.Blessings", 6),
            ("Alchemy.Curses", 6),
            ("Heritage.Patterns", 10),
            ("SocietyCatalog.Motifs", 24),
            ("SocietyCatalog.Materia", 12),
            ("SocietyCatalog.Pigments", 12),
            ("SocietyCatalog.Craft", 6),
            ("Flora.roots", 40),
            ("Flora.Crops", 12),
            ("Flora.Herbs", 12),
            ("Flora.Fungi", 12)
        ];
        foreach (var (key, min) in required)
            if (!lists.TryGetValue(key, out var values) || values.Distinct().Count() < min)
                throw new InvalidDataException($"Strings/Vocabulary.xml の {key} には異なる語が {min} 個以上必要です。");
    }
}
