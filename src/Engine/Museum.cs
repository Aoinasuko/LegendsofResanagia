using System.Text.Json;

namespace Resanagia;

public partial class Game
{
    public Guid WorldId = Guid.NewGuid();
}

// Store the artifact and its display text at registration. Neither the original
// world nor an older XML ability table is required to read the exhibit later.
internal sealed record Exhibit(Guid WorldId, int ItemId, string World, int Seed, int Generation, string Owner,
    int Year, string Name, char Glyph, string Details, string Origin, JsonElement Data);

internal sealed class Museum(string path)
{
    public string FilePath => path;
    static readonly JsonSerializerOptions Options = new() { IncludeFields = true, IgnoreReadOnlyProperties = true };

    public List<Exhibit> Read()
    {
        if (!File.Exists(path)) return [];
        var exhibits = JsonSerializer.Deserialize<List<Exhibit>>(File.ReadAllBytes(path), Options);
        if (exhibits == null || exhibits.Any(e => e?.Name == null || e.Details == null || e.Origin == null || e.WorldId == Guid.Empty))
            throw new InvalidDataException("展示記録を読み込めません。");
        return exhibits;
    }

    void Write(List<Exhibit> exhibits)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllBytes(path + ".tmp", JsonSerializer.SerializeToUtf8Bytes(exhibits, Options));
        if (File.Exists(path)) File.Replace(path + ".tmp", path, path + ".bak");
        else File.Move(path + ".tmp", path);
    }

    public bool Register(Game g, Item item, char symbol, string details)
    {
        if (!item.Identified || item.Rarity != Rarity.Unique || Markets.Unpaid(item) ||
            !g.Player.Bag.Contains(item) && !Society.Equipped(g.Player).Contains(item)) return false;
        var exhibits = Read();
        if (exhibits.Any(e => e.WorldId == g.WorldId && e.ItemId == item.Id)) return false;
        var entry = g.History.Find(e => e.ItemId == item.Id);
        string origin = entry == null ? item.Origin : Loc.T("Text.Museum.Register.01", Society.HistoryDate(entry.Year), entry.Text);
        if (entry != null && g.Site(entry.SiteId) is { } site)
            origin += $"\n\n{site.Name}   {Game.LevelName(site.EndZ)}\n{site.Origin}";
        if (item.Kind == Kind.Blood) origin = Loc.T("Text.Museum.Register.02", item.Year, g.Player.Name);
        exhibits.Insert(0, new(g.WorldId, item.Id, g.Name, g.Seed, g.Generation, g.Player.Name,
            g.Year, item.Name, symbol, details, origin, JsonSerializer.SerializeToElement(item, Options)));
        Write(exhibits);
        return true;
    }

    public void Remove(Exhibit exhibit)
    {
        var exhibits = Read();
        if (exhibits.RemoveAll(e => e.WorldId == exhibit.WorldId && e.ItemId == exhibit.ItemId) != 0)
            Write(exhibits);
    }
}
