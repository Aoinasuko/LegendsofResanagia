namespace Resanagia;

public partial class Game
{
    // Purchase order is shared by all travelers in this world. Text follows the active language.
    public List<string> HeardSecrets = [];
}

internal static class WorldSecrets
{
    internal sealed record Secret(string Id, string Title, string Text);
    static readonly Dictionary<string, Secret> entries = new(StringComparer.Ordinal);
    internal static int Fee { get; private set; }

    internal static void Load()
    {
        var root = XmlData.Root("WorldSecrets.xml", "WorldSecrets");
        root.Only("fee");
        Fee = root.Number("fee", 1, 100000);
        entries.Clear();
        foreach (var e in root.Elements())
        {
            if (e.Name != "Secret" || e.HasElements) throw e.Error("Secret に世界の秘密を指定してください。");
            e.Only("id", "title", "text");
            string id = e.Required("id");
            string Translate(string key) => Loc.Xml("WorldSecrets", id, key, e.Required(key));
            if (!entries.TryAdd(id, new(id, Translate("title"), Translate("text"))))
                throw e.Error($"世界の秘密 {id} が重複しています。");
        }
    }

    internal static IEnumerable<Secret> Unheard(Game g) =>
        entries.Values.Where(secret => !g.HeardSecrets.Contains(secret.Id));

    internal static IEnumerable<Secret> Heard(Game g)
    {
        for (int i = g.HeardSecrets.Count - 1; i >= 0; i--)
            if (entries.TryGetValue(g.HeardSecrets[i], out var entry)) yield return entry;
    }
}

public static partial class Society
{
    internal static bool BuyWorldSecret(Game g, Actor broker)
    {
        var choices = WorldSecrets.Unheard(g).ToArray();
        if (choices.Length == 0) return Fail(g, Loc.T("WorldSecrets.Complete"));
        int fee = WorldSecrets.Fee;
        if (!Broker(g, broker, fee)) return false;
        var secret = g.Pick(choices);
        g.HeardSecrets.Add(secret.Id);
        g.Player.Gold -= fee;
        broker.Gold += fee;
        g.Log(Loc.T("WorldSecrets.Heard", broker.DisplayName(g), secret.Text));
        if (ModHooks.Active) ModHooks.Information(g, broker, "WorldSecret/" + secret.Id, fee);
        return true;
    }
}
