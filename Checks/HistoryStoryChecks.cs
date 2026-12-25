using System.Xml.Linq;

namespace Resanagia;

internal static class HistoryStoryChecks
{
    static void Check(bool condition, string why)
    {
        if (!condition) throw new InvalidOperationException("History.xml / " + why);
    }

    public static void Run()
    {
        var core = XmlData.ReadFile(Path.Combine(ContentPacks.Ordered[0].LanguagePath("Japanese"), "Strings", "History.xml"));
        var values = core.Descendants("Part").Select(p => p.Required("text")).ToArray();
        var g = new Game { Seed = 415, Year = 306, State = 778 };
        string Found() => HistoryStories.Compose(g, g.Year, "Found", "旅人{1}", "赤石村", "海原公国");
        string original = Found();
        try
        {
            HistoryStories.Load([core]);
            Check(HistoryStories.Count == values.Length && values.Distinct().Count() >= 2000, "distinct Japanese text");
            string first = Found();
            Check(first == Found() && first.Contains("旅人{1}") && first.Contains("赤石村") && first.Contains("海原公国"),
                "seeded and opaque names");
            var variants = new HashSet<string>();
            for (int i = 0; i < 128; ++i)
            {
                g.Seed = i;
                variants.Add(Found());
                var loss = HistoryStories.Compose(g, g.Year, "Ruin", "赤石村", "火災");
                Check(loss.Contains("赤石村") && loss.Contains("火災"), "ruin report");
            }
            Check(variants.Count > 90 && g.State == 778 && g.History.Count == 0, "variety without gameplay RNG");
            g.Seed = 415;

            XElement overlay = XElement.Parse("""
                <Stories>
                  <Group id="layout" replace="true"><Part id="p001" text="{fact} {actor}"/></Group>
                  <Group id="Realm.actor" replace="true"><Part id="test" text="witness"/></Group>
                </Stories>
                """);
            HistoryStories.Load([core, overlay]);
            Check(Found().EndsWith(" witness", StringComparison.Ordinal) && Found().Contains("赤石村"), "language overlay");
            void Reject(string text)
            {
                var part = XElement.Parse($"""
                    <Stories><Group id="event.Found"><Part id="new" text="{text}"/></Group></Stories>
                    """);
                try { HistoryStories.Load([core, part]); }
                catch (InvalidDataException) { return; }
                throw new InvalidOperationException("History.xml accepted " + text);
            }
            Reject("{0} {1}");
            Reject("{0} {1} {2} {3}");
            Reject("{0} {1} {2} {");
            Check(Found().EndsWith(" witness", StringComparison.Ordinal), "transactional validation");
        }
        finally { HistoryStories.Load(); }
        Check(original == Found(), "active locale restored");
    }
}
