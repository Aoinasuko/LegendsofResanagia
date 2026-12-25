using System.Xml.Linq;

namespace Resanagia;

public readonly record struct Germination(int Seed, int Day, int X, int Y, Terrain Soil, Biome Biome, int Height);

public abstract class Plant_Behavior : DefinitionBehavior
{
    public virtual bool Suitable(Germination site) => true;
    public virtual void OnRooted(Game game, Plant species, int x, int y, int day) { }
}

internal sealed record PlantHabitat(string[] Seasons, Terrain? Soil, Terrain? Host, int Lifetime, int? Offspring, Plant_Behavior? Behavior)
{
    internal static Dictionary<string, PlantHabitat> All = [];
    static readonly string[] Year = ["Spring", "Summer", "Autumn", "Winter"];

    internal static PlantHabitat? Read(XElement e)
    {
        if (e.Attributes().All(a => a.Name.LocalName is not ("seasons" or "soil" or "host" or "lifetime" or "offspring" or "class")))
            return null;
        var seasons = e.Attribute("seasons") == null ? Year : e.Required("seasons").Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (seasons.Any(s => !Year.Contains(s)) || seasons.Length != seasons.Distinct().Count()) throw e.Error("seasons の季節名と重複を確認してください。");
        Terrain? soil = e.Attribute("soil") == null ? null : e.Choice<Terrain>("soil");
        if (soil is not (null or Terrain.Ground or Terrain.Grass)) throw e.Error("soil は Ground か Grass を指定してください。");
        return new(seasons, soil, e.Attribute("host") == null ? null : e.Choice<Terrain>("host"),
            e.IntOr("lifetime", 12, 1, 120), e.Attribute("offspring") == null ? null : e.Number("offspring", 1, 8),
            ModHooks.Bind<Plant_Behavior>(e));
    }

    internal static bool Accepts(Game game, Plant plant, int x, int y, int day)
    {
        if (All.Count == 0 || !All.TryGetValue(plant.Id, out var rule)) return true;
        Tile tile = game.At(x, y);
        if (!rule.Seasons.Contains(Year[day % 120 / 30]) || rule.Soil != null && rule.Soil != tile.Terrain) return false;
        if (rule.Host != null)
        {
            bool found = false;
            for (int yy = y - 1; !found && yy <= y + 1; yy++)
                for (int xx = x - 1; xx <= x + 1; xx++)
                    if ((xx != x || yy != y) && game.Inside(xx, yy) && game.At(xx, yy).Terrain == rule.Host)
                    { found = true; break; }
            if (!found) return false;
        }
        return rule.Behavior is not { } hook || WorldMod.Try(game, hook, true, () =>
            hook.Suitable(new(game.Seed, day, x, y, tile.Terrain, tile.Biome, tile.Height)));
    }
}
