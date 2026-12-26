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
    public static bool IsTool(Item i) => ToolUses.IsTool(i);
    public static bool IsOre(Item i) => i.Kind == Kind.Resource && i.BaseId == "ore-" + i.MaterialId &&
        Workshop.Parts.GetValueOrDefault(i.MaterialId)?.Material.Group == "metal";

    public static bool Protected(Game g, int x, int y, int rx, int ry)
    {
        foreach (long key in g.MineDepth.Keys)
            if (Math.Abs(key % Game.W - x) <= rx + 1 && Math.Abs(key / Game.W - y) <= ry + 1) return true;
        return false;
    }

    static bool Usable(Item item) => item.Identified && !Markets.Unpaid(item) && item.Rarity != Rarity.Unique && item.Durability > 0;
    public static Item? AvailableTool(Actor p, string id) => p.Bag
        .Where(i => ToolUses.Supports(i, id) && Usable(i)).MaxBy(Fieldwork.ToolRating);

    public static Item? BestTool(Game game, string id, string? material, out int best)
    {
        best = 0;
        Item? winner = null;
        foreach (var tool in game.Player.Bag)
        {
            if (!ToolUses.Supports(tool, id) || !Usable(tool)) continue;
            int score = ToolUses.Score(game, game.Player, tool, id, material);
            if (score <= best) continue;
            best = score;
            winner = tool;
        }
        return winner;
    }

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
        public Item? Selected { get; init; }
        public int Rating { get; init; }
        public (int Dx, int Dy)? Retreat { get; init; }
        public bool Down(Actor p) => p.Z > Z;
        public string Product => Deposit == null ? Loc.T("Log.Mining.Tunnel") :
            Loc.T("Log.Mining.Yield", Deposit.Ore ? Deposit.Name : Deposit.Part.Name, Count);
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
            return Loc.T("Text.Mining.Access.01");
        var here = g.At(p.X, p.Y, p.Z);
        if (z < p.Z && (here.Up || here.Down || here.Terrain == Terrain.Stairs))
            return Loc.T("Text.Mining.Access.02");
        if (z < p.Z && here.FloorMaterial != null) return Loc.T("Text.Mining.Access.03");
        if (z > 0) return Loc.T("Text.Mining.Access.01");
        if (Construction.At(g, x, y, z) != null || z != p.Z && Construction.At(g, x, y, p.Z) != null)
            return Loc.T("Text.Mining.Access.04");
        if (here.Aquatic) return Loc.T("Text.Mining.Access.05");
        if (g.Occupant(x, y, z) != null) return Loc.T("Text.Mining.Access.06");
        if (z == p.Z)
        {
            if (z == 0 && g.At(x, y) is { Terrain: Terrain.Tree or Terrain.Rock } surface && Natural(surface)) return "";
            if (z < 0 && Outcrop(g, x, y, z) != null) return "";
            return Loc.T("Text.Mining.Access.07");
        }
        if (p.Distance(x, y) != 0 || z != p.Z - 1) return Loc.T("Text.Mining.Access.08");
        if (here.Pillar != null) return Loc.T("Text.Mining.Access.09");
        if (here.SiteId != 0 || here.Facility != Facility.None ||
            !(p.Z == 0 ? Natural(here) && here.Terrain is Terrain.Ground or Terrain.Grass :
              here.Mine && here.Terrain == Terrain.Floor))
            return Loc.T("Text.Mining.Access.10");
        if (p.Z == 0 && (Farming.At(g, x, y, 0) != null || g.Plots.ContainsKey(Game.Index(x, y, 0)) ||
            g.Colonies.ContainsKey(Game.Index(x, y, 0)))) return Loc.T("Text.Mining.Access.11");
        if (Cooking.Burning(g, x, y, p.Z) || g.Ground.Any(i => p.Distance(i.X, i.Y, i.Z) == 0))
            return Loc.T("Text.Mining.Access.12");
        if (g.Inside(x, y, z))
        {
            var below = g.At(x, y, z);
            if (!below.Mine || below.Up || below.Down || below.FloorMaterial != null || below.Pillar != null ||
                below.BridgeMaterial != null) return Loc.T("Text.Mining.Access.13");
            if (below.Aquatic) return Loc.T("Text.Mining.Access.14");
            if (below.Open) return Loc.T("Text.Mining.Access.15");
            if (below.Terrain == Terrain.Lava) return Loc.T("Text.Mining.Access.16");
            if (below.Terrain is not (Terrain.Rock or Terrain.Floor)) return Loc.T("Text.Mining.Access.13");
        }
        else
        {
            if (!CanExpose(g, x, y, z)) return Loc.T("Text.Mining.Access.17");
            if (Magma(g, x, y, z)) return Loc.T("Text.Mining.Access.18");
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
        var item = BestTool(g, tool, face?.Part.Id, out int rating);
        int skill = Talents.Level(p, tool == Axe ? Talent.伐採 : Talent.採掘);
        int count = face == null ? 0 : (item?.EffectivePower ?? ItemDefinitions.All[tool].Power) +
            (skill - 1) / (tool == Axe ? 15 : 20);
        if (face != null) count = Math.Clamp(count * face.Yield / 100, 1, 999);
        var retreat = down ? Retreat(g) : null;
        if (item == null) error = Loc.T("Text.Mining.Inspect.01", ItemDefinitions.All[tool].Name);
        else if (down && retreat == null) error = Loc.T("Text.Mining.Inspect.02");
        else if (face != null && !Society.CanCarry(p, [new Item { BaseId = (face.Ore ? "ore-" : "stock-") + face.Part.Id, Kind = Kind.Resource }]))
            error = Inventory.Full;
        return new(x, y, z, tool, face, count, error) { Retreat = retreat, Selected = item, Rating = rating };
    }

    static bool Fail(Game g, string message) { g.Log(message); return false; }

    public static bool Dig(Game g, int x, int y, int z)
    {
        var p = g.Player;
        var work = Inspect(g, x, y, z);
        if (work.Error != "") return Fail(g, work.Error);
        var tool = work.Selected!;
        // Re-evaluated at completion by Inspect: a free cell at the start of
        // digging may have been occupied or flooded before the last blow.
        if (work.Retreat is { } step && !Sim.Move(g, step.Dx, step.Dy)) return Fail(g, Loc.T("Log.Mining.Dig.01"));
        var tile = z == 0 ? g.Pin(x, y) : g.Inside(x, y, z) ? g.At(x, y, z) : Expose(g, x, y, z);
        string verb;
        if (work.Down(p))
        {
            var above = p.Z == 0 ? g.Pin(x, y) : g.At(x, y, p.Z);
            above.Mine = tile.Mine = true;
            above.Terrain = Terrain.Chasm;
            above.Tilled = false;
            tile.Terrain = Terrain.Floor;
            Sim.FlowChanged(g, x, y, z + 1, p);
            verb = Loc.T("Log.Mining.Shaft", Game.LevelName(z));
        }
        else
        {
            tile.Terrain = z == 0 ? Terrain.Ground : Terrain.Floor;
            if (z == 0)
            {
                // Leave cleared land immediately available for planting.
                g.Regrows[Game.Index(x, y, 0)] = g.Turn + Farming.Day;
            }
            verb = Loc.T(work.Tool == Axe ? "Log.Mining.Fell" : "Log.Mining.Excavate", work.Deposit!.Name);
        }
        if (tile.Mine) Reveal(g, x, y, z);
        if (work.Deposit is { } d)
        {
            for (int n = 0; n < work.Count; ++n) p.ReceiveItem(d.Gather(g));
            Talents.Train(g, p, work.Tool == Axe ? Talent.伐採 : Talent.採掘);
            Stats.Gain(g, p, Stat.筋力, 3);
            Stats.Gain(g, p, Stat.耐久, 2);
            if (d.Part.Material.Behavior is { } behavior)
                WorldMod.Notify(g, behavior, () => behavior.OnGathered(g, p, tool, x, y, z, work.Count));
        }
        g.Log(Loc.T("Log.Mining.Result", verb, work.Product));
        ToolUses.Used(g, tool, work.Tool, x, y, z);
        Stability.Changed(g, x, y, z);
        return true;
    }

    public static bool Refine(Game g, Item ore)
    {
        var p = g.Player;
        if (!p.Alive || !p.Bag.Contains(ore) || !IsOre(ore) || !Usable(ore))
            return Fail(g, Loc.T("Log.Mining.Refine.01"));
        if (!Smithing.Available(g, Workshop.Benches["anvil"])) return Fail(g, Loc.T("Log.Mining.Refine.02"));
        if (!Society.CanCarry(p, [new Item { BaseId = "stock-" + ore.MaterialId, Kind = Kind.Resource }], [ore]))
            return Fail(g, Inventory.Full);
        var ingot = Workshop.Parts[ore.MaterialId].Create(g);
        ingot.Stolen = ore.Stolen;
        p.Bag.Remove(ore);
        p.ReceiveItem(ingot);
        if (MaterialDefinitions.Of(ingot)?.Behavior is { } behavior)
            WorldMod.Notify(g, behavior, () => behavior.OnRefined(g, p, ore, ingot));
        Talents.Train(g, p, Talent.道具製作);
        Stats.Gain(g, p, Stat.器用, 5);
        g.Log(Loc.T("Log.Mining.Refine.03", ore.Name, ingot.Name));
        return true;
    }
}
