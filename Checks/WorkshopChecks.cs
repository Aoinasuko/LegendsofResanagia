namespace Resanagia;

internal static class WorkshopChecks
{
    public static void Check(bool ok, string reason)
    {
        if (!ok) throw new InvalidOperationException("製作 / " + reason);
    }

    public static void Run()
    {
        var g = new Game { Seed = 4321 };
        WorldGen.Generate(g);
        Society.Generate(g);
        var p = g.Player;
        p.Name = "ティア"; p.Gold = 5000; p.Id = g.Id();
        Actor Counter(Facility shop)
        {
            var a = g.Actors.First(a => a.SiteId == g.Sites[0].Id && a.Facility == shop && Markets.Fixed(a));
            var s = a.Shop!;
            (p.X, p.Y, p.Z) = (s.X, s.Y, s.Z);
            return a;
        }
        void Pick(Actor vendor, string id, int count)
        {
            var items = Markets.Stock(g, vendor).Where(i => i.BaseId == "stock-" + id).Take(count).ToArray();
            Check(items.Length == count && items.All(i => Society.Pickup(g, i)), id + "の入荷と購入");
        }
        var smith = Counter(Facility.Smith);
        var sword = Smithing.Patterns(g, Kind.Weapon).Single(i => i.BaseId == "sword");
        var iron = MaterialDefinitions.All["iron"];
        var invalid = MaterialDefinitions.All["cotton"];
        Pick(smith, "iron", 3);
        Check(!Smithing.Forge(g, sword, iron) && Smithing.Learn(g, smith, "sword") &&
            !Smithing.Learn(g, smith, "sword"), "未習得・伝授・二重学習禁止");
        Check(!Smithing.Forge(g, sword, iron) && Society.Pay(g, smith) && !Smithing.Forge(g, sword, invalid), "未払い・材質不一致");
        int id = g.NextId;
        uint state = g.State;
        p.Z = 7;
        var station = Workshop.Benches["anvil"].Create(g);
        (station.X, station.Y, station.Z) = (p.X + 1, p.Y, p.Z + 1);
        g.Ground.Add(station);
        Check(!Smithing.Forge(g, sword, iron) && p.Bag.Count == 3 && state == g.State && id + 1 == g.NextId &&
            !SkillDefinitions.Action(Talent.武器鍛冶).Practiced(p), "階違いの作業台・失敗時の消費");
        station.Z--;
        Check(Smithing.Forge(g, sword, iron) && p.Bag.Count == 1, "携帯金床で製造");
        var blade = p.Bag.Single();
        Check(blade.Level is >= 1 and <= 6 && blade.Affixes.Length >= 2 && blade.Recipe.Contains(sword.Name) &&
            SkillDefinitions.Action(Talent.武器鍛冶).Practiced(p) && !SkillDefinitions.Action(Talent.防具鍛冶).Practiced(p),
            "鍛冶の成長・伝承");
        var rarity = blade.Rarity;
        blade.Rarity = Rarity.Unique;
        Check(!Smithing.Salvage(g, blade), "唯一品保護");
        blade.Rarity = rarity;
        Check(Smithing.Salvage(g, blade) && !Smithing.Salvage(g, blade) && p.Bag.Count == 2 &&
            !Smithing.Forge(g, sword, iron), "解体で複製不可・材料不足");
        Counter(Facility.Smith);
        g.Day += smith.Shop!.NextDelivery - Markets.Date(g);
        Markets.Day(g);
        Pick(smith, "iron", 2);
        var armor = Smithing.Patterns(g, Kind.Armor).Single(i => i.BaseId == "armor");
        p.ActionUses["防具鍛冶"] = 98 * SkillDefinitions.Action(Talent.防具鍛冶).PointsPerLevel;
        Check(Society.Pay(g, smith) && Smithing.Learn(g, smith, "armor") && Smithing.Forge(g, armor, iron) &&
            p.Bag.Single().Level is >= 197 and <= 200, "借りた金床で防具鍛冶");
        Check(Enumerable.Range(0, 1000).All(n => Smithing.Quality(99, n) >= Smithing.Quality(1, n) &&
            Smithing.Quality(99, n) != Rarity.Unique) && Smithing.Quality(99, 100) == Rarity.Legendary &&
            Smithing.Quality(1, 100) == Rarity.Uncommon, "品質の上昇");

        var market = Counter(Facility.Market);
        Pick(market, "cotton", 1); Pick(market, "leather", 1);
        Check(Society.Pay(g, market) && !Smithing.Craft(g, "bag") && Smithing.Learn(g, market, "bag") &&
            Smithing.Craft(g, "bag"), "道具の製法");
        var bag = p.Bag.Last();
        Check(bag.Name == "簡易バッグ" && Society.StoreIn(g, bag, p.Bag.First()) && bag.Contents.Single().Kind == Kind.Armor,
            "収納できる鞄");
        var mage = Counter(Facility.Magic);
        Pick(mage, "paper", 4); Pick(mage, "ink", 3); Pick(mage, "cotton", 1);
        Check(Society.Pay(g, mage) && !Smithing.Craft(g, "Book-灯明") && Smithing.Learn(g, mage, "Book-灯明") &&
            !p.Skills.Contains("灯明"), "写し方だけを伝授");
        Check(Smithing.Craft(g, "Book-灯明") && Society.Use(g, p.Bag.Last()) && p.Skills.Contains("灯明") &&
            Smithing.Craft(g, "Scroll-灯明") && Society.Use(g, p.Bag.Last()) && p.Torch > 0, "魔法書と巻物の使用");
        var book = Spellcraft.Make(g, "治癒", Kind.Book, 4);
        p.Bag.Add(book);
        Pick(mage, "herb", 1); Pick(mage, "water", 1);
        Check(Society.Pay(g, mage) && !Smithing.Craft(g, "healing") && Society.Use(g, book) &&
            Smithing.Craft(g, "healing") && p.Bag.Last().Effect == "治癒", "呪文習得から製薬");
        Pick(mage, "paper", 3); Pick(mage, "ink", 2); Pick(mage, "cotton", 1);
        Check(Society.Pay(g, mage) && Smithing.Craft(g, "Book-治癒") &&
            p.Bag.Last().Power == 4 && p.Bag.Last().Effect == "治癒", "原典の強さを保つ");
        Check(Workshop.Plans.Values.Count(r => r.Binding) == Guilds.Spells.Count * 2, "全術式を書ける");
        foreach (var plan in Workshop.Plans.Values)
        {
            p.Bag.Clear(); p.Blueprints.Clear(); p.Skills.Clear();
            p.Skills.Add(plan.Spell);
            var bench = plan.Bench.Create(g);
            (bench.X, bench.Y, bench.Z) = (p.X, p.Y, p.Z);
            g.Ground.Add(bench);
            foreach (var cost in plan.Costs)
                for (int n = 0; n < cost.Amount; n++) p.Bag.Add(cost.Part.Create(g));
            p.Bag[0].Stolen = true;
            Check(Smithing.Craft(g, plan.Id) && p.Bag.Single() is { Stolen: true, Identified: true } product &&
                product.Kind == plan.Kind && (!plan.Binding || product.Effect == plan.Spell), plan.Name + "の製作");
        }
        p.Bag.Clear(); p.Skills.Add("治癒");
        for (int n = 0; n < 2; n++)
            foreach (string mat in new[] { "herb", "water" }) p.Bag.Add(Workshop.Parts[mat].Create(g));
        for (int n = 2; n < Inventory.Limit; n++) p.Bag.Add(ItemDefinitions.Supply(g, "box"));
        int before = g.NextId;
        Check(!Smithing.Craft(g, "healing") && g.NextId == before && p.Bag.Count == Inventory.Limit + 2, "容量超過の取り消し");
    }
}

internal sealed partial class Adventure
{
    internal void CheckCrafting(string folder, bool preview)
    {
        g = store.Load(); active = true; page = Page.Play;
        void Select(string prefix, bool confirm = true)
        {
            int index = rows.FindIndex(r => r.Name.StartsWith(prefix));
            WorkshopChecks.Check(index >= 0, $"{title}に{prefix}がない");
            Key(Keys.Home);
            for (int i = 0; i < index; ++i) Key(Keys.Down);
            if (confirm) Key(Keys.Enter);
        }
        void Frame(string name)
        {
            if (!preview) return;
            var grid = new Grid();
            Draw(grid);
            using var display = new Display(10);
            display.Render(grid);
            display.Image.Save(Path.Combine(folder, name + ".png"), System.Drawing.Imaging.ImageFormat.Png);
        }
        void Talk(Facility facility)
        {
            var a = g.Actors.First(a => a.SiteId == g.Sites[0].Id && a.Facility == facility && Markets.Fixed(a));
            var s = a.Shop!;
            (P.X, P.Y, P.Z) = (s.X, s.Y, s.Z);
            Key(Keys.T);
            if (title == "話しかける相手") Select(a.Name);
        }
        Talk(Facility.Smith);
        Select("武器の製法を教わる"); Select("剣");
        for (int n = 0; n < 3; n++) P.Bag.Add(Workshop.Parts["iron"].Create(g));
        long turn = g.Turn;
        Key(Keys.Shift | Keys.F); Select("武器鍛冶", false); Frame("Crafting");
        Key(Keys.Enter); Select("剣"); Select("鉄の剣", false); Frame("Forge");
        Key(Keys.Enter); Key(Keys.Escape);
        WorkshopChecks.Check(turn == g.Turn && P.Bag.Count(i => i.BaseId == "stock-iron") == 3, "鍛冶の取り消し");
        Key(Keys.Enter); Select("実行する");
        WorkshopChecks.Check(page == Page.Play && P.Bag.Last().BaseId == "sword" && P.Bag.Last().MaterialId == "iron", "鍛冶の操作");
        Talk(Facility.Magic);
        Select("製本を教わる"); Select("灯明の写し方");
        foreach (var cost in Workshop.Plans["Book-灯明"].Costs)
            for (int n = 0; n < cost.Amount; n++) P.Bag.Add(cost.Part.Create(g));
        Key(Keys.Shift | Keys.F); Select("製本"); Select("灯明の魔法書", false); Frame("Binding");
        Key(Keys.Enter); Select("実行する");
        WorkshopChecks.Check(page == Page.Play && P.Bag.Last().Effect == "灯明" &&
            P.Bag.Last().Kind == Kind.Book && !P.Skills.Contains("灯明"), "製本の操作");
        Talk(Facility.Market);
        Select("道具製作を教わる"); Select("簡易バッグ");
        void BuyIngredients(string recipe, Facility facility)
        {
            foreach (var cost in Workshop.Plans[recipe].Costs)
                for (int n = 0; n < cost.Amount; ++n)
                {
                    Key(Keys.G); Select("取る  " + cost.Part.Name);
                }
            Talk(facility); Select("代金を支払う");
        }
        BuyIngredients("bag", Facility.Market);
        Key(Keys.Shift | Keys.F); Select("道具製作"); Select("簡易バッグ", false); Frame("Tools");
        Key(Keys.Enter); Select("実行する");
        WorkshopChecks.Check(P.Bag.Last().Kind == Kind.Container && P.Bag.Last().BaseId == "bag", "道具製作の操作");
        Talk(Facility.Magic);
        Select("製薬を教わる"); Select("魔力薬");
        BuyIngredients("mana", Facility.Magic);
        Key(Keys.Shift | Keys.F); Select("製薬"); Select("魔力薬", false); Frame("Pharmacy");
        Key(Keys.Enter); Select("実行する");
        WorkshopChecks.Check(P.Bag.Last().Kind == Kind.Potion && P.Bag.Last().Effect == "魔力", "製薬の操作");
        string path = Path.Combine(Path.GetTempPath(), $"resanagia-workshop-{Guid.NewGuid():N}.lor");
        try
        {
            var file = new Store(path);
            file.Save(g);
            var actor = file.Load().Player;
            WorkshopChecks.Check(actor.Blueprints.Contains("sword") && actor.Blueprints.Contains("spell-灯明") &&
                actor.Bag.Any(i => i.Kind == Kind.Book && i.Effect == "灯明") && actor.Blueprints.Contains("mana") && actor.Blueprints.Contains("bag"), "再開時の製法と製本した本");
        }
        finally { File.Delete(path); File.Delete(path + ".tmp"); }
    }
}
