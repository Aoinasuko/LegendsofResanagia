using System.Text.Json.Serialization;

namespace Resanagia;

public partial class Tile
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? FaithAltar;
}

internal static class Altars
{
    internal static char Glyph { get; private set; }
    static int dungeonChance, ruinChance;

    internal static void Load()
    {
        var root = XmlData.Root("Altars.xml", "Altars");
        root.Only("glyph", "dungeonChance", "ruinChance");
        if (root.HasElements) throw root.Error("祭壇の設定は属性で指定してください。");
        Glyph = root.Glyph();
        dungeonChance = root.Number("dungeonChance", 0, 100);
        ruinChance = root.Number("ruinChance", 0, 100);
    }

    internal static string Name(Game g, string id) => Loc.T("Altars.Name", Faiths.Name(g, Faiths.ById[id]));
    static string Draw(Random rng) => Faiths.All[rng.Next(Faiths.All.Length)].Id;

    // Furnishing has already left the entrance, beds, pillars and decorations out.
    internal static void Church(Game g, Site town, List<(int X, int Y)> open)
    {
        var random = ModApi.RandomFor(g, "ChurchAltar", town.Id, town.Founded);
        var (x, y) = open[random.Next(open.Count)];
        g.At(x, y).FaithAltar = Draw(random);
    }

    // Roll once per site rather than once per floor. A deep dungeon can still
    // have at most one altar, even if the chosen floor has no safe location.
    internal static void Dungeon(Game g, Site site)
    {
        if (site.Kind != SiteKind.Dungeon || site.MinZ >= 0) return;
        var random = ModApi.RandomFor(g, "DungeonAltar", site.Id, site.Founded);
        if (random.Next(100) >= (site.DesignId == "relicRuin" ? ruinChance : dungeonChance)) return;
        int first = random.Next(-site.MinZ);
        for (int n = 0; n < -site.MinZ; ++n)
            if (Place(g, site, -1 - (first + n) % -site.MinZ, random)) return;
    }

    // A surviving church altar keeps its deity when the city falls.
    internal static void Ruin(Game g, Site ruin)
    {
        var random = ModApi.RandomFor(g, "RuinAltar", ruin.Id, ruin.Ruined);
        var old = g.Cells(ruin, 0).FirstOrDefault(c => c.Tile.FaithAltar != null).Tile;
        if (random.Next(100) >= ruinChance)
        {
            if (old != null) old.FaithAltar = null;
        }
        else if (old == null) Place(g, ruin, 0, random);
    }

    static bool Place(Game g, Site site, int z, Random random)
    {
        var floors = g.Cells(site, z).Where(c =>
            c.Tile is { Terrain: Terrain.Floor, Up: false, Down: false, Pillar: null, Trap: null, SecretDoor: false,
                BandId: 0, ShelfId: 0, BoardId: 0, Flood: null } &&
            (z == 0 || !g.At(c.X, c.Y, z + 1).Open) &&
            Heritage.At(g, c.X, c.Y, z) == null && Construction.At(g, c.X, c.Y, z) == null).ToArray();
        if (floors.Length == 0) return false;
        int start = random.Next(floors.Length);
        for (int n = 0; n < floors.Length; ++n)
        {
            var (x, y, t) = floors[(start + n) % floors.Length];
            if (g.Ground.Any(i => i.X == x && i.Y == y && i.Z == z)) continue;
            t.FaithAltar = Draw(random);
            return true;
        }
        return false;
    }
}
