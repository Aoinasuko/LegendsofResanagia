using System.Xml.Linq;

namespace Resanagia;

public sealed record WildFood(string Type, string Name, int Poison);
public sealed record RegionalRecipe(string Id, int SiteId, int Year, string Place, int Bonus);
public partial class Game
{
    public List<WildFood> WildFoods = [];
    public List<RegionalRecipe> Recipes = [];
    public Dictionary<long, long> Campfires = [];
}

public partial class Actor
{
    public HashSet<string> KnownRecipes = [];
}

// A prepared meal keeps its own nutritional values and risks even if another
// generation improves the recipe. Corpses carry the same origin until cut up.
public sealed record PlantDose(Essence Effect, int Power, int Seed = 0);
public sealed record Portion(string Type, string Source, bool Raw, bool Human, int Poison, int[]? Nutrition = null,
    PlantDose[]? Doses = null, bool Detox = false);
public partial class Item
{
    public Portion? Serving;
}

internal sealed record Dish(string Id, string Name, string[] Types, string Spice, int Bonus,
    int Count, int RequiredLevel, Recipe_Behavior? Behavior);

internal static partial class Cooking
{
    sealed record Supply(string Type, string Name, MaterialDef Material, int Grams, int Price, int Power, bool Raw, Nutrient[] Nutrition);
    static readonly Dictionary<string, Supply> supplies = [];
    static readonly Dictionary<string, Portion> foods = [];
    static readonly Dictionary<string, string[]> wild = [];
    internal static bool IsFish(string name) => wild["魚"].Contains(name);
    static readonly HashSet<string> inedible = [];
    static int corpsePrice, bossCorpseMultiplier, bossCorpsePerLevel;
    static readonly Dictionary<string, Dish> dishes = [];

    public const string Prefix = "kitchen-";
    public static void Load()
    {
        XElement root = XmlData.Root("Cooking.xml", "Cooking");
        root.Only("corpsePrice", "bossCorpseMultiplier", "bossCorpsePerLevel",
            "corpseHours", "fleshHours", "harvestHours", "materialHours", "decayHours");
        Freshness.Load(root);
        corpsePrice = root.IntOr("corpsePrice", 2, 2, 999);
        bossCorpseMultiplier = root.IntOr("bossCorpseMultiplier", 3, 1, 100);
        bossCorpsePerLevel = root.IntOr("bossCorpsePerLevel", 10, 1, 999);
        supplies.Clear(); foods.Clear(); wild.Clear(); inedible.Clear(); dishes.Clear();
        string[] types = ["肉", "魚", "パン", "野菜", "木の実", "卵"];
        string[] Words(XElement e, string key) => e.Required(key).Split(' ', StringSplitOptions.RemoveEmptyEntries);
        foreach (var e in root.Elements())
        {
            if (e.HasElements) throw e.Error("子要素は指定できません。");
            switch (e.Name.LocalName)
            {
                case "Food":
                    e.Only("base", "type", "raw");
                    string key = e.Required("base");
                    if (!ItemDefinitions.All.TryGetValue(key, out var def) || def.Kind != Kind.Food ||
                        !types.Contains(e.Required("type")) ||
                        !foods.TryAdd(key, new(e.Required("type"), def.Name, e.Flag("raw"), false, 0)))
                        throw e.Error($"食材 {key} の参照先・種類・重複を確認してください。");
                    break;
                case "Supply":
                    e.Only("id", "type", "name", "material", "weight", "price", "power", "nutrition", "raw");
                    string type = e.Required("type");
                    bool edible = types.Contains(type);
                    var nutrients = ItemDefinitions.ReadNutrients(e);
                    if (!edible && type is not ("調味料" or "調理器具") || edible != (nutrients.Length > 0) ||
                        !MaterialDefinitions.All.TryGetValue(e.Required("material"), out var material))
                        throw e.Error("品目の種類・材質・栄養を確認してください。");
                    if (!supplies.TryAdd(e.Required("id"), new(type, e.Required("name"), material, e.Number("weight", 1, 50000),
                        e.Number("price", 1, 999), edible ? e.Number("power", 1, 100) : 0, e.Flag("raw"), nutrients)))
                        throw e.Error("品目が重複しています。");
                    break;
                case "Wild":
                    e.Only("type", "names");
                    var names = Words(e, "names");
                    if (names.Distinct().Count() < 6 || !wild.TryAdd(e.Required("type"), names.Distinct().ToArray()))
                        throw e.Error("種類ごとに 6 品種以上が必要です。");
                    break;
                case "Inedible":
                    e.Only("names");
                    inedible.UnionWith(Words(e, "names"));
                    break;
                case "Recipe":
                    e.Only("id", "name", "types", "spice", "bonus", "minLevel", "count", "class");
                    string id = e.Required("id");
                    Dish dish = new(id, Loc.Xml("Cooking", id, "name", e.Required("name")), Words(e, "types"), e.Required("spice"), e.Number("bonus", 25, 80),
                        e.IntOr("count", 1, 1, 10), e.IntOr("minLevel", 1, 1, 99), ModHooks.Bind<Recipe_Behavior>(e));
                    if (dish.Types.Length != 2 || !dish.Types.All(types.Contains) ||
                        dishes.Values.Any(d => d.Spice == dish.Spice && d.Types.Order().SequenceEqual(dish.Types.Order())) ||
                        !dishes.TryAdd(dish.Id, dish))
                        throw e.Error("食材 2 点を指定し、料理名の ID や組み合わせの重複を避けてください。");
                    break;
                default: throw e.Error("未定義の料理要素です。");
            }
        }
        if (!ItemDefinitions.All.TryGetValue(KnifeId, out var knife) || knife.Kind != Kind.Tool ||
            supplies.GetValueOrDefault("organ") is not { Type: "肉", Raw: true, Price: >= 4 })
            throw root.Error("Items.xml にと殺用ナイフ、Cooking.xml に価格 4 G 以上の生の内臓が必要です。");
        if (foods.GetValueOrDefault("meat")?.Type != "肉" || foods.GetValueOrDefault("bread")?.Type != "パン" ||
            supplies.GetValueOrDefault("greens")?.Type != "野菜" || supplies.GetValueOrDefault("pot")?.Type != "調理器具" ||
            supplies.GetValueOrDefault("fish")?.Type != "魚" || supplies.GetValueOrDefault("nut")?.Type != "木の実" ||
            !wild.ContainsKey("魚") || !wild.ContainsKey("木の実") || dishes.Count == 0 ||
            dishes.Values.Any(d => supplies.GetValueOrDefault(d.Spice)?.Type != "調味料"))
            throw root.Error("必須食材、旅鍋、品種、製法と調味料の定義を確認してください。");
    }

    // Pick the varieties once per world, independently of the combat RNG.
    public static void Generate(Game g)
    {
        var rng = new Random(unchecked(g.Seed * 7559 + 2003));
        var animals = CreatureDefinitions.Wildlife.SelectMany(row => row).Select(c => c.Name).Except(inedible).ToHashSet();
        void Choose(string type, IEnumerable<string> source, int count)
        {
            // Keep existing ocean fish classified as fish when butchered.
            string[] names = source.OrderByDescending(animals.Contains).ThenBy(_ => rng.Next()).Take(count).ToArray();
            rng.Shuffle(names);
            for (int i = 0; i < names.Length; i++)
                g.WildFoods.Add(new(type, names[i], i % 4 == 0 ? rng.Next(4, 8) : 0));
        }
        Choose("魚", wild["魚"], Math.Max(6, wild["魚"].Count(animals.Contains)));
        Choose("木の実", wild["木の実"], 6);
        Choose("肉", animals.Except(g.WildFoods.Select(f => f.Name)), animals.Count);

        // Reconstruct the regional dishes from settlements that actually
        // existed during the initial chronicle, never before their founding.
        var towns = g.Sites.Where(s => s.IsTown && s.Founded <= g.Year).OrderBy(s => s.Founded).ToArray();
        if (towns.Length == 0) return;
        int index = 0;
        foreach (var d in dishes.Values.OrderBy(_ => rng.Next()))
        {
            var origin = index++ == 0 ? towns[0] : towns[rng.Next(towns.Length)];
            int year = rng.Next(Math.Max(1, origin.Founded), Math.Max(1, g.Year - 1) + 1);
            Record(g, origin, d, year, d.Bonus + rng.Next(6));
        }
        for (int year = 25; year < Math.Min(g.Year, g.HistoryYears + 1); year += 25)
            Improve(g, year);
        g.Recipes = g.Recipes.OrderBy(r => r.Year).ToList();
        g.History = g.History.OrderBy(c => c.Year).ToList();
    }

    static void Record(Game g, Site origin, Dish d, int year, int bonus)
    {
        bool improved = g.Recipes.Any(r => r.Id == d.Id);
        g.Recipes.Add(new(d.Id, origin.Id, year, origin.Name, bonus));
        string action = improved ? "Improve" : "Recipe";
        g.History.Add(new(year, HistoryStories.Compose(g, year, action, origin.Name, d.Name, Ingredients(d), bonus.ToString()), origin.Id));
    }

    public static void Year(Game g)
    {
        if (g.Year % 5 == 0) Improve(g, g.Year);
    }

    static void Improve(Game g, int year)
    {
        var rng = new Random(unchecked(g.Seed * 593 + year));
        var sites = g.Sites.Where(s => s.IsTown && s.Founded <= year).ToArray();
        var current = Current(g).Where(r => r.Year < year && r.Bonus < 100).ToArray();
        if (sites.Length == 0 || current.Length == 0) return;
        var r = current[rng.Next(current.Length)];
        Record(g, sites[rng.Next(sites.Length)], dishes[r.Id], year, Math.Min(100, r.Bonus + 5));
    }

    internal static IEnumerable<RegionalRecipe> Current(Game g) => g.Recipes.GroupBy(r => r.Id).Select(group => group.Last());
    public static Dish Definition(RegionalRecipe r) => dishes[r.Id];
    public static string Ingredients(Dish d) => string.Join(" ＋ ", d.Types.Append(supplies[d.Spice].Name));

    public static IEnumerable<RegionalRecipe> Lessons(Game g, Actor teacher)
    {
        if (teacher.Hostile || !teacher.Alive || teacher.Sleep > 0 || teacher.Unconscious || teacher.Detained || Family.Child(teacher) ||
            teacher.Role is not (Role.Resident or Role.Merchant or Role.Recruit)) yield break;
        var current = Current(g).ToArray();
        if (current.Length == 0) yield break;
        // Local traditions survive improvements elsewhere. Travellers and
        // innkeepers also pass on a selection of recipes from other regions.
        var local = g.Recipes.Where(r => r.SiteId == teacher.SiteId).Select(r => r.Id).ToHashSet();
        int count = teacher.Facility == Facility.Tavern ? 4 : 1;
        for (int i = 0; i < count; i++) local.Add(current[(teacher.Id + i) % current.Length].Id);
        foreach (var recipe in current)
            if (local.Contains(recipe.Id) && !g.Player.KnownRecipes.Contains(recipe.Id)) yield return recipe;
    }

    public static bool Learn(Game g, Actor teacher, RegionalRecipe r)
    {
        if (teacher.Distance(g.Player) > 1 || !Lessons(g, teacher).Contains(r)) return false;
        g.Player.KnownRecipes.Add(r.Id);
        g.Log(Loc.T("Log.CookingData.Learn.01", teacher.DisplayName(g), dishes[r.Id].Name));
        return true;
    }

    static int[] Values(IEnumerable<Nutrient> nutrients)
    {
        int[] result = new int[Enum.GetValues<Stat>().Length];
        foreach (var n in nutrients) result[(int)n.Stat] = n.Xp;
        return result;
    }

    internal static Item Create(Game g, string id, WildFood? variety = null)
    {
        var d = supplies[id];
        var name = variety?.Name ?? d.Name;
        Kind kind = d.Type switch { "調理器具" => Kind.Tool, "調味料" => Kind.Ingredient, _ => Kind.Food };
        return new()
        {
            Id = g.Id(),
            Names = g.KnownItems,
            BaseId = Prefix + id + (variety == null ? "" : "-" + name),
            PlantIngredients = variety is { Type: "木の実" } ? [PlantKnowledge.NutId(variety)] : null,
            FloraWorld = variety is { Type: "木の実" } ? g : null,
            Kind = kind,
            Identified = true,
            Name = name,
            Appearance = name,
            Weight = Math.Max(1, d.Grams * d.Material.WeightPercent / 100),
            MaterialId = d.Material.Id,
            Material = d.Material.Name,
            Price = d.Price,
            Power = d.Power,
            Serving = kind == Kind.Food
                ? new(d.Type, name, d.Raw, false, variety?.Poison ?? 0, Values(d.Nutrition)) : null
        };
    }

    public static void Stock(Game g, Actor vendor)
    {
        if (vendor.Facility == Facility.Market) vendor.Bag.Add(ItemDefinitions.Supply(g, KnifeId));
        vendor.Bag.Add(Create(g, "pot"));
        foreach (var id in supplies.Where(s => s.Value.Type == "調味料").Select(s => s.Key))
            vendor.Bag.Add(Create(g, id));
        vendor.Bag.Add(Create(g, "greens"));
        if (g.WildFoods.FirstOrDefault(f => f.Type == "魚" && f.Poison == 0) is { } fish)
            vendor.Bag.Add(Create(g, "fish", fish));
    }
}
