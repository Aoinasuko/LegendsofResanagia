using System.Text.Json.Serialization;

namespace Resanagia;

public partial class Tile
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool Tilled;

    // Keep public crops with their settlement, out of the player's garden
    // list and the set of plants that disperse seeds every day.
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public FarmPlot? VillageCrop;
}

public sealed class Item_Hoe : Item_Usable
{
    public override UseResult OnUse(Game game, Actor user, Item item) =>
        user == game.Player && Farming.Till(game) ? UseResult.Keep : UseResult.Cancel;
}

internal static partial class Farming
{
    internal static bool Till(Game g)
    {
        var p = g.Player;
        var tile = g.At(p.X, p.Y, p.Z);
        if (p.Z != 0 || !Soil(tile) || tile.Pillar != null || Construction.At(g, p.X, p.Y, 0) != null ||
            Cooking.Burning(g, p.X, p.Y, 0)) return Fail(g, Loc.T("Fields.NeedSoil"));
        if (tile.Tilled) return Fail(g, Loc.T("Fields.Already"));
        if (At(g, p.X, p.Y, 0) is { Plot: null }) return Fail(g, Loc.T("Fields.ClearFirst"));
        long key = Game.Index(p.X, p.Y, 0);
        g.Colonies.Remove(key);
        g.Regrows.Remove(key);
        tile = g.Pin(p.X, p.Y);
        tile.Terrain = Terrain.Ground;
        tile.Tilled = true;
        Talents.Train(g, p, Talent.農業);
        g.Log(Loc.T("Fields.Tilled"));
        return true;
    }

    internal static void VillageField(Game g, Site site, int x, int y, int width, int height)
    {
        var crops = g.Plants.Where(p => p.Fixed && p.Type == "作物" && p.Touch == 0 && !p.Airborne &&
            p.Effect is Essence.Food or Essence.Ward or Essence.Heal or Essence.Antidote or Essence.Mana or Essence.Light).ToArray();
        if (crops.Length == 0) return;
        var biome = g.At(site.X, site.Y).Biome;
        var local = crops.Where(p => p.Biomes.Contains(biome)).ToArray();
        if (local.Length == 0) local = crops;
        var rng = ModApi.RandomFor(g, "Village.Field", site.Id, site.Founded);
        for (int row = 0; row < height; ++row)
        {
            var crop = local[rng.Next(local.Length)];
            for (int col = 0; col < width; ++col)
            {
                int tx = x + col, ty = y + row;
                var tile = g.At(tx, ty);
                if (tile.SiteId != site.Id || tile.Facility != Facility.None || tile.Tilled ||
                    tile.Terrain is not (Terrain.Grass or Terrain.Ground or Terrain.Tree)) continue;
                long key = Game.Index(tx, ty, 0);
                if (g.Plots.ContainsKey(key)) continue;
                g.Colonies.Remove(key);
                g.Regrows.Remove(key);
                tile.Terrain = Terrain.Ground;
                tile.Tilled = true;
                // The village was already tending this row before the traveller arrived.
                tile.VillageCrop = new(tx, ty, crop.Id, g.Turn - crop.Days * Day, g.Turn,
                    crop.Days * 24, crop.Yield, true, false);
            }
        }
    }

    internal static Site? HarvestOwner(Game g, Stand stand)
    {
        var tile = g.At(stand.X, stand.Y);
        return tile.VillageCrop != null && tile.VillageCrop == stand.Plot &&
            g.Site(tile.SiteId) is { IsTown: true, PlayerFounded: false } owner ? owner : null;
    }
}
