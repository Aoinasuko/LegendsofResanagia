namespace Resanagia;

internal static class ItemChecks
{
    static void Check(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException("品物 / " + message);
    }

    public static void Run()
    {
        var defs = ItemDefinitions.All;
        var sword = defs["sword"];
        var scale = MaterialDefinitions.All["dragonScale"];
        Check(sword.FullName(scale, 0) == "竜鱗の剣" && sword.FullName(scale, 1) == "竜鱗製の剣" &&
            defs["mail"].FullName(scale, 2) == "ドラゴンスケイルメイル", "和名・製・カタカナ");
        Check(sword.Materials.Contains(scale) && defs["mail"].Materials.Contains(scale), "竜鱗装備の候補");
        Check(Society.GearPower(sword, scale, 2) == sword.Power + 2 + scale.Attack &&
            Society.GearPower(defs["mail"], scale, 2) == defs["mail"].Power + 2 + scale.Defense, "武器と防具の補正");
        var g = new Game { Seed = 6 };
        WorldGen.Generate(g);
        Society.Generate(g);
        foreach (var def in defs.Values.Where(d => d.Kind is Kind.Weapon or Kind.Armor or Kind.Scroll or Kind.Book ||
            d.Kind == Kind.Potion && !Arrows.Oil(d.Effect)))
            Check(g.Catalog.Any(i => i.BaseId == def.Id), $"工房に {def.Name} がない");
        foreach (var item in g.Catalog.Concat(g.Ground).Concat(g.Actors.SelectMany(a => a.Bag)))
        {
            if (item.BaseId.StartsWith("seed-") || item.BaseId.StartsWith("plant-"))
            {
                Check(item.Kind is Kind.Seed or Kind.Food && g.Plants.Any(p => p.Id == item.PlantId) &&
                    item.Weight > 0 && item.Identified, "植物 " + item.Name);
                continue;
            }
            if (item.BaseId.StartsWith("kitchen-") || item.BaseId.StartsWith("stock-") || item.BaseId.StartsWith("bench-"))
            {
                Check(item.Kind is Kind.Corpse or Kind.Ingredient or Kind.Tool or Kind.Food or Kind.Resource &&
                    item.Identified && MaterialDefinitions.All.ContainsKey(item.MaterialId) && item.Weight > 0, "製作資材 " + item.BaseId);
                continue;
            }
            var def = defs[item.BaseId];
            var material = MaterialDefinitions.All[item.MaterialId];
            Check(item.Kind == def.Kind && def.Materials.Contains(material) && item.Material == material.Name, "原型と材質の継承");
            if (item.Kind is not (Kind.Weapon or Kind.Armor) || item.DiscoveryId != 0) continue;
            Check(item.MaterialBonus == def.Modifier(material), "材質補正の継承");
            if (item.Rarity == Rarity.Unique)
            {
                Check(item.Name.StartsWith("★" + def.FullName(material, 2) + "『") && item.Name.EndsWith("』"), "唯一品の銘 " + item.Name);
                continue;
            }
            Check(Enumerable.Range(0, 3).Any(style => item.Name.EndsWith(def.FullName(material, style), StringComparison.Ordinal)),
                "生成された装備名 " + item.Name);
            int quality = (int)item.Rarity * (item.Kind == Kind.Weapon ? 2 : 1);
            int basePower = item.Power - ItemLevels.PowerBonus(item);
            Check(basePower >= Society.GearPower(def, material, quality) &&
                basePower <= Society.GearPower(def, material, quality + 1), "工房の品質");
        }
        var trader = g.Actors.First(a => Markets.Fixed(a) && a.Facility == Facility.Market);
        g.Player.Gold = 10000;
        foreach (var food in ItemDefinitions.Foods)
        {
            var item = Markets.Stock(g, trader).First(i => i.BaseId == food.Id);
            g.Player.Hunger = 0;
            (g.Player.X, g.Player.Y, g.Player.Z) = (item.X, item.Y, item.Z);
            Check(Society.Pickup(g, item) && Society.Pay(g, trader, item), "食料の購入");
            Check(Society.Use(g, item) && g.Player.Hunger == Math.Min(100, food.Power), "食料の効果");
        }
        Check(ItemDefinitions.Supply(g, "meat").MaterialId == "raw", "生ものの材質");
    }
}

internal sealed partial class Adventure
{
    // Work on a separate copy of the saved world. No test items enter the main rehearsal.
    void CheckRelicView(string folder, bool preview)
    {
        g = store.Load();
        active = true;
        page = Page.Play;
        var item = g.Ground.First(i => i.Rarity == Rarity.Unique && i.BaseId == "staff");
        var entry = g.History.Single(e => e.ItemId == item.Id);
        var expected = g.History.Count - 1 - g.History.IndexOf(entry);
        void Check(bool pass, string reason)
        {
            if (!pass) throw new InvalidOperationException($"来歴 / {reason} / {title} / {cursor}");
        }
        void Frame(string name)
        {
            if (!preview) return;
            var canvas = new Grid();
            Draw(canvas);
            using var display = new Display(10);
            display.Render(canvas);
            display.Image.Save(Path.Combine(folder, name + ".png"), System.Drawing.Imaging.ImageFormat.Png);
        }
        void OpenRecord()
        {
            Key(Keys.Enter);
            Check(title.EndsWith("年代記") && cursor == expected && rows[cursor].Name.Contains(item.Origin), "製作記録の選択");
        }
        item.Identified = false;
        (P.X, P.Y, P.Z) = (item.X, item.Y, item.Z);
        g.Site(entry.SiteId)!.Discovered = true;
        foreach (var relic in g.Ground.Where(i => i.WonderId.Length > 0).ToArray())
        {
            (P.X, P.Y, P.Z) = (relic.X, relic.Y, relic.Z);
            relic.Identified = true;
            Check(Society.Pickup(g, relic) &&
                store.Museum.Register(g, relic, Symbol(relic), ItemText(relic, true)), "道具の展示");
        }
        (P.X, P.Y, P.Z) = (item.X, item.Y, item.Z);
        Check(Society.Pickup(g, item), "拾得");
        Check(!store.Museum.Register(g, item, Symbol(item), ""), "未鑑定の登録禁止");
        long turn = g.Turn;
        Key(Keys.I); Key(Keys.End);
        Check(rows[cursor].Text.Contains(item.Origin) && !rows[cursor].Text.Contains("耐久") &&
            !rows[cursor].Text.Contains(item.Recipe) && !rows[cursor].Text.Contains("品物 Lv"), "未鑑定の性能を隠す");
        Key(Keys.Enter); Key(Keys.End);
        Check(rows[cursor].Name == "製作の歴史を見る", "未鑑定の来歴");
        OpenRecord();
        Frame("RelicHistory");
        Key(Keys.Escape); Key(Keys.Escape); Key(Keys.Escape);
        Check(page == Page.Play && turn == g.Turn && !item.Identified, "時間と鑑定状態");
        Check(Society.Use(g, P.Bag.First(i => i.Effect == "鑑定")) && Society.Identify(g, item, true) &&
            Society.Use(g, item), "鑑定と装備");
        Key(Keys.I);
        Check(rows[cursor].Text.Contains(item.Origin) && rows[cursor].Text.Contains("耐久"), "鑑定後の詳細");
        Frame("Relic");
        Key(Keys.Enter);
        int register = rows.FindIndex(r => r.Name == "博物館に登録");
        Check(register >= 0, "登録操作");
        for (int j = 0; j < register; j++) Key(Keys.Down);
        Key(Keys.Enter); Key(Keys.Enter);
        Check(store.Museum.Read().Count == 4 && Society.Equipped(P).Contains(item), "重複登録を防ぎ現物を維持");
        Key(Keys.Escape);
        Key(Keys.Enter); Key(Keys.End); OpenRecord();
        Key(Keys.Escape); Key(Keys.Escape); Key(Keys.Escape);
        Check(Society.Unequip(g, item) && Society.Drop(g, item), "手放した装備");
        Key(Keys.J); Key(Keys.Tab);
        Check(rows[cursor].Name.Contains(item.Name) && !rows[cursor].Text.Contains("探せ"), "不要な情報");
        OpenRecord();
        Key(Keys.Escape);
        Check(title.EndsWith("不要な情報") && g.Turn == turn, "記録からの復帰");
        var visitor = new Adventure(store);
        visitor.Key(Keys.M);
        Check(visitor.page == Page.Museum && visitor.exhibits[0].Data.GetProperty("Id").GetInt32() == item.Id &&
            visitor.exhibits[0].Data.GetProperty("Level").GetInt32() == item.Level &&
            visitor.exhibits[0].Details.Contains($"品物 Lv {item.Level}") &&
            visitor.exhibits[0].Details.Contains("耐久") && visitor.exhibits[0].Origin.Contains(item.Origin), "タイトルからの再読込");
        active = false;
        page = Page.Title;
        Key(Keys.M); Frame("Museum");
        Key(Keys.Tab); Frame("MuseumHistory");
        Key(Keys.Delete); Key(Keys.Escape);
        Check(store.Museum.Read().Count == 4, "削除キャンセル");
        Key(Keys.Delete); Key(Keys.Y); Key(Keys.Escape);
        Check(page == Page.Title && store.Museum.Read().Count == 3 && g.Ground.Contains(item), "展示記録だけを削除");
    }
}
