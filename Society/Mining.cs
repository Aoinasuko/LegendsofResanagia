using System.Text.Json.Serialization;

namespace Resanagia;

public partial class Tile
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool Mine;
}

public partial class Game
{
    // Surface column key -> deepest exposed face, including the rock at a tunnel's edge.
    public Dictionary<long, int> MineDepth = [];
}

internal static partial class Mining
{
    public const string Axe = "loggingAxe", Shovel = "shovel", Pick = "pickaxe";
    public static bool IsTool(Item i) => i.Kind == Kind.Tool && i.BaseId is Axe or Shovel or Pick;
    public static bool IsOre(Item i) => i.Kind == Kind.Resource && i.BaseId == "ore-" + i.MaterialId &&
        Workshop.Parts.GetValueOrDefault(i.MaterialId)?.Material.Group == "metal";

    public static void Stock(Game g, Actor merchant)
    {
        if (merchant.Facility is not (Facility.Market or Facility.Smith)) return;
        foreach (string id in new[] { Axe, Shovel, Pick })
            merchant.Bag.Add(ItemDefinitions.Supply(g, id));
    }

    public static bool Protected(Game g, int x, int y, int rx, int ry)
    {
        foreach (long key in g.MineDepth.Keys)
            if (Math.Abs(key % Game.W - x) <= rx + 1 && Math.Abs(key / Game.W - y) <= ry + 1) return true;
        return false;
    }

    static bool Usable(Item item) => item.Identified && !Markets.Unpaid(item) && item.Rarity != Rarity.Unique && item.Durability > 0;
    public static Item? AvailableTool(Actor p, string id) => p.Bag
        .Where(i => i.BaseId == id && IsTool(i) && Usable(i)).MaxBy(Fieldwork.ToolRating);

    static bool Natural(Tile top) => top.SiteId == 0 && top.Facility == Facility.None &&
        top.ShelfId == 0 && top.BandId == 0 && top.BoardId == 0 &&
        top.Terrain is Terrain.Ground or Terrain.Grass or Terrain.Tree or Terrain.Berry or Terrain.Rock;

    // Never stamp a wall on a water column or an existing staircase, ruin,
    // ravine or other authored cell. Underground wilderness has no mutable
    // tile until exposed. The engine's fallback Bedrock tile is shared.
    static bool CanExpose(Game g, int x, int y, int z)
    {
        if (!g.Inside(x, y) || z is < Game.MinZ or >= 0) return false;
        var top = g.At(x, y);
        return (top.Mine || Natural(top) || top is { Terrain: Terrain.Road, SiteId: 0, BandId: 0 }) &&
            !g.Inside(x, y, z);
    }

    static Tile Expose(Game g, int x, int y, int z)
    {
        var tile = new Tile
        {
            Terrain = Magma(g, x, y, z) ? Terrain.Lava : Terrain.Rock,
            Biome = g.At(x, y).Biome,
            Height = 4 * z,
            Mine = true
        };
        long key = Game.Index(x, y, 0);
        g.MineDepth[key] = Math.Min(z, g.MineDepth.GetValueOrDefault(key));
        g.Levels.Add(Game.Index(x, y, z), tile);
        return tile;
    }

    static void Reveal(Game g, int x, int y, int z)
    {
        for (int ny = y - 1; ny <= y + 1; ny++)
            for (int nx = x - 1; nx <= x + 1; nx++)
                if (CanExpose(g, nx, ny, z)) Expose(g, nx, ny, z);
    }

    public sealed record Work(int X, int Y, int Z, string Tool, Deposit? Deposit, int Count, string Error)
    {
        public (int Dx, int Dy)? Retreat { get; init; }
        public bool Down(Actor p) => p.Z > Z;
        public string Product => Deposit == null ? "既存の坑道へ接続" :
            (Deposit.Ore ? Deposit.Name : Deposit.Part.Name) + $" × {Count}";
    }

    static readonly (int Dx, int Dy)[] Neighbors =
        [(-1, 0), (1, 0), (0, -1), (0, 1), (-1, -1), (1, -1), (-1, 1), (1, 1)];

    static (int Dx, int Dy)? Retreat(Game g)
    {
        var p = g.Player;
        int height = g.At(p.X, p.Y, p.Z).Height;
        foreach (var (dx, dy) in Neighbors)
        {
            int x = p.X + dx, y = p.Y + dy, z = p.Z;
            var t = g.At(x, y, z);
            if (t.Terrain is not (Terrain.Ground or Terrain.Grass or Terrain.Floor or Terrain.Stairs or Terrain.Road or Terrain.Bridge) ||
                height - t.Height > 2 && t.Terrain is not (Terrain.Stairs or Terrain.Road or Terrain.Bridge) ||
                g.Occupant(x, y, z) != null || Cooking.Burning(g, x, y, z) || Sim.CloudAt(g, x, y, z) != null ||
                Discipline.At(g, x, y, z) != null || Farming.At(g, x, y, z) is { Dangerous: true }) continue;
            return (dx, dy);
        }
        return null;
    }

    static string Access(Game g, int x, int y, int z)
    {
        var p = g.Player;
        if (!p.Alive || !g.Inside(x, y) || p.Distance(x, y) > 1 || z < Game.MinZ)
            return "ここには掘れない。";
        var here = g.At(p.X, p.Y, p.Z);
        if (z < p.Z && (here.Up || here.Down || here.Terrain == Terrain.Stairs))
            return "階段の真下は掘れない。隣の岩を掘り、横穴へ移って足元を掘ろう。";
        if (z < p.Z && here.FloorMaterial != null) return "自分で造った床の真下は掘れない。";
        if (z > 0) return "ここには掘れない。";
        if (Construction.At(g, x, y, z) != null || z != p.Z && Construction.At(g, x, y, p.Z) != null)
            return "建物や家具のある場所は掘れない。";
        if (here.Aquatic) return "水から上がろう。";
        if (g.Occupant(x, y, z) != null) return "生き物がいる。";
        if (z == p.Z)
        {
            if (z == 0 && g.At(x, y) is { Terrain: Terrain.Tree or Terrain.Rock } surface && Natural(surface)) return "";
            if (z < 0 && Outcrop(g, x, y, z) != null) return "";
            return "岩や樹木のそばで使おう。";
        }
        if (p.Distance(x, y) != 0 || z != p.Z - 1) return "足元から一階ずつ掘ろう。";
        if (here.Pillar != null) return "柱の下は掘れない。";
        if (here.SiteId != 0 || here.Facility != Facility.None ||
            !(p.Z == 0 ? Natural(here) && here.Terrain is Terrain.Ground or Terrain.Grass :
              here.Mine && here.Terrain == Terrain.Floor))
            return "野外の大地・草むらか、自分で掘った坑道で作業しよう。";
        if (p.Z == 0 && (Farming.At(g, x, y, 0) != null || g.Plots.ContainsKey(Game.Index(x, y, 0)) ||
            g.Colonies.ContainsKey(Game.Index(x, y, 0)))) return "植物がある。[Shift+F] で収穫か草取りをしよう。";
        if (Cooking.Burning(g, x, y, p.Z) || g.Ground.Any(i => p.Distance(i.X, i.Y, i.Z) == 0))
            return "足元の品物や焚火を片付けよう。";
        if (g.Inside(x, y, z))
        {
            var below = g.At(x, y, z);
            if (!below.Mine || below.Up || below.Down || below.FloorMaterial != null || below.Pillar != null ||
                below.BridgeMaterial != null) return "既存の地形や構造物に当たる。";
            if (below.Aquatic) return "真下は水没した坑道だ。";
            if (below.Open) return "真下は吹き抜けだ。別の場所を掘ろう。";
            if (below.Terrain == Terrain.Lava) return "真下は溶岩。ほかの場所から掘ろう。";
            if (below.Terrain is not (Terrain.Rock or Terrain.Floor)) return "既存の地形や構造物に当たる。";
        }
        else
        {
            if (!CanExpose(g, x, y, z)) return "この場所には掘り進めない。";
            if (Magma(g, x, y, z)) return "真下は溶岩。横穴を掘って場所を変えよう。";
        }
        return "";
    }

    public static Work Inspect(Game g, int x, int y, int z)
    {
        var p = g.Player;
        bool down = p.Z > z;
        string tool = down ? p.Z == 0 ? Shovel : Pick : g.At(x, y, z).Terrain == Terrain.Tree ? Axe : Pick;
        string error = Access(g, x, y, z);
        if (error != "") return new(x, y, z, tool, null, 0, error);
        var face = down && g.At(x, y, z).Walkable ? null : tool == Axe ? Wood(g, x, y) : Stone(g, x, y, z);
        var item = AvailableTool(p, tool);
        int skill = Talents.Level(p, tool == Axe ? Talent.伐採 : Talent.採掘);
        int count = face == null ? 0 : (item?.Power ?? ItemDefinitions.All[tool].Power) +
            (skill - 1) / (tool == Axe ? 15 : 20);
        var retreat = down ? Retreat(g) : null;
        if (item == null) error = $"使える{ItemDefinitions.All[tool].Name}がない。手持ちの鑑定済みで支払い済みの道具が必要。";
        else if (down && retreat == null) error = "穴の縁へ退避できない。先に隣の岩を掘るなどして足場を確保しよう。";
        else if (face != null && !Society.CanCarry(p, [new Item { BaseId = (face.Ore ? "ore-" : "stock-") + face.Part.Id, Kind = Kind.Resource }]))
            error = Inventory.Full;
        return new(x, y, z, tool, face, count, error) { Retreat = retreat };
    }

    static bool Fail(Game g, string message) { g.Log(message); return false; }

    public static bool Dig(Game g, int x, int y, int z)
    {
        var p = g.Player;
        var work = Inspect(g, x, y, z);
        if (work.Error != "") return Fail(g, work.Error);
        // Re-evaluated at completion by Inspect: a free cell at the start of
        // digging may have been occupied or flooded before the last blow.
        if (work.Retreat is { } step && !Sim.Move(g, step.Dx, step.Dy)) return Fail(g, "退避できず、掘削を中断した。");
        var tile = z == 0 ? g.Pin(x, y) : g.Inside(x, y, z) ? g.At(x, y, z) : Expose(g, x, y, z);
        string verb;
        if (work.Down(p))
        {
            var above = p.Z == 0 ? g.Pin(x, y) : g.At(x, y, p.Z);
            above.Mine = tile.Mine = true;
            above.Terrain = Terrain.Chasm;
            tile.Terrain = Terrain.Floor;
            Sim.FlowChanged(g, x, y, z + 1, p);
            verb = $"{Game.LevelName(z)}まで穴を開け、隣に退避した。[B] で穴に階段を造れる";
        }
        else
        {
            tile.Terrain = z == 0 ? Terrain.Ground : Terrain.Floor;
            if (z == 0)
            {
                // Leave cleared land immediately available for planting.
                g.Regrows[Game.Index(x, y, 0)] = g.Turn + Farming.Day;
            }
            verb = work.Tool == Axe ? $"{work.Deposit!.Name}を伐採した" : $"{work.Deposit!.Name}を掘った";
        }
        if (tile.Mine) Reveal(g, x, y, z);
        if (work.Deposit is { } d)
        {
            for (int n = 0; n < work.Count; ++n) p.Bag.Add(d.Gather(g));
            Talents.Train(g, p, work.Tool == Axe ? Talent.伐採 : Talent.採掘);
            Stats.Gain(g, p, Stat.筋力, 3);
            Stats.Gain(g, p, Stat.耐久, 2);
        }
        g.Log($"{verb}。{work.Product}");
        Stability.Changed(g, x, y, z);
        return true;
    }

    public static bool Refine(Game g, Item ore)
    {
        var p = g.Player;
        if (!p.Alive || !p.Bag.Contains(ore) || !IsOre(ore) || !Usable(ore))
            return Fail(g, "鑑定済みで支払い済みの鉱石が必要。");
        if (!Smithing.Available(g, Workshop.Benches["anvil"])) return Fail(g, "精錬には金床が必要。鍛冶屋で借りよう。");
        if (!Society.CanCarry(p, [new Item { BaseId = "stock-" + ore.MaterialId, Kind = Kind.Resource }], [ore]))
            return Fail(g, Inventory.Full);
        var ingot = Workshop.Parts[ore.MaterialId].Create(g);
        ingot.Stolen = ore.Stolen;
        p.Bag.Remove(ore);
        p.Bag.Add(ingot);
        Talents.Train(g, p, Talent.道具製作);
        Stats.Gain(g, p, Stat.器用, 5);
        g.Log($"{ore.Name}を精錬し、{ingot.Name}を得た。");
        return true;
    }
}
