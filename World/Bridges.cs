using System.Text.Json.Serialization;

namespace Resanagia;

public partial class Tile
{
    // A bridge is an independent layer between the terrain and a possible
    // building. Depth belongs to the original water column, not to the deck.
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? BridgeMaterial;
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public Terrain UnderBridge;
    internal Terrain Channel => BridgeMaterial == null ? Terrain : UnderBridge;
    internal bool WaterColumn => Depth > 0 && Channel is Terrain.Water or Terrain.Sea;
}

internal static class Bridges
{
    public static void Cover(Tile tile, string material)
    {
        tile.UnderBridge = tile.Terrain;
        tile.BridgeMaterial = material;
        tile.Terrain = Terrain.Bridge;
    }

    public static int Color(string? material) => material != null && MaterialDefinitions.All[material].Group == "stone"
        ? 0xafc7e2 : 0xdaba86;

    public static string Name(Tile tile)
    {
        var material = MaterialDefinitions.All[tile.BridgeMaterial!];
        return $"{(material.Group == "stone" ? "石橋" : "木橋")}（{material.Name}）";
    }

    public static string Description(Tile tile)
    {
        string under = tile.UnderBridge switch
        {
            Terrain.Sea => $"海    水深 {tile.Depth} 層",
            Terrain.Water => $"川    水深 {tile.Depth} 層",
            Terrain.Fall => "滝",
            Terrain.Lava => "溶岩",
            Terrain.Cliff => "崖",
            _ => "吹き抜け"
        };
        return $"{Name(tile)}    橋の下    {under}\n人や動物が歩ける。[B] で上に壁や家具を設置できる。";
    }

    public static bool Break(Game g, int x, int y, int z = 0)
    {
        if (!g.Inside(x, y, z) || g.At(x, y, z).BridgeMaterial is not { } material) return false;
        // Pin the change before removing fittings so a generated bridge
        // cannot reappear when the terrain cache is cleared or the save loaded.
        var tile = z == 0 ? g.Pin(x, y) : g.At(x, y, z);
        var work = Construction.At(g, x, y, z);
        string name = Name(tile);
        Construction.DestroyAt(g, x, y, z);
        Storeys.Detach(g, x, y, z);
        g.Campfires.Remove(Game.Index(x, y, z));
        tile.Terrain = tile.UnderBridge;
        tile.UnderBridge = default;
        tile.BridgeMaterial = null;
        g.Log(work == null ? $"{name}が壊れた。" : $"{name}が壊れ、上の{work.Name}も崩れた。");
        Stability.Impact(g, x, y, z, material);
        Stability.Changed(g, x, y, z);
        return true;
    }
}
