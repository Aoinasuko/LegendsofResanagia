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

    public static string Describe(Item food, bool includeDoses = true)
    {
        if (PlantKnowledge.Hidden(food)) return Loc.T("Flora.UnknownEffect") + "\n" + Loc.T("Flora.StudyFood");
        var nutrients = Of(food);
        string description = Loc.T("Text.Nutrition.Describe.01", Math.Min(100, food.Power));
        if (Cooking.Food(food) is { } f)
            description = Cooking.Warning(includeDoses ? f : f with { Doses = null }) + "\n" + description;
        if (nutrients.Length == 0) return description;
        return description + Loc.T("Text.Nutrition.Describe.02") + Amounts(nutrients, 100, food.Power);
    }

    public static string Preview(Actor eater, Item food)
    {
        if (food.Kind != Kind.Food || !food.Identified || Markets.Unpaid(food) || PlantKnowledge.Hidden(food)) return "";
        int room = 100 - eater.Hunger;
        if (room <= 0) return Loc.T("Text.Nutrition.Preview.01");
        if (room >= Math.Min(100, food.Power)) return "";
        string amounts = Amounts(Of(food), room, food.Power);
        return Loc.T("Text.Nutrition.Preview.02", room) + (amounts == "" ? Loc.T("Text.Nutrition.Preview.03") : amounts);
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
            g.Log(Loc.T("Log.Nutrition.Consume.01", name, restored) + (amounts == "" ? "" : Loc.T("Log.Nutrition.Consume.02", amounts)));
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
        if (eater == g.Player) PlantKnowledge.Learn(g, food, appraisal: false);
        Consume(g, eater, Of(food), food.Power, fill, food.Label);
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
        {
            if (eater == g.Player) PlantKnowledge.LearnNut(g, nut);
            Cooking.Penalty(g, eater, new("木の実", nut.Name, true, false, nut.Poison));
        }
    }

    public static void Hunt(Game g, Actor eater, Actor? prey = null)
    {
        var meat = ItemDefinitions.All["meat"];
        Consume(g, eater, meat.Nutrients, meat.Power, true, meat.Name);
        if (prey != null && g.WildFoods.Find(f => f.Name == prey.Species) is { Poison: > 0 } species)
            Cooking.Penalty(g, eater, new(species.Type, species.Name, true, false, species.Poison));
    }
}
