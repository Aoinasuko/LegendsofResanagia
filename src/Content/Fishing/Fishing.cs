namespace Resanagia;

internal static partial class Fishing
{
    internal static bool IsTackle(Item item) => item.Kind == Kind.Tool && (rods.Contains(item.BaseId) || baits.Contains(item.BaseId));
    internal static bool Usable(Item i) => IsTackle(i) && i.Identified && !i.Spoiled && !Markets.Unpaid(i) &&
        i.Durability > 0 && (!baits.Contains(i.BaseId) || i.Rarity != Rarity.Unique);

    internal readonly record struct Tackle(Item? Rod, Item? Bait, int BaitCount);

    internal static Tackle Select(Actor p, Item? selected = null)
    {
        Item? Pick(HashSet<string> ids) => selected != null && ids.Contains(selected.BaseId)
            ? p.Bag.Contains(selected) && Usable(selected) ? selected : null
            : p.Bag.Where(i => ids.Contains(i.BaseId) && Usable(i)).MaxBy(i => i.EffectivePower);
        var bait = Pick(baits);
        return new(Pick(rods), bait, bait == null ? 0 : p.Bag.Count(i => i.BaseId == bait.BaseId && Usable(i)));
    }

    internal static string? Problem(Actor p, Tackle gear)
    {
        if (!p.Alive || Sim.Immobilized(p) || !Hands.Left(p) && !Hands.Right(p)) return Loc.T("Fishing.Unable");
        if (gear.Rod is not { } rod || !rods.Contains(rod.BaseId) || !p.Bag.Contains(rod) || !Usable(rod))
            return Loc.T("Fishing.NoRod");
        if (gear.Bait is not { } bait || !baits.Contains(bait.BaseId) || !p.Bag.Contains(bait) || !Usable(bait))
            return Loc.T("Fishing.NoBait");
        return null;
    }

    static FishingWater? WaterAt(Game g, int x, int y, bool countChannel)
    {
        if (!g.Inside(x, y)) return null;
        var tile = g.At(x, y);
        if (tile.Flood != null || !countChannel && tile.BridgeMaterial != null) return null;
        return tile.Channel switch
        {
            Terrain.Water => FishingWater.River,
            Terrain.Sea => FishingWater.Sea,
            Terrain.Oasis => FishingWater.Pond,
            _ => null
        };
    }

    static readonly (int X, int Y)[] steps = [(1, 0), (0, 1), (-1, 0), (0, -1)];

    internal static FishingWater? Spot(Game g, int x, int y)
    {
        if (g.Player.Distance(x, y, 0) > 1 || WaterAt(g, x, y, false) is not { } water) return null;
        // Never flood-fill an entire ocean. Decks block a cast but preserve the current under them.
        HashSet<(int, int)> seen = [(x, y)];
        Queue<(int X, int Y)> queue = new();
        queue.Enqueue((x, y));
        int tiles = 0;
        while (queue.TryDequeue(out var p))
        {
            if (++tiles >= MinTiles) return water;
            foreach (var d in steps)
            {
                int nx = p.X + d.X, ny = p.Y + d.Y;
                if (seen.Add((nx, ny)) && WaterAt(g, nx, ny, true) == water) queue.Enqueue((nx, ny));
            }
        }
        return null;
    }

    internal static int Chance(Actor p, FishingWater water, Tackle gear) =>
        Math.Clamp(waters[water].Chance + Faiths.Gift(p).Fishing + (Skill.Level(p) - 1) * perLevel +
            Stats.Delta(p, Stat.器用) * perDexterity + gear.Rod!.EffectivePower + gear.Bait!.EffectivePower, minChance, maxChance);

    static List<(WildFood Fish, int Weight)> Candidates(Game g, Pool pool, FishingContext context)
    {
        List<(WildFood, int)> result = [];
        foreach (var fish in g.WildFoods)
        {
            if (fish.Type != "魚") continue;
            int weight = pool.Weights.GetValueOrDefault(fish.Name, pool.DefaultWeight);
            if (pool.Behavior is { } hook && ModHooks.Enabled(hook))
            {
                try { weight = Math.Clamp(hook.Weight(context, fish, weight), 0, 10000); }
                catch (Exception ex) { ModHooks.Failed(g, hook, ex); }
            }
            if (weight > 0) result.Add((fish, weight));
        }
        return result;
    }

    internal static bool Cast(Game g, int x, int y, Tackle gear)
    {
        bool Fail(string reason) { g.Log(reason); return false; }
        var p = g.Player;
        if (Problem(p, gear) is { } problem) return Fail(problem);
        if (Spot(g, x, y) is not { } water) return Fail(Loc.T("Fishing.NoWater", MinTiles));
        var pool = waters[water];
        FishingContext context = new(water, g.Seed, x, y, g.Year, g.Day, g.Minute, Skill.Level(p),
            Stats.Value(p, Stat.器用), gear.Rod!.BaseId, gear.Bait!.BaseId);
        var candidates = Candidates(g, pool, context);
        if (candidates.Count == 0) return Fail(Loc.T("Fishing.NoFish"));

        p.Bag.Remove(gear.Bait);
        bool caught = g.Roll(100) < Skill.Chance(g, p, Chance(p, water, gear));
        Skill.Practice(g, p, caught ? 2 : 1);
        Stats.Gain(g, p, Stat.器用, caught ? 4 : 1);
        if (ModHooks.Active) ModHooks.ToolUsed(g, gear.Rod, "fishing", x, y, 0);
        if (!caught)
        {
            g.Log(Loc.T("Fishing.Miss"));
            return true;
        }

        int roll = g.Roll(candidates.Sum(c => c.Weight));
        var species = candidates.First(c => (roll -= c.Weight) < 0).Fish;
        var fish = Cooking.Create(g, "fish", species);
        bool carry = Society.CanCarry(p, [fish]);
        if (carry) p.ReceiveItem(fish);
        else
        {
            (fish.X, fish.Y, fish.Z) = (p.X, p.Y, p.Z);
            g.Ground.Add(fish);
        }
        g.Log(Loc.T(carry ? "Fishing.Caught" : "Fishing.Dropped", fish.Label, Cooking.Warning(fish.Serving)));
        if (pool.Behavior is { } hook && ModHooks.Enabled(hook))
        {
            try { hook.OnCaught(g, p, fish, context); }
            catch (Exception ex) { ModHooks.Failed(g, hook, ex); }
        }
        return true;
    }
}
