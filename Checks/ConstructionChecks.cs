namespace Resanagia;

internal static class ConstructionChecks
{
    const int X = 50009, Y = 50009;

    internal static void Check(bool ok, string reason)
    {
        if (!ok) throw new InvalidOperationException("建築 / " + reason);
    }

    internal static void Clearing(Game g, int x, int y)
    {
        for (int dy = -1; dy <= 1; dy++)
            for (int dx = -1; dx <= 1; dx++)
            {
                long key = Game.Index(x + dx, y + dy, 0);
                g.Surface[key] = new Tile { Terrain = Terrain.Ground };
                g.Regrows[key] = g.Turn + Farming.Day;
            }
    }

    static void InvalidRecipe(string attr, string value)
    {
        var test = XmlData.Root("Furniture.xml", "Furniture");
        test.Elements().First().SetAttributeValue(attr, value);
        try { Construction.Read(test); }
        catch (InvalidDataException) { return; }
        throw new InvalidOperationException("建築の不正な " + attr + " を読み込んだ。");
    }

    public static void Run()
    {
        InvalidRecipe("groups", "unknown");
        InvalidRecipe("units", "0");
        InvalidRecipe("glyph", "壁");
        InvalidRecipe("parts", "cedar:2");
        InvalidRecipe("teachers", "Market Market");
        var g = new Game { Seed = 144, Year = 501 };
        g.Sites.Add(new() { Id = g.Id(), X = X + 100, Y = Y, Kind = SiteKind.Village });
        var p = g.Player;
        p.Species = "人間"; p.Id = g.Id();
        (p.X, p.Y) = (X, Y);
        Flora.Generate(g);
        Clearing(g, X, Y);
        foreach (var id in new[] { "floor", "stairs" })
        {
            var plan = Construction.Plans[id];
            Check(plan.Learned(p) && !p.Blueprints.Contains(plan.Lesson) &&
                plan.Choices.Select(c => c.Material.Group).ToHashSet().SetEquals(["wood", "stone", "metal"]),
                plan.Name + "は店で習う前から木材・石材・金属で作れる");
        }
        void Supply(string key, int amount)
        {
            for (int i = 0; i < amount; i++) p.Bag.Add(Workshop.Parts[key].Create(g));
        }
        Furnishing Place(string name, string part, int x, int y)
        {
            var plan = Construction.Plans[name];
            Supply(part, plan.Units);
            foreach (var cost in plan.Extras) Supply(cost.Part.Id, cost.Amount);
            Check(Construction.Build(g, name, part, x, y), name + " の設置 " + g.Messages.LastOrDefault());
            return Construction.At(g, x, y, p.Z)!;
        }
        Supply("cedar", 2);
        Check(!Construction.Build(g, "wall", "cedar", X + 1, Y), "工法がない");
        foreach (var recipe in Construction.Plans.Values) p.Blueprints.Add(recipe.Lesson);
        var timber = p.Bag.Last();
        timber.Stolen = true;
        Check(!Construction.Build(g, "wall", "cedar", X + 1, Y), "盗品の使用を禁止");
        timber.Stolen = false;
        timber.ShopId = 7;
        Check(!Construction.Build(g, "wall", "cedar", X + 1, Y), "未会計");
        timber.ShopId = 0;
        var cell = g.At(X + 1, Y);
        cell.Down = true;
        Check(!Construction.Build(g, "wall", "cedar", X + 1, Y), "階段を保護");
        cell.Down = false;
        Check(!Construction.Build(g, "bed", "cedar", X + 1, Y) &&
            !Construction.Build(g, "wall", "cedar", X, Y) && p.Bag.Count == 2, "副材料が必要・足元禁止・材料を保持");
        Check(Construction.Build(g, "wall", "cedar", X + 1, Y) && p.Bag.Count == 0 &&
            !cell.Walkable && Construction.At(g, X + 1, Y, 0)!.Name == "杉の壁", "壁と選択した素材");
        var gate = Place("door", "slate", X, Y + 1);
        Place("wall", "slate", X, Y - 1);
        Place("wall", "cedar", X - 1, Y);
        Check(gate.Name == "粘板岩のドア" && g.At(X, Y + 1).Walkable && Detention.Enclosed(g, p), "出入口・独房判定");
        Place("sconce", "cedar", X + 1, Y);
        Check(Construction.Lit(g, X, Y, 0) && !Construction.Lit(g, X + 2, Y, 0) &&
            !Construction.Lit(g, X - 2, Y, 0) && !Construction.Lit(g, X, Y, -1) && !cell.Walkable,
            "壁の片面だけを照らし、向かいの壁・別階に光を通さない");
        var bed = Place("bed", "cedar", X, Y);
        Check(Construction.Bed(g, p) && !Construction.Bed(g, new() { X = X, Y = Y, Z = 1 }), "寝床の範囲");
        p.Hp[1] -= 15;
        int prior = p.Hp[1];
        Sim.Sleep(g, 1);
        Check(p.Hp[1] == prior + 8, "１時間の睡眠で８回自然治癒");
        Check(Construction.Dismantle(g, bed) && !Construction.Bed(g, p), "ベッドを撤去");
        var rack = Place("rack", "iron", X, Y);
        Item GearPiece(string id)
        {
            var def = ItemDefinitions.All[id];
            return def.Create(g, def.Materials[0]);
        }
        var spare = GearPiece("armor");
        var shield = GearPiece("shield");
        var worn = p.Armor = GearPiece("armor");
        p.Bag.AddRange([spare, shield]);
        Check(Construction.Hang(g, rack, spare) && Construction.Hang(g, rack, shield) &&
            !Construction.Dismantle(g, rack) && !p.Bag.Contains(spare), "防具を掛ける・収納中は解体不可");
        p.Weapon = GearPiece("bow");
        Check(!Construction.Swap(g, rack) && p.Armor == worn && rack.Suits.Count == 2, "両手と盾が競合すれば全体を中止");
        p.Weapon = null;
        Check(Construction.Swap(g, rack) && p.Armor == spare && Gear.At(p, WearSlot.Shield) == shield &&
            rack.Suits.Single().Value == worn, "防具一括交換");
        Check(Construction.Swap(g, rack) && p.Armor == worn && Construction.Take(g, rack, WearSlot.Shield) &&
            p.Bag.Count(i => i == shield) == 1, "再交換と個別取り出し");
        var moon = Place("moon", "quartz", X + 1, Y + 1);
        p.Mp = 0;
        Check(Construction.Activate(g, moon) && p.Mp == moon.Plan.Power && !Construction.Activate(g, moon),
            "魔力炉の効果と再使用待ち");
        var cup = Place("purify", "iron", X - 1, Y + 1);
        p.Poison = 3;
        p.NervePoison = 10;
        Check(Construction.Activate(g, cup) && p.Poison == 0 && p.NervePoison == 3,
            "聖杯は複数の毒に対して合計量を減算する");
        var altar = Place("altar", "slate", X - 1, Y - 1);
        Check(Construction.Activate(g, altar) && p.Protection == 48 && Construction.Occupies(g, X, Y, 2, 2),
            "守護の祭壇と建築済み区画");
        string path = Path.Combine(Path.GetTempPath(), $"resanagia-building-{Guid.NewGuid():N}.lor");
        try
        {
            var save = new Store(path);
            save.Save(g);
            g = save.Load();
        }
        finally { File.Delete(path); File.Delete(path + ".tmp"); }
        Check(Construction.At(g, X, Y, 0)!.Suits.Single().Value.Id == spare.Id &&
            Construction.At(g, X + 1, Y + 1, 0)!.NextUse == moon.NextUse && Construction.Lit(g, X, Y, 0),
            "掛けた服・再使用までの時間・照明を復元");
        Check(Construction.Dismantle(g, Construction.At(g, X + 1, Y, 0)!) &&
            !Construction.Lit(g, X, Y, 0) && g.At(X + 1, Y).Terrain == Terrain.Wall &&
            Construction.Dismantle(g, Construction.At(g, X + 1, Y, 0)!) &&
            g.At(X + 1, Y).Terrain == Terrain.Ground, "灯り、壁の順に撤去し元の地形に戻す");
    }
}

internal sealed partial class Adventure
{
    internal void CheckConstruction(string folder, bool preview)
    {
        g = store.Load(); active = true; page = Page.Play;
        void Select(string name)
        {
            int index = rows.FindIndex(r => r.Name.Contains(name));
            ConstructionChecks.Check(index >= 0, title + " に " + name + " がない");
            Key(Keys.Home);
            for (int i = 0; i < index; ++i) Key(Keys.Down);
            Key(Keys.Enter);
        }
        var merchant = g.Actors.First(a => a.SiteId == g.Sites[0].Id && a.Facility == Facility.Market && Markets.Fixed(a));
        var shelf = merchant.Shop!;
        (P.X, P.Y, P.Z) = (shelf.X, shelf.Y, shelf.Z);
        Key(Keys.T);
        if (title == "話しかける相手") Select(merchant.Name);
        Select("建築・家具を教わる");
        ConstructionChecks.Check(Construction.Plans.Values.Where(p => p.IsStorey)
            .All(plan => !rows.Any(r => r.Name == $"{plan.Glyph}   {plan.Name}")), "初期工法を店で教わり直さない");
        Select("壁");
        ConstructionChecks.Check(page == Page.Play && P.Blueprints.Contains(Construction.Plans["wall"].Lesson), "店主から工法を習う");
        (P.X, P.Y) = (50009, 50009);
        ConstructionChecks.Clearing(g, P.X, P.Y);
        P.Bag.AddRange([Workshop.Parts["cedar"].Create(g), Workshop.Parts["cedar"].Create(g)]);
        P.Blueprints.Add(Construction.Plans["door"].Lesson);
        P.Blueprints.Add(Construction.Plans["rack"].Lesson);
        foreach (var id in new[] { "slate", "oak" })
            for (int k = 0; k < 3; k++) P.Bag.Add(Workshop.Parts[id].Create(g));
        Key(Keys.B); Key(Keys.NumPad7);
        if (preview)
        {
            var grid = new Grid();
            Draw(grid);
            using var display = new Display(10);
            display.Render(grid);
            display.Image.Save(Path.Combine(folder, "Construction.png"), System.Drawing.Imaging.ImageFormat.Png);
        }
        long before = g.Turn;
        int expected = Fieldwork.BuildTime(P, Construction.Plans["wall"], Workshop.Parts["cedar"]);
        Select("杉の壁");
        ConstructionChecks.Check(g.Turn - before == expected && expected > 1, "建築の作業時間");
        ConstructionChecks.Check(page == Page.Play && Construction.At(g, P.X - 1, P.Y - 1, P.Z)?.Name == "杉の壁", "材質と場所を選んで設置");
        Key(Keys.B); Key(Keys.Down);
        ConstructionChecks.Check(rows[cursor].Name.Contains("杉の壁"), "前回の工法・材質を選ぶ");
        Key(Keys.Escape);
        Key(Keys.Shift | Keys.F); Select("建築と家具"); Select("杉の壁"); Select("解体する"); Select("実行する");
        ConstructionChecks.Check(page == Page.Play && Construction.At(g, P.X - 1, P.Y - 1, P.Z) == null, "製作から解体");
    }
}
