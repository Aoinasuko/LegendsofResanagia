namespace Resanagia;

internal static class FaithOrigins
{
    // The empty key is the pool shared by the entire pantheon, including modded gods.
    static readonly Dictionary<string, List<string>> stories = [];
    static int relicChance, workshopChance, sharedChance;

    internal static void Load()
    {
        var root = XmlData.Root("FaithOrigins.xml", "FaithOrigins");
        root.Only("relicChance", "workshopChance", "sharedChance");
        relicChance = root.Number("relicChance", 0, 100);
        workshopChance = root.Number("workshopChance", 0, 100);
        sharedChance = root.Number("sharedChance", 0, 100);
        HashSet<string> ids = [];
        stories.Clear();
        foreach (var row in root.Elements())
        {
            row.Only("id", "faith", "origin");
            string id = row.Required("id");
            if (row.Name != "Origin" || row.HasElements || !ids.Add(id))
                throw row.Error($"信仰の来歴「{id}」が不正か重複しています。");
            string faith = row.IfPresent("faith") ?? "";
            if (faith.Length != 0 && !Faiths.ById.ContainsKey(faith))
                throw row.Error($"信仰「{faith}」が見つかりません。");
            string story = Loc.Xml("FaithOrigins", id, "origin", row.Required("origin"));
            if (!story.Contains("{god}") || story.Replace("{god}", "").IndexOfAny(['{', '}']) >= 0)
                throw row.Error("信仰の来歴には神名 {god} を入れてください。他の置換語は使えません。");
            if (!stories.TryGetValue(faith, out var pool)) stories[faith] = pool = [];
            pool.Add(story);
        }
        if (!stories.ContainsKey("")) throw root.Error("神を限定しない信仰の来歴が必要です。");
    }

    // A legend supplements the historical cause. Use a separate random stream
    // so changing the story pool never changes a war, recipe or piece of gear.
    internal static string Append(Game game, Item item, string origin)
    {
        if (game.GodNames.Count == 0) return origin;
        var random = ModApi.RandomFor(game, "FaithOrigins", item.Id, item.Year);
        if (random.Next(100) >= (item.Rarity == Rarity.Unique ? relicChance : workshopChance)) return origin;
        var god = game.GodNames.ElementAt(random.Next(game.GodNames.Count));
        if (!stories.TryGetValue(god.Key, out var pool) || random.Next(100) < sharedChance)
            pool = stories[""];
        int first = random.Next(pool.Count);
        for (int i = 0; i < pool.Count; ++i)
        {
            string legend = "\n" + pool[(first + i) % pool.Count].Replace("{god}", god.Value);
            if (!game.History.Any(e => e.Text.EndsWith(legend, StringComparison.Ordinal))) return origin + legend;
        }
        return origin;
    }
}
