namespace Resanagia;

internal static class Nutrition
{
    static readonly Nutrient[] berries = [new(Stat.魅力, 5), new(Stat.魔力, 4)];
    static readonly Nutrient[] fruit = [new(Stat.知力, 3)];
    static readonly Nutrient[] grass = [new(Stat.耐久, 2)];

    internal static Nutrient[] Of(Item food)
    {
        if (food.Serving?.Nutrition is { } xp)
            return xp.Select((value, index) => new Nutrient((Stat)index, value)).Where(n => n.Xp > 0).ToArray();
        return ItemDefinitions.All.TryGetValue(food.BaseId, out var def) ? def.Nutrients : [];
    }

    // One portion can restore at most 100 hunger. Eating with little room
    // left gives only the corresponding fraction of each nutrient.
    static int Earned(Nutrient nutrient, int room, int power)
    {
        int portion = Math.Clamp(power, 1, 100);
        return nutrient.Xp * Math.Clamp(room, 0, portion) / portion;
    }

    static string Amounts(Nutrient[] nutrients, int room, int power)
    {
        var values = nutrients.Select(n => (n.Stat, Xp: Earned(n, room, power))).Where(n => n.Xp > 0);
        return string.Join("、", values.Select(n => $"{n.Stat} +{n.Xp}"));
    }

    public static string Describe(Item food)
    {
        var nutrients = Of(food);
        string description = $"満腹度を {Math.Min(100, food.Power)} 回復。贈り物や餌にもなる。";
        if (Cooking.Food(food) is { } f)
            description = Cooking.Warning(f) + "\n" + description;
        if (nutrients.Length == 0) return description;
        return description + "\n栄養（1 食分の経験値）  " + Amounts(nutrients, 100, food.Power);
    }

    public static string Preview(Actor eater, Item food)
    {
        if (food.Kind != Kind.Food || !food.Identified || Markets.Unpaid(food)) return "";
        int room = 100 - eater.Hunger;
        if (room <= 0) return "\n満腹のため、今は食べられない。";
        if (room >= Math.Min(100, food.Power)) return "";
        string amounts = Amounts(Of(food), room, food.Power);
        return $"\n今食べると  満腹度 +{room}  " + (amounts == "" ? "経験値なし" : amounts);
    }

    static void Consume(Game g, Actor eater, Nutrient[] nutrients, int power, bool fill, string name)
    {
        int room = 100 - eater.Hunger;
        if (room <= 0) return;
        int restored = fill ? room : Math.Min(room, power);
        eater.Hunger += restored;
        if (eater == g.Player)
        {
            string amounts = Amounts(nutrients, room, power);
            g.Log($"{name}を食べた。満腹度 +{restored}" + (amounts == "" ? "" : $"　経験値  {amounts}"));
        }
        foreach (var nutrient in nutrients)
        {
            int xp = Earned(nutrient, room, power);
            if (xp > 0) Stats.Gain(g, eater, nutrient.Stat, xp);
        }
    }

    public static void Eat(Game g, Actor eater, Item food, bool fill = false, Actor? source = null)
    {
        if (food.Kind != Kind.Food || eater.Hunger >= 100) return;
        Consume(g, eater, Of(food), food.Power, fill, food.Name);
        var portion = Cooking.Food(food);
        Cooking.Penalty(g, eater, portion, source);
        if (portion?.Doses != null)
            foreach (var dose in portion.Doses)
                Flora.Apply(g, eater, dose.Effect, dose.Power, source, seed: dose.Seed);
        if (portion is { Raw: true } && food.PlantId.Length != 0 && g.Plants.Find(p => p.Id == food.PlantId) is { } plant)
            foreach (var dose in plant.Reactions)
                if (dose is { Method: Delivery.分泌液, When: Trigger.体内 })
                    Exposure.Apply(g, eater, dose, Encounter.Swallow, source: source);
    }

    public static void Forage(Game g, Actor eater, Terrain terrain, int amount)
    {
        var nutrients = terrain switch { Terrain.Berry => berries, Terrain.Tree => fruit, _ => grass };
        Consume(g, eater, nutrients, amount, false, "野の恵み");
        if (terrain is Terrain.Berry or Terrain.Tree && Cooking.Variety(g, "木の実", eater.X, eater.Y, eater.Z) is { } nut)
            Cooking.Penalty(g, eater, new("木の実", nut.Name, true, false, nut.Poison));
    }

    public static void Hunt(Game g, Actor eater, Actor? prey = null)
    {
        var meat = ItemDefinitions.All["meat"];
        Consume(g, eater, meat.Nutrients, meat.Power, true, meat.Name);
        if (prey != null && g.WildFoods.Find(f => f.Name == prey.Species) is { Poison: > 0 } species)
            Cooking.Penalty(g, eater, new(species.Type, species.Name, true, false, species.Poison));
    }
}
