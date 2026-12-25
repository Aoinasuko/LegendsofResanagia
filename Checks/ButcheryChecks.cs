namespace Resanagia;

internal static class ButcheryChecks
{
    internal static void Check(bool ok, string reason)
    {
        if (!ok) throw new InvalidOperationException("と殺用ナイフ / " + reason);
    }

    static (Game Game, Actor Target, Item Knife) Room(bool citizen)
    {
        var g = new Game { Seed = 18, Year = 501, State = 721 };
        g.Sites.Add(new() { Id = g.Id(), X = 45, Y = 45, Name = "リド村", Kind = SiteKind.Village, Founded = 21 });
        var p = g.Player;
        (p.Name, p.Id, p.X, p.Y) = ("旅人", g.Id(), 45, 45);
        var person = CreatureDefinitions.Playable.First(r => r.Type.Name == "人間").Type;
        person.Apply(p);
        for (int y = 42; y <= 48; y++)
            for (int x = 42; x <= 48; x++)
                g.Surface[Game.Index(x, y, 0)] = new Tile { Terrain = Terrain.Floor };
        var target = new Actor { Id = g.Id(), Name = "シオン", X = 46, Y = 45 };
        if (citizen)
        {
            person.Apply(target);
            target.Role = Role.Resident;
            target.SiteId = g.Sites[0].Id;
        }
        else
        {
            CreatureDefinitions.Wildlife.SelectMany(w => w).First(w => w.Name == "グラスラット").Apply(target);
            target.Role = Role.Animal;
        }
        g.Actors.Add(target);
        var trader = new Actor { Facility = Facility.Market };
        Cooking.Stock(g, trader);
        var knife = trader.Bag.Single(Cooking.Knife);
        p.Bag.Add(knife);
        return (g, target, knife);
    }

    public static void Run()
    {
        var (g, a, knife) = Room(false);
        var p = g.Player;
        g.WildFoods.Add(new("肉", a.Species, 4));
        a.Sleep = a.Paralysis = 2;
        Check(!Cooking.Slaughter(g, a, knife), "睡眠と麻痺のみでは不可");
        Sim.KnockOut(a);
        knife.ShopId = 80;
        Check(!Cooking.Slaughter(g, a, knife), "未精算品");
        knife.ShopId = 0;
        knife.Durability = 0;
        Check(!Cooking.Slaughter(g, a, knife), "破損品");
        knife.Durability = 100;
        a.Z++;
        Check(!Cooking.Slaughter(g, a, knife), "別の階");
        a.Z--;
        a.Invisibility = 3;
        Check(!Cooking.Slaughter(g, a, knife), "透明な相手を勝手に選ばない");
        a.Invisibility = 0;
        var old = ItemDefinitions.Supply(g, "rations");
        a.Bag.Add(old);
        var path = Path.Combine(Path.GetTempPath(), $"lor-butcher-{Guid.NewGuid():N}.lor");
        try
        {
            var store = new Store(path);
            int count = AnatomyRules.Harvest(a).Count();
            var corpse = Cooking.Corpse(g, a)!;
            a.Passives.Add("SpareHeart");
            Adventure.CheckKnifeUse(store, g, a);
            Check(count > 0 && !Cooking.Slaughter(g, a, knife), "解体と二重取り防止");
            Check(g.Ground.Contains(old) && !g.Ground.Any(i => i.Kind == Kind.Corpse) && p.Bag.Contains(knife), "通常の所持品処理と死体の重複防止");
            var parts = p.Bag.Where(i => i.BaseId.StartsWith(Cooking.Prefix + "organ-")).ToArray();
            Check(parts.Length == count && parts.All(i => Society.Sale(i) > Society.Sale(corpse) &&
                Cooking.Ingredient(i) && i.Serving is { Raw: true, Poison: 4, Human: false }), "内臓の個数、価値、毒性");
            Check(p.Bag.Single(i => i.BaseId == Cooking.Prefix + "cut-" + a.Species).Name.EndsWith("獣肉"), "依頼用の肉");
            store.Save(g);
            var loaded = store.Load();
            var organ = loaded.Player.Bag.Single(i => i.Id == parts[0].Id);
            var vendor = new Actor { Role = Role.Merchant, Id = loaded.Id(), X = 44, Y = 45 };
            loaded.Actors.Add(vendor);
            int gold = loaded.Player.Gold;
            Check(Society.Sell(loaded, vendor, organ) && loaded.Player.Gold == gold + Society.Sale(organ), "再開後の内臓売却");
            p.Bag.Add(Cooking.Create(g, "pot"));
            Check(Cooking.Cook(g, parts[0]) && p.Bag.Last().Serving is { Type: "料理", Raw: false, Poison: 2 }, "内臓の調理と残る毒性");
        }
        finally { File.Delete(path); }

        (g, a, knife) = Room(true);
        p = g.Player;
        var guard = new Actor { Id = g.Id(), Role = Role.Guard, SiteId = a.SiteId, X = 47, Y = 45 };
        g.Actors.Add(guard);
        int kidney = AnatomyRules.Harvest(a).First(i => Sim.BodyPart(a, i).Contains("腎"));
        Sim.BodyHit(g, p, a, kidney, a.Hp[kidney], "欠損検査");
        Sim.KnockOut(a);
        int expected = AnatomyRules.Harvest(a).Count();
        while (p.Bag.Count < Inventory.Limit) p.Bag.Add(ItemDefinitions.Supply(g, "bag"));
        Check(Cooking.Slaughter(g, a, knife) && guard.Hostile && g.Raids.Contains(a.SiteId), "住民を殺害したときの衛兵と襲撃");
        var dropped = g.Ground.Where(i => i.Kind == Kind.Food).ToArray();
        Check(expected > 0 && dropped.Length == expected + 1 &&
            dropped.Count(i => i.BaseId == Cooking.Prefix + "cut-" + a.Species) == 1 &&
            dropped.All(i => i.Serving is { Human: true } && a.Distance(i.X, i.Y, i.Z) == 0 &&
                !i.Name.EndsWith(Sim.BodyPart(a, kidney))) && Inventory.Count(p.Bag) == Inventory.Limit,
            "失った臓器は取れず、荷物に入らない人肉と内臓は床へ");

        HumanCut();
    }

    static void HumanCut()
    {
        var (g, target, knife) = Room(true);
        var p = g.Player;
        target.SiteId = 0; // A traveller. The town raid is checked separately.
        Sim.KnockOut(target);
        int organs = AnatomyRules.Harvest(target).Count();
        var file = new Store(Path.Combine(Path.GetTempPath(), $"lor-human-cut-{Guid.NewGuid():N}.lor"));
        try
        {
            Adventure.CheckKnifeUse(file, g, target);
            var meat = p.Bag.Single(i => i.BaseId == Cooking.Prefix + "cut-" + target.Species);
            Check(p.Bag.Count(i => i.Kind == Kind.Food) == organs + 1 && meat.Name == "人肉（人間）" &&
                meat.Serving is { Human: true, Raw: true, Type: "肉", Source: "人間" } && Cooking.Ingredient(meat) &&
                Nutrition.Of(meat).SequenceEqual(ItemDefinitions.All["meat"].Nutrients), "人肉は内臓とは別に 1 食分、獣肉と同じ栄養");
            Check(!Cooking.Slaughter(g, target, knife) && !g.Ground.Any(i => i.Kind == Kind.Corpse) &&
                !Errands.Matches(new() { Kind = ErrandKind.Meat, Key = target.Species }, meat), "人肉は二重取得・獣肉としての納品不可");
            p.Hunger = 0;
            file.Save(g);
            var copy = file.Load();
            var cut = copy.Player.Bag.Single(i => i.Id == meat.Id);
            Check(Society.Use(g, meat) && p.Poison == 3, "生の人肉の食中毒");
            copy.Player.Bag.Add(Cooking.Create(copy, "pot"));
            Check(Cooking.Cook(copy, cut) && copy.Player.Bag.Last().Serving is { Human: true, Raw: false } &&
                Society.Use(copy, copy.Player.Bag.Last()) && copy.Player.Poison == 2, "再開後も人肉の食中毒が加熱後に残る");
        }
        finally { File.Delete(file.FilePath); }
    }
}

internal sealed partial class Adventure
{
    internal static void CheckKnifeUse(Store store, Game world, Actor target)
    {
        var a = new Adventure(store) { g = world, page = Page.Play };
        long before = world.Turn;
        a.Key(Keys.A);
        for (int i = 0; i < 3; i++) a.Key(Keys.Enter);
        ButcheryChecks.Check(a.page == Page.List && a.rows[0].Name == "戻る" && a.cursor == 0 && a.rows[0].Text.Contains("死亡"), "確認の初期位置");
        if (target.Role == Role.Resident)
            ButcheryChecks.Check(a.rows[0].Text.Contains("人肉（人間） 1 点") && a.rows[0].Text.Contains("食中毒"), "人肉の取得量と危険を確認");
        a.Key(Keys.Enter);
        ButcheryChecks.Check(world.Turn == before && target.Alive && a.title.Contains("と殺用ナイフ"), "取消で対象選択に戻る");
        a.Key(Keys.Enter);
        a.Key(Keys.Down);
        a.Key(Keys.Enter);
        ButcheryChecks.Check(world.Turn > before && target.Dead, "実行を選んで解体し時間が進む");
    }
}
