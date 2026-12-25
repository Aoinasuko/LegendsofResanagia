namespace Resanagia;

internal static partial class Cooking
{
    public const int BurnTime = 72;
    public static Portion? Food(Item i) => i.Kind == Kind.Food ? i.Serving ?? foods.GetValueOrDefault(i.BaseId) : null;
    static bool People(Actor a) => a.Role is Role.Player or Role.Resident or Role.Guard or Role.Merchant or Role.Recruit or Role.Captive
        || a.Species == "妖精" || CreatureDefinitions.Playable.Any(p => p.Type.Name == CreatureDefinitions.RaceOf(a.Species));

    public static string Warning(Portion? f)
    {
        if (f == null) return "";
        string risk = f.Raw ? Loc.T("Text.Cooking.Warning.01") : "";
        if (f.Human) risk += Loc.T("Text.Cooking.Warning.02");
        if (f.Poison > 0) risk += Loc.T("Text.Cooking.Warning.03", f.Poison);
        if (f.Detox) risk += Loc.T("Text.Cooking.Warning.04");
        if (f.Doses != null) risk += Loc.T("Text.Cooking.Warning.05") + string.Join("、", f.Doses.Select(d => Flora.Amount(d.Effect, d.Power)));
        return $"【{f.Type}】{risk}";
    }

    public static void Penalty(Game g, Actor eater, Portion? f, Actor? source = null)
    {
        if (f == null) return;
        int dose = f.Poison;
        if (People(eater))
        {
            if (f.Raw) dose++;
            if (f.Human) dose += 2;
        }
        if (dose == 0) return;
        Sim.AddPoison(eater, dose, source);
        if (eater == g.Player) g.Log(Loc.T("Log.Cooking.Penalty.01", dose));
    }

    static bool Owned(Item item) => !item.Spoiled && item.Identified && !Markets.Unpaid(item) && item.Rarity != Rarity.Unique;
    public static bool Ingredient(Item item) => Owned(item) && Food(item) is { Type: not "料理" };
    public static bool Spice(Item item) => Owned(item) && item.Kind == Kind.Ingredient && item.BaseId.StartsWith(Prefix, StringComparison.Ordinal);
    static bool Fail(Game g, string reason) { g.Log(reason); return false; }

    public static bool HasFlesh(Actor actor) => !inedible.Contains(actor.Species);

    static Portion Carcass(Game g, Actor victim)
    {
        string source = victim.Species != "" ? victim.Species : victim.Name != "" ? victim.Name : "名もなき旅人";
        WildFood? species = g.WildFoods.Find(f => f.Name == source);
        string type = species?.Type == "魚" ? "魚" : "肉";
        return new(type, source, true, People(victim), species?.Poison ?? 0);
    }

    public static Item? Corpse(Game g, Actor victim)
    {
        if (victim.Erased || victim.UnderKnife) return null;
        bool flesh = HasFlesh(victim);
        if (!flesh && !victim.IsBoss) return null;
        var serving = flesh ? Carcass(g, victim) : null;
        string source = serving?.Source ?? victim.Species;
        string species = victim.Species.Length == 0 ? source : victim.SpeciesLabel;
        string title = victim.Name.Length == 0 ? species : victim.DisplayName(g);
        if (victim.IsBoss && title != species && !Perception.Hidden(g, victim))
            title = Loc.T("Corpse.Named", species, title);
        string name = Loc.T(flesh ? "Corpse.Body" : "Corpse.Remains", title);
        return new()
        {
            Id = g.Id(),
            BaseId = victim.IsBoss ? Prefix + "boss-corpse-" + victim.Id : Prefix + "corpse-" + source,
            Kind = Kind.Corpse,
            Level = victim.IsBoss ? victim.Level : 1,
            Price = victim.IsBoss ? corpsePrice * bossCorpseMultiplier + victim.Level * bossCorpsePerLevel : corpsePrice,
            Identified = true,
            Name = name,
            Appearance = name,
            MaterialId = "raw",
            Material = MaterialDefinitions.All["raw"].Name,
            Weight = victim.Role == Role.Animal ? 4500 : 22000,
            Serving = serving
        };
    }

    public static IEnumerable<Item> Bodies(Game g) =>
        g.Player.Bag.Concat(g.Ground.Where(i => g.Player.Distance(i.X, i.Y, i.Z) == 0))
            .Where(i => i.Kind == Kind.Corpse && i.Serving != null && Owned(i));

    static string CutName(Portion f) => f.Human ? Loc.T("Text.Cooking.CutName.01", f.Source) :
        f.Source + (f.Type == "魚" ? Loc.T("Text.Cooking.CutName.02") : Loc.T("Text.Cooking.CutName.03"));

    internal static string KnifeYield(Game g, Actor target)
    {
        var flesh = Carcass(g, target);
        return Loc.T("Text.Cooking.KnifeYield.01", CutName(flesh), AnatomyRules.Harvest(target).Count()) +
            (flesh.Human ? Loc.T("Text.Cooking.KnifeYield.02") : "");
    }

    static Item Cut(Game g, Portion f)
    {
        Item cut = f.Type == "魚" ? Create(g, "fish") : ItemDefinitions.Supply(g, "meat");
        cut.Name = cut.Appearance = CutName(f);
        cut.Serving = f with { Nutrition = Values(Nutrition.Of(cut)) };
        cut.BaseId = Prefix + "cut-" + f.Source;
        return cut;
    }

    public static bool Butcher(Game g, Item body)
    {
        if (!Bodies(g).Contains(body) || body.Serving is not { } f) return Fail(g, Loc.T("Log.Cooking.Butcher.01"));
        var cut = Cut(g, f);
        cut.Stolen = body.Stolen;
        Freshness.TransferAge(body, cut);
        if (!Society.CanCarry(g.Player, [cut], [body])) return Fail(g, Inventory.Full);
        g.Ground.Remove(body);
        g.Player.Bag.Remove(body);
        g.Player.Bag.Add(cut);
        g.Log(Loc.T("Log.Cooking.Butcher.02", body.Label, cut.Label, Warning(f)));
        return true;
    }

    internal static WildFood? Variety(Game g, string type, int x, int y, int z)
    {
        var pool = g.WildFoods.Where(f => f.Type == type).ToArray();
        if (pool.Length == 0) return null;
        var rng = new Random(unchecked(g.Seed * 37 + x * 113 + y * 307 + z * 541));
        return pool[rng.Next(pool.Length)];
    }

    public sealed record Harvest(int X, int Y, int Z, string Id, WildFood? Variety)
    {
        public string Name => Variety?.Name ?? supplies[Id].Name;
    }

    public static IEnumerable<Harvest> Nearby(Game g)
    {
        var p = g.Player;
        for (int y = p.Y - 1; y <= p.Y + 1; ++y)
            for (int x = p.X - 1; x <= p.X + 1; ++x)
            {
                if (!g.Inside(x, y, p.Z) || g.Regrows.GetValueOrDefault(Game.Index(x, y, p.Z)) > g.Turn) continue;
                if (Farming.At(g, x, y, p.Z) != null) continue;
                switch (g.At(x, y, p.Z).Terrain)
                {
                    case Terrain.Grass: yield return new(x, y, p.Z, "greens", null); break;
                    case Terrain.Tree or Terrain.Berry:
                        if (Variety(g, "木の実", x, y, p.Z) is { } nut) yield return new(x, y, p.Z, "nut", nut);
                        break;
                }
            }
    }

    public static bool Gather(Game g, Harvest h)
    {
        if (!Nearby(g).Contains(h)) return Fail(g, Loc.T("Log.Cooking.Gather.01"));
        var item = Create(g, h.Id, h.Variety);
        if (!Society.CanCarry(g.Player, [item])) return Fail(g, Inventory.Full);
        if (!Faiths.Gather(g)) return true;
        g.Player.Bag.Add(item);
        g.Regrows[Game.Index(h.X, h.Y, h.Z)] = g.Turn + Game.TurnsPerDay;
        Talents.Train(g, g.Player, Talent.採食);
        g.Log(Loc.T("Log.Cooking.Gather.02", item.Label, PlantKnowledge.Hidden(item) ? Loc.T("Flora.UnknownEffect") : Warning(item.Serving)));
        return true;
    }

    public static bool Burning(Game g, int x, int y, int z) => g.Campfires.GetValueOrDefault(Game.Index(x, y, z)) > g.Turn;

    internal static bool StartFire(Game g, int x, int y, int z, int duration)
    {
        // The rope burns away instead of supporting a floating campfire.
        if (g.At(x, y, z).Rope is { } rope)
        {
            Sim.FlameContact(g, x, y, z);
            if (rope.Hanging) return false;
        }
        g.Campfires[Game.Index(x, y, z)] = g.Turn + duration;
        return true;
    }

    public static string Heat(Game g)
    {
        var p = g.Player;
        for (int y = p.Y - 1; y <= p.Y + 1; ++y)
            for (int x = p.X - 1; x <= p.X + 1; ++x)
                if (g.Inside(x, y) && Burning(g, x, y, p.Z))
                    return Loc.T("Text.Cooking.Heat.01", g.Campfires[Game.Index(x, y, p.Z)] - g.Turn);
        var pot = p.Bag.Find(i => i.BaseId == Prefix + "pot" && i.Kind == Kind.Tool && Owned(i) && i.Durability > 0);
        return pot?.Name ?? "";
    }

    public static bool Light(Game g) => Light(g, 0);

    internal static bool Light(Game g, int tinderTurns)
    {
        Actor p = g.Player;
        var tile = g.At(p.X, p.Y, p.Z);
        if (!tile.Walkable || tile.Terrain is Terrain.Sea or Terrain.Water or Terrain.Oasis or Terrain.Lava || tile.ShelfId != 0)
            return Fail(g, Loc.T("Log.Cooking.Light.01"));
        if (Burning(g, p.X, p.Y, p.Z)) return Fail(g, Loc.T("Log.Cooking.Light.02"));
        if (tinderTurns == 0)
        {
            if (p.Bag.Find(i => i.Kind == Kind.Torch && Owned(i)) is not { } torch) return Fail(g, Loc.T("Log.Cooking.Light.03"));
            p.Bag.Remove(torch);
        }
        int duration = tinderTurns > 0 ? tinderTurns : BurnTime;
        if (StartFire(g, p.X, p.Y, p.Z, duration))
            g.Log(Loc.T("Log.Cooking.Light.04", duration));
        return true;
    }

    public static int Bonus(Actor p, RegionalRecipe? recipe) => (recipe?.Bonus ?? 20) + Talents.Level(p, Talent.料理) - 1;

    public static RegionalRecipe? Match(Game g, Item a, Item b, Item spice) =>
        Current(g).FirstOrDefault(r =>
        {
            var d = dishes[r.Id];
            string? first = Food(a)?.Type, second = Food(b)?.Type;
            return spice.BaseId == Prefix + d.Spice &&
                (d.Types[0] == first && d.Types[1] == second || d.Types[1] == first && d.Types[0] == second);
        });

    // One ingredient roasts by itself. Trial and learned cooking use the
    // exact same ingredients and math. Only a successful trial grants knowledge.
    public static bool Cook(Game g, Item a, Item? b = null, Item? spice = null, RegionalRecipe? recipe = null)
    {
        Actor p = g.Player;
        if (Heat(g) == "") return Fail(g, Loc.T("Log.Cooking.Cook.01"));
        if (!Ingredient(a) || !p.Bag.Contains(a)) return Fail(g, Loc.T("Log.Cooking.Cook.02"));
        List<Item> parts = [a];
        RegionalRecipe? chosen = null;
        if (b != null || spice != null || recipe != null)
        {
            if (b == null || b == a || !p.Bag.Contains(b) || !Ingredient(b) ||
                spice == null || !p.Bag.Contains(spice) || !Spice(spice)) return Fail(g, Loc.T("Log.Cooking.Cook.03"));
            chosen = Match(g, a, b, spice);
            if (chosen == null) return Fail(g, Loc.T("Log.Cooking.Cook.04"));
            if (recipe != null && (!p.KnownRecipes.Contains(recipe.Id) || recipe != chosen)) return Fail(g, Loc.T("Log.Cooking.Cook.05"));
            parts.Add(b);
        }

        var dish = chosen == null ? null : Definition(chosen);
        if (dish != null && Talents.Level(p, Talent.料理) < dish.RequiredLevel)
            return Fail(g, Loc.T("Extension.NeedSkill", Talent.料理, dish.RequiredLevel));
        var meals = Enumerable.Range(0, dish?.Count ?? 1).Select(_ => Preview(g, parts, spice, chosen)).ToArray();
        var meal = meals[0];
        if (spice != null) parts.Add(spice);
        if (!Society.CanCarry(p, meals, parts)) return Fail(g, Inventory.Full);
        foreach (var part in parts) p.Bag.Remove(part);
        foreach (var finished in meals) finished.Id = g.Id();
        p.Bag.AddRange(meals);
        if (dish?.Behavior is { } hook) WorldMod.Notify(g, hook, () => hook.OnProduced(g, p, parts, meals));
        if (chosen != null && p.KnownRecipes.Add(chosen.Id)) g.Log(Loc.T("Log.Cooking.Cook.06", meal.Label));
        g.Log(Loc.T("Log.Cooking.Cook.07", meal.Label + (meals.Length > 1 ? $" × {meals.Length}" : ""), Bonus(p, chosen),
            PlantKnowledge.Hidden(meal) ? Loc.T("Flora.UnknownEffect") : Warning(meal.Serving)));
        Talents.Train(g, p, Talent.料理);
        return true;
    }

    internal static Item Preview(Game g, List<Item> parts, Item? spice, RegionalRecipe? chosen)
    {
        int bonus = Bonus(g.Player, chosen);
        var values = Values(parts.SelectMany(Nutrition.Of).GroupBy(n => n.Stat)
            .Select(ns => new Nutrient(ns.Key, Math.Min(100, ns.Sum(n => n.Xp) * (100 + bonus) / 100))));
        string name = chosen == null ? parts[0].Name + Loc.T("Text.Cooking.Preview.01") : dishes[chosen.Id].Name;
        var cuts = parts.Select(i => Food(i)!).ToList();
        string source = string.Join("・", parts.Select(i => i.Name).Order());
        // Heat destroys only the unstable toxins in a mixed meal.
        int toxins = cuts.Sum(f => f.Detox ? 0 : f.Poison);
        var doses = cuts.SelectMany(f => f.Doses ?? []).ToArray();
        var plants = parts.SelectMany(PlantKnowledge.Species).Distinct().ToArray();
        return new()
        {
            BaseId = Prefix + (chosen?.Id ?? "roast"),
            PlantIngredients = plants.Length > 0 ? plants : null,
            FloraWorld = plants.Length > 0 ? g : null,
            Kind = Kind.Food,
            Identified = true,
            Name = name,
            Appearance = name,
            Recipe = $"{source}  栄養 +{bonus}％",
            Year = g.Year,
            Weight = parts.Sum(i => i.Weight),
            MaterialId = "raw",
            Material = MaterialDefinitions.All["raw"].Name,
            Power = Math.Min(100, parts.Sum(i => i.Power) + (chosen == null ? 6 : 12)),
            Price = parts.Sum(i => i.Price) + 1,
            Stolen = parts.Any(i => i.Stolen) || spice?.Stolen == true,
            Serving = new("料理", source, false, cuts.Any(f => f.Human), (toxins + 1) / 2, values, doses.Length == 0 ? null : doses)
        };
    }
}
