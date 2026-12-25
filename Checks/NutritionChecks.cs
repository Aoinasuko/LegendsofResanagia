using System.Xml.Linq;

namespace Resanagia;

internal static class NutritionChecks
{
    internal static void Check(bool ok, string message)
    {
        if (!ok) throw new InvalidOperationException("栄養 / " + message);
    }

    public static void Run()
    {
        var foods = ItemDefinitions.All.Values.Where(d => d.Kind == Kind.Food);
        Check(foods.SelectMany(d => d.Nutrients).Select(n => n.Stat).Distinct().Count() == 6, "食事で 6 能力を育てられる");
        Check(ItemDefinitions.ReadNutrients(new XElement("Food")).Length == 0, "栄養を省略した食料");
        foreach (string value in new[] { "幸運:10", "耐久:1 耐久:2", "魔力:0", "0:2", "筋力:-3", "器用:101", "知力:3:4" })
        {
            try { ItemDefinitions.ReadNutrients(new XElement("Food", new XAttribute("nutrition", value))); }
            catch (InvalidDataException) { continue; }
            throw new InvalidOperationException($"栄養 / 不正な設定「{value}」を受理");
        }

        var g = new Game();
        var p = g.Player;
        p.Id = g.Id();
        Item Supply(string id)
        {
            var item = ItemDefinitions.Supply(g, id);
            p.Bag.Add(item);
            return item;
        }

        var food = Supply("fish");
        Check(!Society.Use(g, food) && p.Bag.Contains(food) && Stats.Xp(p, Stat.知力) == 0, "満腹時は食べない");
        p.Hunger = 79;
        food.ShopId = 1;
        Check(!Society.Use(g, food) && Stats.Xp(p, Stat.知力) == 0 && p.Hunger == 79, "未払いの食料");
        food.ShopId = 0;
        Check(Society.Describe(food).Contains("知力 +16") && Nutrition.Preview(p, food).Contains("知力 +8"), "1 食分と半量の予告");
        Check(Society.Use(g, food) && p.Hunger == 100 && Stats.Xp(p, Stat.知力) == 8 &&
            Stats.Xp(p, Stat.器用) == 6 && !Society.Use(g, food), "実際の回復割合と二重消費の防止");
        int before = Stats.Base(p, Stat.知力);
        for (int n = 0; n < 6; n++)
        {
            p.Hunger = 0;
            Check(Society.Use(g, Supply("fish")), "食事の反復");
        }
        Check(Stats.Base(p, Stat.知力) == before + 1 && Stats.Xp(p, Stat.知力) == 4, "栄養で成長し、余った経験値を持ち越す");
        p.Hunger = 99;
        var snack = Supply("fish");
        Check(Nutrition.Preview(p, snack).Contains("経験値なし") && Society.Use(g, snack) &&
            p.Hunger == 100 && Stats.Xp(p, Stat.知力) == 4, "満腹度の空きがごく少なければ端数を切り捨てる");

        var friend = new Actor { Role = Role.Resident, Hunger = 10, Id = g.Id() };
        var animal = new Actor { Role = Role.Animal, Hunger = 10, Id = g.Id() };
        var captive = new Actor { Role = Role.Resident, Hunger = 10, Id = g.Id(), CustodyState = Custody.Cage };
        g.Actors.AddRange([friend, animal, captive]);
        Supply("fish");
        Check(Society.Gift(g, friend) && Stats.Xp(friend, Stat.知力) == 16 && Stats.Xp(p, Stat.知力) == 4, "贈り物は食べた人が成長");
        Supply("fish");
        Check(Society.Gift(g, friend) && Stats.Xp(friend, Stat.知力) == 16, "満腹時の贈り物");
        Supply("bread");
        Check(Society.Tame(g, animal) && Stats.Xp(animal, Stat.耐久) == 12, "餌付けの栄養");
        Supply("meat");
        Check(Detention.Care(g, captive, false) && Stats.Xp(captive, Stat.筋力) == 14, "捕虜の食事");
        var hunter = new Actor { Role = Role.Animal, Hunger = 10, Diet = Diet.Carnivore };
        Nutrition.Hunt(g, hunter);
        Check(hunter.Hunger == 100 && Stats.Xp(hunter, Stat.筋力) == 14, "肉食動物は獣肉の栄養を得る");

        p.Hunger = 10;
        g.Surface[Game.Index(p.X, p.Y, 0)] = new Tile { Terrain = Terrain.Berry };
        int mana = Stats.Xp(p, Stat.魔力);
        Check(Sim.Forage(g) && !Sim.Forage(g) && Stats.Xp(p, Stat.魔力) == mana + 4, "採食時の経験値と再生待ち");
    }
}

internal sealed partial class Adventure
{
    internal void CheckNutrition(string folder, bool preview)
    {
        g = store.Load();
        active = true;
        page = Page.Play;
        P.Hunger = 79;
        foreach (var def in ItemDefinitions.Foods.Where(d => d.Id is not ("rations" or "fish")))
            P.Bag.Add(ItemDefinitions.Supply(g, def.Id));
        var fish = ItemDefinitions.Supply(g, "fish");
        P.Bag.Add(fish);
        long turn = g.Turn;
        int xp = Stats.Xp(P, Stat.知力);
        Key(Keys.I);
        Key(Keys.End);
        NutritionChecks.Check(rows[cursor].Name.Contains(fish.Name) && rows[cursor].Text.Contains("知力 +16")
            && rows[cursor].Text.Contains("知力 +8"), "持ち物での栄養の予告");
        if (preview)
        {
            var canvas = new Grid();
            Draw(canvas);
            using var display = new Display(10);
            display.Render(canvas);
            display.Image.Save(Path.Combine(folder, "Nutrition.png"), System.Drawing.Imaging.ImageFormat.Png);
        }
        Key(Keys.Enter);
        NutritionChecks.Check(rows[cursor].Name == "食べる" && rows[cursor].Text.Contains("知力 +8"), "食べる前に獲得量を表示");
        Key(Keys.Escape);
        NutritionChecks.Check(g.Turn == turn && P.Bag.Contains(fish) && Stats.Xp(P, Stat.知力) == xp, "食事を取り消す");
        Key(Keys.Enter);
        Key(Keys.Enter);
        NutritionChecks.Check(page == Page.Play && !P.Bag.Contains(fish) && Stats.Xp(P, Stat.知力) == xp + 8,
            "予告どおりの経験値を獲得");
    }
}
