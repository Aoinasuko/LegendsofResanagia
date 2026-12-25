using System.Xml.Linq;

namespace Resanagia;

internal static class FishingChecks
{
    static void Check(bool ok, string message)
    {
        if (!ok) throw new InvalidOperationException("釣り / " + message);
    }

    public static void Run()
    {
        var g = new Game { Seed = 71, Year = 501 };
        var p = g.Player;
        p.Id = g.Id();
        p.Species = "人間";
        p.X = p.Y = 24;
        g.Sites.Add(new Site { Id = g.Id(), Kind = SiteKind.Village, Founded = 20, X = 24, Y = 24 });
        for (int x = 20; x < 32; ++x)
            for (int y = 20; y < 32; ++y)
                g.Surface[Game.Index(x, y, 0)] = new Tile();
        Cooking.Generate(g);
        void Fill(Terrain terrain)
        {
            for (int x = 25; x <= 28; ++x)
                for (int y = 24; y <= 26; ++y)
                    g.At(x, y).Terrain = terrain;
        }

        Check(ModApi.ActionSkills.Contains("fishing") && ModApi.ActionSkillLevel(p, "fishing") == 1 &&
            Fishing.Skill.For("ホビット").Start == 3, "独立した行動技能と種族適性");
        Fill(Terrain.Sea);
        Check(Fishing.Spot(g, 25, 24) == FishingWater.Sea && Fishing.Spot(g, 26, 24) == null, "岸から届く水面");
        var rod = ItemDefinitions.Supply(g, "fishingRod");
        var bait = ItemDefinitions.Supply(g, "fishingBait");
        bool Cast() => Fishing.Cast(g, 25, 24, Fishing.Select(p));
        uint state = g.State;
        Check(!Cast(), "竿と餌の確認");
        p.Bag.Add(rod);
        Check(!Cast(), "餌なし");
        p.Bag.Add(bait);
        rod.ShopId = 23;
        Check(!Cast(), "未精算の竿");
        rod.ShopId = 0;
        bait.ShopId = 24;
        Check(!Cast(), "未精算の餌");
        bait.ShopId = 0;
        Fill(Terrain.Oasis);
        Check(Fishing.Spot(g, 25, 24) == FishingWater.Pond, "池は12マスから");
        g.At(28, 26).Terrain = Terrain.Ground;
        g.At(29, 23).Terrain = Terrain.Oasis;
        Check(!Cast(), "11マスの池と斜めの水たまりは別扱い");
        Fill(Terrain.Water);
        g.At(27, 26).Flood = new(Terrain.Ground, null);
        Check(!Cast(), "一時的な浸水は数えない");
        g.At(27, 26).Flood = null;
        p.Z = -1;
        Check(!Cast(), "階をまたげない");
        p.Z = 0;
        Check(g.State == state && p.Bag.Contains(bait) && !Fishing.Skill.Practiced(p), "無効な行動は無料");
        Bridges.Cover(g.At(25, 25), "cedar");
        Check(Fishing.Spot(g, 25, 24) == FishingWater.River && Fishing.Spot(g, 25, 25) == null,
            "橋の下も川は連続し、橋の床は投げ先にできない");
        var first = Fishing.Select(p);
        int chance = Fishing.Chance(p, FishingWater.River, first);
        for (int cast = 0; cast < 20; ++cast)
        {
            if (cast != 0) p.Bag.Add(ItemDefinitions.Supply(g, "fishingBait"));
            Check(Cast() && p.Bag.Contains(rod) && Fishing.Select(p).Bait == null, "一投につき一つ消費");
            if (cast == 0) Check(!Fishing.Cast(g, 25, 24, first), "使用済みの餌は再利用できない");
        }
        int hits = p.Bag.Count(Cooking.Ingredient);
        Check(hits is > 0 and < 20 && Fishing.Skill.Points(p) == 20 + hits && Stats.Xp(p, Stat.器用) > 0,
            "成功と失敗の両方で経験を得る");
        Check(p.Bag.Where(Cooking.Ingredient).All(i => Cooking.Food(i) is { Type: "魚", Raw: true } f &&
            g.WildFoods.Contains(new("魚", i.Name, f.Poison))), "その世界の魚種と毒性");
        var fish = p.Bag.First(Cooking.Ingredient);
        p.Bag.Add(Cooking.Create(g, "pot"));
        Check(Cooking.Cook(g, fish) && !p.Bag.Contains(fish), "新鮮な魚を調理");
        p.Bag.Add(ItemDefinitions.Supply(g, "fishingBait"));
        Check(chance < Fishing.Chance(p, FishingWater.River, Fishing.Select(p)), "技能で成功率が上がる");
        var loaded = RoundTrip(g);
        var tackle = Fishing.Select(loaded.Player);
        Check(Fishing.Skill.Points(loaded.Player) == Fishing.Skill.Points(g.Player) &&
            loaded.WildFoods.SequenceEqual(g.WildFoods) && tackle.BaitCount == 1 &&
            Fishing.Cast(loaded, 25, 24, tackle), "保存後も経験・魚種・餌・水域を維持");
        Delivery(loaded);
        NaturalPond();
        AdditionalSkills();
    }

    static Game RoundTrip(Game g)
    {
        string path = Path.Combine(Path.GetTempPath(), $"resanagia-fishing-{Guid.NewGuid():N}.lor");
        try
        {
            var store = new Store(path);
            store.Save(g);
            return store.Load();
        }
        finally { File.Delete(path); File.Delete(path + ".tmp"); }
    }

    static void Delivery(Game g)
    {
        var town = g.Sites[0];
        for (int i = 0; i < 5; ++i)
            g.Actors.Add(new Actor { Id = g.Id(), SiteId = town.Id, Role = Role.Resident,
                Name = $"依頼人{i}", Species = "人間", Age = "31", X = 19 + i, Y = 22 });
        var p = g.Player;
        p.Bag.RemoveAll(i => i.Kind == Kind.Food);
        for (int phase = 0; phase < 8; ++phase)
        {
            g.Day = phase * Errands.Period;
            Errands.Refresh(g);
            if (g.Errands.Any(q => q.Kind == ErrandKind.Fish)) break;
        }
        var order = g.Errands.Single(q => q.Kind == ErrandKind.Fish);
        var species = g.WildFoods.Single(w => w.Type == "魚" && w.Name == order.Key);
        Check(species.Poison == 0 && order.Count is 1 or 2 && order.Goodwill == 12 &&
            Errands.Nearby(g) == town && Errands.Accept(g, order) && !Errands.Accept(g, order), "掲示板の魚種指定と受注");
        var wrong = Cooking.Create(g, "fish", g.WildFoods.First(w => w.Type == "魚" && w.Name != order.Key));
        var sample = Cooking.Create(g, "fish", species);
        Check(!Errands.Matches(order, wrong) && Errands.Matches(order, sample), "未調理の指定種だけを受理");
        sample.ShopId = 1;
        Check(!Errands.Matches(order, sample), "未精算の魚は対象外");
        sample.ShopId = 0;
        sample.Serving = sample.Serving! with { Raw = false };
        Check(!Errands.Matches(order, sample), "調理した魚は対象外");
        p.Bag.Add(wrong);
        for (int i = 0; i < 300 && !Errands.Ready(g, order); ++i)
        {
            p.Bag.Add(ItemDefinitions.Supply(g, "fishingBait"));
            Check(Fishing.Cast(g, 25, 24, Fishing.Select(p)), "納品する魚を釣る");
        }
        Check(Errands.Ready(g, order), "釣果を納品物として集計");

        g = RoundTrip(g);
        order = g.Errands.Single(q => q.Kind == ErrandKind.Fish);
        var client = Errands.Client(g, order)!;
        p = g.Player;
        (p.X, p.Y) = (client.X, client.Y + 1);
        int gold = p.Gold, affinity = client.Affinity;
        Check(order.State == ErrandState.Accepted && Errands.Deliver(g, order) &&
            p.Gold == gold + order.Gold && client.Affinity == affinity + order.Goodwill &&
            !Errands.Goods(p, order).Any() && p.Bag.Any(i => i.Id == wrong.Id), "保存後に依頼人へ指定数だけ納品・報酬");
        g = RoundTrip(g);
        order = g.Errands.Single(q => q.Kind == ErrandKind.Fish);
        for (int i = 0; i < order.Count; ++i) g.Player.Bag.Add(Cooking.Create(g, "fish", species));
        Check(order.State == ErrandState.Completed && !Errands.Deliver(g, order) &&
            g.Player.Gold == gold + order.Gold && Errands.Goods(g.Player, order).Count() == order.Count,
            "再開後に同じ魚を持っていても二重受領できない");
        g.Day += Errands.Period;
        Errands.Refresh(g);
        Check(!g.Errands.Contains(order) && g.Errands.All(q => q.Until == Markets.Date(g) + Errands.Period),
            "15日後の掲示切り替え");
    }

    static void NaturalPond()
    {
        var g = new Game { Seed = 124 };
        for (int y = 49500; y < 50500; y += 4)
            for (int x = 49500; x < 50500; x += 4)
            {
                if (!Fishing.IsPond(g.Seed, Biome.Grass, x, y)) continue;
                var tile = WorldGen.Natural(g, x, y);
                if (tile.Terrain != Terrain.Oasis || BiomeData.Of(tile.Biome).Oasis) continue;
                g.Player.X = x - 1;
                g.Player.Y = y;
                if (Fishing.Spot(g, x, y) == FishingWater.Pond) return;
            }
        Check(false, "自然生成される淡水の池で釣れる");
    }

    static void AdditionalSkills()
    {
        var root = XmlData.Root("Skills.xml", "Skills");
        try
        {
            root.Add(XElement.Parse("""<Action id="demo.tide" name="潮読み" points="1" />"""));
            SkillDefinitions.Load(root);
            var g = new Game();
            ModApi.PracticeAction(g, g.Player, "demo.tide");
            Check(ModApi.ActionSkillLevel(g.Player, "demo.tide") == 2 && !Fishing.Skill.Practiced(g.Player),
                "独立 Action を XML で追加して DLL API で成長させる");
            root.Add(XElement.Parse("""<Action id="読所" />"""));
            try { SkillDefinitions.Load(root); }
            catch (InvalidDataException) { return; }
            Check(false, "既存の行動の誤記を拒否");
        }
        finally { SkillDefinitions.Load(); }
    }
}
