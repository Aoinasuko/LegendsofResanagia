namespace Resanagia;

internal static partial class Fishing
{
    // Posting uses the board's deterministic stream. Do not consult the player's
    // equipment or invoke cast-time DLL effects while generating distant towns.
    internal static Errand? Order(Game g, Random rng)
    {
        if (orderChance == 0 || maxChance == 0 || rng.Next(100) >= orderChance) return null;
        var fish = g.WildFoods.Where(f => f.Type == "魚" && f.Poison == 0 &&
            waters.Values.Any(w => w.Weights.GetValueOrDefault(f.Name, w.DefaultWeight) > 0)).ToArray();
        if (fish.Length == 0) return null;
        string name = fish[rng.Next(fish.Length)].Name;
        int count = rng.Next(minCount, maxCount + 1);
        return new()
        {
            Kind = ErrandKind.Fish,
            Key = name,
            Goal = name,
            Count = count,
            Gold = count * goldPerFish,
            Brief = "Fishing.OrderBrief"
        };
    }

    internal static bool Matches(Item item, string species) =>
        item.Kind == Kind.Food && item.BaseId == Cooking.Prefix + "fish-" + species &&
        item.Serving is { Type: "魚", Raw: true, Human: false, Poison: 0 } f && f.Source == species;

    internal static FishingWater PreferredWater(Game g, string species) =>
        waters.MaxBy(pair =>
        {
            var w = pair.Value;
            int total = g.WildFoods.Where(f => f.Type == "魚")
                .Sum(f => w.Weights.GetValueOrDefault(f.Name, w.DefaultWeight));
            return total == 0 ? 0 : (double)w.Weights.GetValueOrDefault(species, w.DefaultWeight) / total;
        }).Key;
}
