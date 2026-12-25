namespace Resanagia;

internal static class CookingChecks
{
    static void Check(bool ok, string message)
    {
        if (!ok) throw new InvalidOperationException("料理 / " + message);
    }

    static Game Field(int seed = 7)
    {
        var g = new Game { Seed = seed, Year = 501 };
        g.Sites.Add(new Site { Id = g.Id(), Name = "白樺村", Kind = SiteKind.Village, Founded = 32 });
        var p = g.Player;
        p.Id = g.Id(); p.X = p.Y = 10; p.Species = "人間";
        for (int y = 9; y <= 11; ++y)
            for (int x = 9; x <= 11; ++x)
                g.Surface[Game.Index(x, y, 0)] = new Tile();
        Cooking.Generate(g);
        return g;
    }

    public static void Run()
    {
        var g = Field();
        var p = g.Player;
        Check(g.WildFoods.SequenceEqual(Field().WildFoods) && !g.WildFoods.SequenceEqual(Field(31).WildFoods), "世界に固有の食材");
        foreach (string type in new[] { "魚", "木の実", "肉" })
            Check(g.WildFoods.Any(f => f.Type == type && f.Poison > 0) && g.WildFoods.Any(f => f.Type == type && f.Poison == 0), type + "の毒性");
        Check(p.KnownRecipes.Count == 0 && g.Recipes.Count > 0 &&
            g.Recipes.All(r => r.Year >= 32 && r.Year <= 500 &&
                g.History.Any(h => h.Year == r.Year && h.SiteId == r.SiteId && h.Text.Contains(Cooking.Definition(r).Name))), "郷土料理の発祥");
        var before = g.Recipes.Count;
        g.Year = 505; Cooking.Year(g);
        Check(g.Recipes.Count == before + 1 &&
            g.Recipes.Last(r => r.Year < 505 && r.Id == g.Recipes[^1].Id).Bonus < g.Recipes[^1].Bonus, "後世の製法改良");

        var teacher = new Actor { Role = Role.Merchant, X = p.X + 1, Y = p.Y, Id = g.Id(), SiteId = g.Sites[0].Id };
        Cooking.Stock(g, teacher);
        Check(teacher.Bag.Any(i => i.Kind == Kind.Tool) && teacher.Bag.Any(Cooking.Spice), "調理器具と調味料の流通");
        g.At(9, 10).Terrain = Terrain.Grass;
        g.At(9, 11).Terrain = Terrain.Berry;
        g.At(11, 11).Terrain = Terrain.Sea;
        foreach (var h in Cooking.Nearby(g).ToList())
            Check(Cooking.Gather(g, h) && !Cooking.Gather(g, h), "採取と再生待ち");
        Check(p.Bag.Count == 2 && p.Bag.All(Cooking.Ingredient) && p.Bag.All(i => Cooking.Food(i)?.Type != "魚"),
            "素手の採取では魚を釣れない");
        var greens = p.Bag.Single(i => Cooking.Food(i)?.Type == "野菜");
        Check(!Cooking.Cook(g, greens) && p.Bag.Contains(greens), "熱源の確認");
        p.Bag.Add(ItemDefinitions.Supply(g, "torch"));
        Check(Cooking.Light(g) && Cooking.Burning(g, p.X, p.Y, 0) && !Cooking.Burning(g, p.X, p.Y, -1), "焚火の高さ");
        p.X++;
        greens.ShopId = teacher.Id;
        Check(!Cooking.Cook(g, greens) && p.Bag.Contains(greens), "未払い食材の保護");
        greens.ShopId = 0;
        int bonus = Cooking.Bonus(p, null);
        Check(Cooking.Cook(g, greens) && !Cooking.Cook(g, p.Bag.Last()) &&
            Nutrition.Of(p.Bag.Last()).Single(n => n.Stat == Stat.耐久).Xp == 8 * (100 + bonus) / 100 &&
            SkillDefinitions.Action(Talent.料理).Practiced(p), "直火焼きの栄養と成長・再加熱不可");
        g.Turn += Cooking.BurnTime;
        Check(Cooking.Heat(g) == "", "燃え尽きた焚火");

        p.Bag.Clear();
        var pot = Cooking.Create(g, "pot");
        var salt = Cooking.Create(g, "salt");
        var meat = ItemDefinitions.Supply(g, "meat");
        var root = Cooking.Create(g, "greens");
        p.Bag.AddRange([pot, salt, meat, root]);
        var recipe = Cooking.Match(g, meat, root, salt)!;
        Check(!Cooking.Cook(g, meat, root, salt, recipe) && !Cooking.Cook(g, meat, meat, salt) && p.Bag.Count == 4,
            "未習得の料理と重複指定の保護");
        Check(Cooking.Learn(g, teacher, recipe) && !Cooking.Learn(g, teacher, recipe), "住民から伝授");
        Check(Cooking.Cook(g, root, meat, salt, recipe) && p.Bag.Count == 2 && p.Bag.Contains(pot), "習得済みの料理と調理器具");
        var meal = p.Bag.Last();
        int xp = Nutrition.Of(meal).Single(n => n.Stat == Stat.筋力).Xp;
        p.Hunger = 0;
        Check(Society.Use(g, meal) && p.Hunger == meat.Power + root.Power + 12 &&
            xp > 14 && Stats.Xp(p, Stat.筋力) == xp && p.Poison == 0, "調味料の栄養と空腹・生食の解消");
        var herb = Cooking.Create(g, "herb");
        root = Cooking.Create(g, "greens");
        meat = ItemDefinitions.Supply(g, "meat");
        meat.Stolen = true;
        p.Bag.AddRange([meat, herb, root]);
        Check(Cooking.Cook(g, meat, root, herb) && p.KnownRecipes.Count == 2 && p.Bag.Last().Stolen, "試作と盗品の継承");
        var dish = p.Bag.Last();
        g.Turn += 288;
        p.X--;
        Check(Cooking.Nearby(g).Count() == 2 && !Cooking.Burning(g, p.X, p.Y, 0), "再生と燃焼終了");
        p.Bag.Add(ItemDefinitions.Supply(g, "torch"));
        Check(Cooking.Light(g), "再点火");
        string path = Path.Combine(Path.GetTempPath(), $"resanagia-cooking-{Guid.NewGuid():N}.lor");
        try
        {
            var file = new Store(path);
            file.Save(g);
            var loaded = file.Load();
            Check(loaded.Player.KnownRecipes.SetEquals(p.KnownRecipes) && loaded.WildFoods.SequenceEqual(g.WildFoods) &&
                loaded.Recipes.SequenceEqual(g.Recipes) && Cooking.Burning(loaded, p.X, p.Y, 0) &&
                Nutrition.Of(loaded.Player.Bag.Single(i => i.Id == dish.Id)).SequenceEqual(Nutrition.Of(dish)), "現行保存形式での再開");
        }
        finally { File.Delete(path); File.Delete(path + ".tmp"); }
        Corpses();
        Capacity();
    }

    static void Corpses()
    {
        var g = Field();
        var p = g.Player;
        var victim = new Actor { Id = g.Id(), Name = "旅人", Species = "人間", Role = Role.Resident, X = p.X, Y = p.Y, Dead = true };
        Society.OnDeath(g, victim);
        var body = g.Ground.Single();
        Check(body.Kind == Kind.Corpse && Society.Pickup(g, body) && !Society.Use(g, body) &&
            Cooking.Butcher(g, body) && !Cooking.Butcher(g, body), "人の死体は拾って一度だけ解体できる");
        var flesh = p.Bag.Single();
        p.Bag.Add(Cooking.Create(g, "pot"));
        p.Hunger = 0;
        Check(Cooking.Cook(g, flesh) && Society.Use(g, p.Bag.Last()) && p.Poison == 2, "加熱しても人肉の食中毒");
        victim.Role = Role.Animal;
        var animal = g.WildFoods.First(f => f.Type == "肉" && f.Poison > 0);
        victim.Species = animal.Name; victim.Id = g.Id();
        Society.OnDeath(g, victim);
        Check(Cooking.Butcher(g, g.Ground.Single()) && Society.Use(g, p.Bag.Last()) && p.Poison == 3 + animal.Poison, "有毒な生肉");
        Check(Cooking.Corpse(g, new() { Role = Role.Monster, Species = "骸骨" }) == null, "肉のない生物");
        var hunter = new Actor { Role = Role.Animal, Hunger = 0 };
        Nutrition.Eat(g, hunter, ItemDefinitions.Supply(g, "meat"));
        Check(hunter.Poison == 0, "動物の生食");
        var fish = g.WildFoods.First(f => f.Type == "魚" && f.Poison > 0);
        var fillet = Cooking.Create(g, "fish", fish);
        p.Bag.Add(fillet);
        Check(Cooking.Cook(g, fillet) && p.Bag.Last().Serving?.Poison == (fish.Poison + 1) / 2, "加熱後の毒");
    }

    static void Capacity()
    {
        var g = Field();
        var p = g.Player;
        p.Bag.AddRange([Cooking.Create(g, "pot"), ItemDefinitions.Supply(g, "bread"), ItemDefinitions.Supply(g, "bread")]);
        for (int i = 0; i < Inventory.Limit - 2; i++) p.Bag.Add(new() { Kind = Kind.Weapon, Id = g.Id() });
        Check(!Cooking.Cook(g, p.Bag[1]) && p.Bag.Count == Inventory.Limit + 1, "荷物が満杯なら材料を消費しない");
    }
}

internal sealed partial class Adventure
{
    internal void CheckCooking(string folder, bool preview)
    {
        Key(Keys.Enter);
        long start = g.Turn;
        P.Bag.Add(Cooking.Create(g, "pot"));
        foreach (var r in Cooking.Current(g).Take(3)) P.KnownRecipes.Add(r.Id);
        Key(Keys.Shift | Keys.F);
        int entry = rows.FindIndex(row => row.Name.Contains("料理"));
        if (entry < 0) throw new InvalidOperationException("[Shift+F] に料理の項目がない。");
        Key(Keys.Home);
        for (int i = 0; i < entry; ++i) Key(Keys.Down);
        Key(Keys.Enter); Key(Keys.End);
        if (!title.Contains("食材と料理") || !rows[cursor].Text.Contains("栄養"))
            throw new InvalidOperationException("郷土料理の詳細がない。");
        var frame = new Grid();
        Draw(frame);
        if (preview)
        {
            using var display = new Display(10);
            display.Render(frame);
            display.Image.Save(Path.Combine(folder, "Cooking.png"), System.Drawing.Imaging.ImageFormat.Png);
        }
        Key(Keys.Escape); Key(Keys.Escape);
        if (page != Page.Play || g.Turn != start) throw new InvalidOperationException("料理の閲覧で時間が進んだ。");

        // Use the detached session to follow an actual trial and its
        // subsequent learned recipe with keyboard input alone.
        P.Bag.Clear(); P.KnownRecipes.Clear();
        P.Bag.Add(Cooking.Create(g, "pot"));
        for (int i = 0; i < 2; i++)
        {
            P.Bag.Add(ItemDefinitions.Supply(g, "meat"));
            P.Bag.Add(Cooking.Create(g, "greens"));
            P.Bag.Add(Cooking.Create(g, "salt"));
            Key(Keys.Shift | Keys.F); Key(Keys.Home);
            for (int n = 0; n < entry; ++n) Key(Keys.Down);
            Key(Keys.Enter);
            if (i == 0) Key(Keys.Down);
            else Key(Keys.End);
            Key(Keys.Enter); Key(Keys.Enter); Key(Keys.Enter);
            if (i == 1 && !rows[cursor].Text.Contains("できあがり")) throw new InvalidOperationException("料理の完成予想がない。");
            Key(Keys.Enter);
            if (page != Page.Play || P.KnownRecipes.Count != 1 || P.Bag.Count(it => it.Serving?.Type == "料理") != i + 1)
                throw new InvalidOperationException("料理の試作または習得後の調理に失敗。");
        }
    }
}
