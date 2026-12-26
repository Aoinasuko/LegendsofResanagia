using System.Text.Json.Serialization;

namespace Resanagia;

public partial class Actor
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public int NextEggDay;
}

// The embryo travels with the physical item. Moving it never restarts incubation.
public sealed record EggData(string Species, int LaidOn, int HatchesOn, Parentage Parents);

public partial class Item
{
    // Only fertile eggs carry an embryo. Shop stock and copies are food only.
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public EggData? Egg;
}

internal static partial class Family
{
    internal static void Imprint(Game g, Actor hatchling)
    {
        // Keep the biological parents for inheritance. Recognition is a social bond.
        SetBond(g, g.Player, hatchling, 100);
        hatchling.Affinity = 100;
        g.Log(Loc.T("Egg.Imprint", hatchling.DisplayName(g)));
        Society.Join(g, hatchling);
    }
}

internal static class Eggs
{
    static readonly (int X, int Y)[] HatchSites =
        [(0, 0), (0, -1), (1, 0), (0, 1), (-1, 0), (-1, -1), (1, -1), (1, 1), (-1, 1)];

    internal static bool Due(Actor a, int today) =>
        a.Sex == Sex.Female && a.Role is Role.Animal or Role.Monster && a.Alive && !a.Detained &&
        Ecology.Of(a) is { EggInterval: > 0 } rule && Family.Adult(a) &&
        (a.NextEggDay != 0 ? today >= a.NextEggDay : today % rule.EggInterval == a.Id % rule.EggInterval);

    static bool Suitable(Game g, Actor mother, int x, int y, int z)
    {
        if (!g.Inside(x, y, z)) return false;
        var t = g.At(x, y, z);
        return t.Passable && t.Trap == null && !t.Up && !t.Down &&
            (mother.Marine ? t.Aquatic : Item_Expedition.Dry(t));
    }

    static (int X, int Y)? LayingSpot(Game g, Actor mother, EcologyRule rule)
    {
        if (rule.NestEggs && mother.Distance(mother.HomeX, mother.HomeY, mother.HomeZ) > 1) return null;
        if (Suitable(g, mother, mother.X, mother.Y, mother.Z)) return (mother.X, mother.Y);
        // The center of a nest can be a stair or a trap. Use another tile
        // within the nest, so a female returning to its center can still lay.
        if (rule.NestEggs)
            foreach (var (dx, dy) in HatchSites)
            {
                int x = mother.HomeX + dx, y = mother.HomeY + dy;
                if (mother.Distance(x, y) <= 1 && Suitable(g, mother, x, y, mother.Z)) return (x, y);
            }
        return null;
    }

    static bool Hatch(Game g, EggData egg, int today, EcologyPopulation population, int x, int y, int z, bool carried)
    {
        if (population.Find(egg.Parents.Mother) is not { } mother || Ecology.Of(mother) is not { } rule ||
            !carried && (!Suitable(g, mother, x, y, z) || population.Full(mother, rule, x, y, z))) return false;

        // First try the shell's tile. Its mother may still be sitting on it.
        foreach (var (dx, dy) in HatchSites)
        {
            int nx = x + dx, ny = y + dy;
            if (!Suitable(g, mother, nx, ny, z) || population.Occupied(nx, ny, z)) continue;
            var child = population.Birth(mother, egg.Parents, nx, ny, z, today);
            if (child == null) return false;
            if (carried) Family.Imprint(g, child);
            return true;
        }
        return false;
    }

    internal static void Day(Game g, int today, EcologyPopulation population)
    {
        void Incubate(List<Item> items, int x, int y, int z, bool carried, bool cooled = false)
        {
            for (int n = items.Count - 1; n >= 0; --n)
            {
                var item = items[n];
                if (item.Egg == null && item.Contents.Count == 0 || Markets.Unpaid(item)) continue;
                if (items == g.Ground) (x, y, z) = (item.X, item.Y, item.Z);
                if (item.Contents.Count != 0) Incubate(item.Contents, x, y, z, carried, cooled || Freshness.Cooled(item));
                if (item.Egg is not { } egg) continue;
                bool expired = g.AwaitingHeir && !cooled && Freshness.ExpiredAfter(item, 24);
                if (expired || !item.Spoiled && today >= egg.HatchesOn && Hatch(g, egg, today, population, x, y, z, carried))
                    items.RemoveAt(n);
            }
        }
        var player = g.Player;
        if (!g.AwaitingHeir && player.Alive) Incubate(player.Bag, player.X, player.Y, player.Z, true);
        Incubate(g.Ground, 0, 0, 0, false);

        foreach (var mother in g.Actors)
        {
            if (!Due(mother, today)) continue;
            var rule = Ecology.Of(mother)!;
            // A female delayed on her way back to the nest remains due.
            mother.NextEggDay = today;
            if (LayingSpot(g, mother, rule) is not { } spot) continue;
            var father = population.Mate(mother, rule);
            var parents = Family.Combine(mother, father ?? mother, ModApi.RandomFor(g, "Core.Eggs", mother.Id, today));
            if (father == null) parents = parents with { Father = 0, FatherName = Loc.T("Egg.UnknownParent") };
            var item = ItemDefinitions.Supply(g, rule.EggItem);
            (item.X, item.Y, item.Z) = (spot.X, spot.Y, mother.Z);
            item.Egg = new(mother.Species, today, today + rule.Incubation, parents);
            g.Ground.Add(item);
            mother.NextEggDay = today + rule.EggInterval;
        }
    }
}
