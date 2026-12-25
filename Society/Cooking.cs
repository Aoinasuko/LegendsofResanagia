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
        string risk = f.Raw ? "　生食注意" : "";
        if (f.Human) risk += "　人肉・加熱後も食中毒";
        if (f.Poison > 0) risk += $"　有毒 +{f.Poison}";
        if (f.Detox) risk += "（加熱で無毒）";
        if (f.Doses != null) risk += "\n食べたとき    " + string.Join("、", f.Doses.Select(d => Flora.Amount(d.Effect, d.Power)));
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
        if (eater == g.Player) g.Log($"食中毒になった。毒 +{dose}。解毒薬で抑えられる。");
    }

    static bool Owned(Item item) => item.Identified && !Markets.Unpaid(item) && item.Rarity != Rarity.Unique;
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
        if (victim.Erased || victim.UnderKnife || !HasFlesh(victim)) return null;
        var serving = Carcass(g, victim);
        string name = (victim.Name == "" ? serving.Source : victim.DisplayName(g)) + "の死体";
        return new()
        {
            Id = g.Id(),
            BaseId = Prefix + "corpse-" + serving.Source,
            Kind = Kind.Corpse,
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

    static string CutName(Portion f) => f.Human ? $"人肉（{f.Source}）" :
        f.Source + (f.Type == "魚" ? "の切り身" : "の獣肉");

    internal static string KnifeYield(Game g, Actor target)
    {
        var flesh = Carcass(g, target);
        return $"{CutName(flesh)} 1 点、内臓 {AnatomyRules.Harvest(target).Count()} 点。" +
            (flesh.Human ? "\n人肉は加熱しても食中毒を起こす。" : "");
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
        if (!Bodies(g).Contains(body) || body.Serving is not { } f) return Fail(g, "足元か荷物に解体できる死体がない。");
        var cut = Cut(g, f);
        cut.Stolen = body.Stolen;
        if (!Society.CanCarry(g.Player, [cut], [body])) return Fail(g, Inventory.Full);
        g.Ground.Remove(body);
        g.Player.Bag.Remove(body);
        g.Player.Bag.Add(cut);
        g.Log($"{body.Name}を解体した。{cut.Name}  {Warning(f)}");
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
                    case Terrain.Sea or Terrain.Water or Terrain.Oasis:
                        if (Variety(g, "魚", x, y, p.Z) is { } fish) yield return new(x, y, p.Z, "fish", fish);
                        break;
                }
            }
    }

    public static bool Gather(Game g, Harvest h)
    {
        if (!Nearby(g).Contains(h)) return Fail(g, "今は採れない。");
        var item = Create(g, h.Id, h.Variety);
        if (!Society.CanCarry(g.Player, [item])) return Fail(g, Inventory.Full);
        g.Player.Bag.Add(item);
        g.Regrows[Game.Index(h.X, h.Y, h.Z)] = g.Turn + 288;
        Talents.Train(g, g.Player, Talent.採食);
        g.Log($"{item.Name}を手に入れた。{Warning(item.Serving)}");
        return true;
    }

    public static bool Burning(Game g, int x, int y, int z) => g.Campfires.GetValueOrDefault(Game.Index(x, y, z)) > g.Turn;

    public static string Heat(Game g)
    {
        var p = g.Player;
        for (int y = p.Y - 1; y <= p.Y + 1; ++y)
            for (int x = p.X - 1; x <= p.X + 1; ++x)
                if (g.Inside(x, y) && Burning(g, x, y, p.Z))
                    return $"焚火（残り {g.Campfires[Game.Index(x, y, p.Z)] - g.Turn} ターン）";
        var pot = p.Bag.Find(i => i.BaseId == Prefix + "pot" && i.Kind == Kind.Tool && Owned(i) && i.Durability > 0);
        return pot?.Name ?? "";
    }

    public static bool Light(Game g)
    {
        Actor p = g.Player;
        var tile = g.At(p.X, p.Y, p.Z);
        if (!tile.Walkable || tile.Terrain is Terrain.Sea or Terrain.Water or Terrain.Oasis or Terrain.Lava || tile.ShelfId != 0)
            return Fail(g, "乾いた足場で火をおこそう。");
        if (Burning(g, p.X, p.Y, p.Z)) return Fail(g, "すでに燃えている。");
        if (p.Bag.Find(i => i.Kind == Kind.Torch && Owned(i)) is not { } torch) return Fail(g, "焚火をおこすには松明が 1 本必要だ。");
        p.Bag.Remove(torch);
        g.Campfires[Game.Index(p.X, p.Y, p.Z)] = g.Turn + BurnTime;
        g.Log($"焚火をおこした。{BurnTime} ターン、隣接する場所でも調理できる。");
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
        if (Heat(g) == "") return Fail(g, "焚火のそばか、旅鍋を持って調理しよう。");
        if (!Ingredient(a) || !p.Bag.Contains(a)) return Fail(g, "調理できる手持ちの食材を選ぼう。");
        List<Item> parts = [a];
        RegionalRecipe? chosen = null;
        if (b != null || spice != null || recipe != null)
        {
            if (b == null || b == a || !p.Bag.Contains(b) || !Ingredient(b) ||
                spice == null || !p.Bag.Contains(spice) || !Spice(spice)) return Fail(g, "食材 2 点と調味料が必要だ。");
            chosen = Match(g, a, b, spice);
            if (chosen == null) return Fail(g, "この取り合わせではうまくいかない。材料は取っておいた。");
            if (recipe != null && (!p.KnownRecipes.Contains(recipe.Id) || recipe != chosen)) return Fail(g, "覚えている製法と材料が合わない。");
            parts.Add(b);
        }

        var meal = Preview(g, parts, spice, chosen);
        if (spice != null) parts.Add(spice);
        if (!Society.CanCarry(p, [meal], parts)) return Fail(g, Inventory.Full);
        foreach (var part in parts) p.Bag.Remove(part);
        meal.Id = g.Id();
        p.Bag.Add(meal);
        if (chosen != null && p.KnownRecipes.Add(chosen.Id)) g.Log($"試作に成功。「{meal.Name}」の作り方を覚えた。");
        g.Log($"{meal.Name}を作った。栄養 +{Bonus(p, chosen)}％。{Warning(meal.Serving)}");
        Talents.Train(g, p, Talent.料理);
        return true;
    }

    internal static Item Preview(Game g, List<Item> parts, Item? spice, RegionalRecipe? chosen)
    {
        int bonus = Bonus(g.Player, chosen);
        var values = Values(parts.SelectMany(Nutrition.Of).GroupBy(n => n.Stat)
            .Select(ns => new Nutrient(ns.Key, Math.Min(100, ns.Sum(n => n.Xp) * (100 + bonus) / 100))));
        string name = chosen == null ? parts[0].Name + "の直火焼き" : dishes[chosen.Id].Name;
        var cuts = parts.Select(i => Food(i)!).ToList();
        string source = string.Join("・", parts.Select(i => i.Name).Order());
        // Heat destroys only the unstable toxins in a mixed meal.
        int toxins = cuts.Sum(f => f.Detox ? 0 : f.Poison);
        var doses = cuts.SelectMany(f => f.Doses ?? []).ToArray();
        return new()
        {
            BaseId = Prefix + (chosen?.Id ?? "roast"),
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
