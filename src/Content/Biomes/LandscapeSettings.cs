using System.Xml.Linq;

namespace Resanagia;

public readonly record struct TerrainContext(int Seed, int X, int Y, string Biome, int Landmass);
public readonly record struct TerrainProfile(Terrain Cover, int Height);

public abstract class Terrain_Behavior : DefinitionBehavior
{
    // Shared by map sampling and live cells. A query may run zero or many times.
    public abstract TerrainProfile Sample(TerrainContext context, TerrainProfile original);
}

internal sealed record LandscapeSettings(
    int Islands, int MinRadius, int MaxRadius, int Pairs, int Spacing, int CentralWidth, int OuterWidth,
    int Depth, int FallPeriod, int SeaSlope, int MinTowns, int MaxTowns, int MinSurvivingTowns,
    int MaxSurvivingTowns, Terrain_Behavior? Handler)
{
    internal static LandscapeSettings Current { get; private set; } = null!;

    internal static void Read(XElement root)
    {
        root.Only();
        if (root.Elements().Count() != 1 || root.Element("Land") is not { } e || e.HasElements ||
            !string.IsNullOrWhiteSpace(e.Value) || e.Required("id") != "world")
            throw root.Error("Land id=world が 1 件必要です。");
        e.Only("id", "islands", "minRadius", "maxRadius", "riverPairs", "spacing", "centralWidth",
            "outerWidth", "depth", "fallPeriod", "seaSlope", "minTowns", "maxTowns", "minSurvivingTowns", "maxSurvivingTowns", "class");
        int min = e.Number("minRadius", 1000, 2400);
        int towns = e.IntOr("minTowns", 50, 8, 120);
        int foundingMax = e.IntOr("maxTowns", Math.Max(towns, 70), towns, 120);
        // Leave room for a missing village, slum, tribal settlement and island port.
        int survivors = e.IntOr("minSurvivingTowns", Math.Max(120, foundingMax + 4), foundingMax + 4, 300);
        Current = new(e.Number("islands", 2, 20), min, e.Number("maxRadius", min, 5000),
            e.Number("riverPairs", 0, 4), e.Number("spacing", 6500, 9000), e.Number("centralWidth", 4, 30),
            e.Number("outerWidth", 4, 30), e.Number("depth", 1, 25), e.Number("fallPeriod", 5, 5000),
            e.Number("seaSlope", 1, 100), towns, foundingMax,
            survivors, e.IntOr("maxSurvivingTowns", Math.Max(survivors, 150), survivors, 300),
            ModHooks.Bind<Terrain_Behavior>(e));
    }

    internal static int Basin(int offset) => (int)Math.Round(offset / (double)Current.Spacing);

    internal static void Sample(Game game, TerrainContext where, ref Terrain cover, ref int height)
    {
        if (Current.Handler is not { } handler || !ModHooks.Enabled(handler)) return;
        try
        {
            var result = handler.Sample(where, new(cover, height));
            if (result.Cover is not (Terrain.Ground or Terrain.Grass or Terrain.Tree or Terrain.Berry or
                Terrain.Rock or Terrain.Lava or Terrain.Oasis) || result.Height is < 0 or > Game.MaxZ)
                throw new InvalidDataException("地表または標高が範囲外です。");
            (cover, height) = result;
        }
        catch (Exception ex) { ModHooks.Failed(game, handler, ex); }
    }
}
