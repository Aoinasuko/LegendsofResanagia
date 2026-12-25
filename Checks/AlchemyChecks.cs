using System.Text.Json;

namespace Resanagia;

internal static class AlchemyChecks
{
    internal static void Check(bool ok, string reason)
    {
        if (!ok) throw new InvalidOperationException("薬と呪文の研究 / " + reason);
    }

    public static void Run()
    {
        var g = new Game { Seed = 4321 };
        WorldGen.Generate(g);
        var other = new Game { Seed = g.Seed };
        WorldGen.Generate(other);
        string Snapshot(Game world) => JsonSerializer.Serialize(new { world.Formulas, world.Liquids, world.Plants });
        Check(Snapshot(g) == Snapshot(other), "同じ世界の再現性");
        var different = new Game { Seed = g.Seed + 1 };
        WorldGen.Generate(different);
        Check(!g.Liquids.SequenceEqual(different.Liquids) &&
            !g.Formulas.Select(f => f.Form).SequenceEqual(different.Formulas.Select(f => f.Form)), "世界固有の液体と形態");
        var records = g.Formulas.ToDictionary(f => f.Id);
        Check(records.Count >= 190 && g.Formulas.DistinctBy(f => f.Name).Count() == records.Count, "創世時の研究");
        foreach (var f in records.Values)
        {
            var town = g.Site(f.SiteId)!;
            Check(town.Founded <= f.Year && (town.Ruined == 0 || town.Ruined >= f.Year) &&
                g.History.Any(h => h.Year == f.Year && h.SiteId == town.Id && h.Text.Contains(f.Name)), "年代記と集落");
            Check(f.Parent == "" ? !f.Spell : records[f.Parent].Year < f.Year, "先行研究の年代");
            Check(f.Effects.Length is >= 1 and <= 3 && f.Effects.All(d => d.Method != Delivery.直接 &&
                (d.When != Trigger.滞在 || f.Duration >= 2)), "発生手段と持続時間");
            if (f.Spell)
            {
                var parent = records[f.Parent];
                Check(parent.Effects[0].Effect == f.Effects[0].Effect && parent.PlantId == f.PlantId &&
                    parent.LiquidId == f.LiquidId && f.Cost > 0, "術の由来");
            }
            else Check(f.Effects[0].Effect == Discipline.Herb(g, f).Effect &&
                f.Effects.Any(d => d.Effect == Discipline.Medium(g, f).Effect), "植物と液体の性質を抽出");
        }
        foreach (bool spell in new[] { false, true })
        {
            var formulas = g.Formulas.Where(f => f.Spell == spell).ToList();
            var doses = formulas.SelectMany(f => f.Effects).ToList();
            Check(formulas.DistinctBy(f => f.Form).Count() == (spell ? 6 : 4) &&
                doses.GroupBy(d => d.Effect).Any(group => group.Any(d => d.When == Trigger.滞在) &&
                group.Any(d => d.When == Trigger.接触) && group.DistinctBy(d => d.Method).Count() >= 3),
                "同じ効能を異なる経路・条件で発動");
        }

        Society.Generate(g);
        var p = g.Player;
        p.Id = g.Id(); p.Gold = 5000;
        var market = g.Actors.First(a => a.SiteId == g.Sites[0].Id && a.Facility == Facility.Magic && Markets.Fixed(a));
        (p.X, p.Y, p.Z) = (market.Shop!.X, market.Shop.Y, market.Shop.Z);
        var stock = Markets.Stock(g, market).ToList();
        var first = Discipline.Potions(g).First();
        Check(stock.Any(i => i.Formula?.Id == first.Id) && stock.Any(i => i.Kind == Kind.Seed && i.PlantId == first.PlantId),
            "処方薬と原料の種の入荷");
        var leaf = stock.First(i => i.BaseId == "plant-" + first.PlantId);
        var water = stock.First(i => i.BaseId == "stock-" + first.LiquidId);
        Check(Society.Pickup(g, leaf) && Society.Pickup(g, water) && Smithing.Learn(g, market, first.Id) &&
            !Smithing.Craft(g, first.Id) && Society.Pay(g, market) && Smithing.Craft(g, first.Id), "処方の伝授・会計・調薬");
        var medicine = p.Bag.Single();
        p.Hp[2] -= 10;
        Check(medicine.Formula == first && Society.Use(g, medicine) && p.Hp[2] > 10 && !p.Bag.Contains(medicine), "自作薬を飲む");
        var vial = Discipline.Potion(first, g.Year, 3, g.Id());
        var arrows = Arrows.Make(g, 0);
        p.Bag.AddRange([arrows, vial]);
        Check(Arrows.Coat(g, arrows, vial) && arrows.Formula == first && !p.Bag.Contains(vial), "矢に処方を残す");
        WorldGen.AdvanceYear(g);
        WorldGen.AdvanceYear(g);
        Check(g.Formulas[^2] is { Spell: true, Year: 502 } && g.Formulas[^1] is { Spell: false, Year: 503 }
            && arrows.Formula == first, "冒険中も研究が続き、現物には元の処方が残る");
        ExposureChecks();
    }

    static void ExposureChecks()
    {
        var g = new Game { Seed = 307, Year = 501 };
        g.Sites.Add(new Site { Id = g.Id(), X = 30, Y = 30, Kind = SiteKind.Town });
        var p = g.Player;
        p.Id = g.Id(); p.X = p.Y = 30; p.Mp = 0;
        for (int x = 26; x <= 36; x++)
            for (int y = 27; y <= 33; y++)
                g.Surface[Game.Index(x, y, 0)] = new() { Terrain = Terrain.Floor };
        g.At(31, 30).Terrain = Terrain.Wall;
        Discipline.Start(g);
        g.At(29, 30).Terrain = Terrain.Water;
        var river = Discipline.Nearby(g).Single(s => s.Liquid.Id == "river");
        Check(Discipline.Collect(g, river) && !Discipline.Collect(g, river) &&
            Discipline.Contents(g, p.Bag.Single()) == river.Liquid, "液体の採取と再生待ち");
        var below = new Actor { Id = g.Id(), X = 30, Y = 30, Z = -1, Mp = 0 };
        var blocked = new Actor { Id = g.Id(), X = 32, Y = 30, Mp = 0 };
        g.Actors.AddRange([below, blocked]);

        var sap = new Dose(Essence.Mana, 3, 100, Delivery.分泌液, Trigger.体内);
        var pollen = sap with { Method = Delivery.花粉, When = Trigger.吸入 };
        var herb = Flora.Founder("healleaf")! with { Reactions = [sap, pollen] };
        g.Plants.Add(herb);
        Flora.Touch(g, p, herb);
        Check(p.Mp == 0, "分泌液は無傷の肌に触れても体内に入らない");
        p.Protection = 10;
        Flora.Spores(g, p, herb);
        Check(p.Mp == 0, "吸入の防護");
        p.Protection = 0;
        Flora.Spores(g, p, herb);
        p.Hunger = 40;
        Nutrition.Eat(g, p, Flora.Harvest(g, herb));
        Check(p.Mp == 6, "花粉の吸入と生食時の分泌液");
        p.Mp = 0;
        var f = new Formula("pool", "光る水", 300, 0, herb.Id, "water",
            [new(Essence.Mana, 3, 100, Delivery.薬液, Trigger.接触),
             new(Essence.Light, 2, 100, Delivery.薬液, Trigger.滞在)], "", false, false, 0, 5, 2, Shape.液溜まり, 8);
        var vial = Discipline.Potion(f, g.Year, 0, g.Id());
        p.Bag.Add(vial); vial.ShopId = 10;
        Check(!Discipline.Throw(g, vial, p.X, p.Y), "未払いの薬を消費しない");
        vial.ShopId = 0;
        Check(!Discipline.Throw(g, vial, blocked.X, blocked.Y) && Discipline.Throw(g, vial, p.X, p.Y) &&
            !p.Bag.Contains(vial) && p.Mp == 3 && p.Torch == 0 && below.Mp == 0 && blocked.Mp == 0, "接触・壁・別階");
        void Step() { g.Turn++; Discipline.Tick(g); }
        Step();
        p.X -= 3; Discipline.Cross(g, p);
        p.X += 3; Discipline.Cross(g, p);
        Step();
        Check(p.Mp == 6 && p.Torch == 0, "再侵入で滞在を数え直す");
        string path = Path.Combine(Path.GetTempPath(), $"resanagia-alchemy-{Guid.NewGuid():N}.lor");
        try
        {
            var file = new Store(path);
            file.Save(g);
            g = file.Load();
            p = g.Player;
            Step(); Discipline.Tick(g); Step();
            Check(p.Torch == 24 && p.Mp == 6 && g.Actors.All(a => a.Mp + a.Torch == 0),
                "セーブを挟んでも連続2ターンで一度だけ発動");
            while (g.Turn <= f.Duration) Step();
            Check(g.Fields.Count == 0 && p.Torch == 24, "残留効果の終了");
            var stair = g.At(p.X, p.Y);
            stair.Terrain = Terrain.Stairs;
            g.Levels[Game.Index(p.X, p.Y, 1)] = new Tile { Terrain = Terrain.Stairs, Down = true };
            stair.Up = true;
            Discipline.Place(g, f, 0, p, p.X, p.Y, 1);
            Check(Sim.Climb(g, 1) && p.Mp == 9 && Sim.Climb(g, -1) && Sim.Climb(g, 1) && p.Mp == 12,
                "同じターンで階を往復したときも接触を判定する");
        }
        finally { File.Delete(path); File.Delete(path + ".tmp"); }
    }
}

internal sealed partial class Adventure
{
    internal void CheckResearch(string folder, bool preview)
    {
        g = store.Load(); active = true; page = Page.Play;
        void Frame(string name)
        {
            if (!preview) return;
            var grid = new Grid();
            Draw(grid);
            using var display = new Display(10);
            display.Render(grid);
            display.Image.Save(Path.Combine(folder, name + ".png"), System.Drawing.Imaging.ImageFormat.Png);
        }
        void SelectRow(Func<Row, bool> test)
        {
            int n = rows.FindIndex(row => test(row));
            AlchemyChecks.Check(n >= 0, title);
            Key(Keys.Home);
            for (int i = 0; i < n; ++i) Key(Keys.Down);
        }
        Key(Keys.Shift | Keys.F);
        SelectRow(r => r.Name.StartsWith("植物図鑑")); Key(Keys.Enter);
        AlchemyChecks.Check(rows.Count == g.Plants.Count, "植物図鑑");
        SelectRow(r => r.Choose != null && r.Text.Contains("→") && r.Text.Contains("世界固有種"));
        Frame("Herbarium");
        Key(Keys.Enter); Key(Keys.Enter);
        AlchemyChecks.Check(title.Contains("系譜") && rows[^1].Name.StartsWith("液体"), "図鑑から研究へ");
        Key(Keys.Escape); Key(Keys.Escape); Key(Keys.Escape); Key(Keys.Escape);
        Key(Keys.Shift | Keys.H);
        for (int n = 0; n < 5; ++n) Key(Keys.Tab);
        AlchemyChecks.Check(rows.Count == g.Formulas.Count && title.Contains("薬と呪文"), "歴史から研究へ");
        SelectRow(r => r.Text.Contains("滞在") && r.Text.Contains("先行研究") && r.Name.Contains("術   "));
        Frame("Research");
        Key(Keys.Enter);
        AlchemyChecks.Check(rows.Count >= 4 && rows[^2].Name.StartsWith("原料"), "先行研究をたどる");
        Frame("Lineage");
        Key(Keys.Escape); Key(Keys.Escape);
        var mixture = Discipline.Potions(g).First(f => f.Effects.Any(d => d.When == Trigger.滞在)
            && !f.Effects.Any(d => Discipline.Harmful(d.Effect)));
        var vial = Discipline.Potion(mixture, g.Year, 0, g.Id());
        P.Bag.Add(vial);
        Key(Keys.I); SelectRow(r => r.Name.Contains(vial.Name)); Key(Keys.Enter);
        SelectRow(r => r.Name.Contains("投げる")); Key(Keys.Enter); Key(Keys.Home);
        Frame("Splash");
        Key(Keys.Enter);
        AlchemyChecks.Check(page == Page.Play && !P.Bag.Contains(vial) &&
            Discipline.At(g, P.X, P.Y, P.Z)?.Formula.Id == mixture.Id, "足元に薬を撒く");
        Key(Keys.X); Key(Keys.Enter);
        AlchemyChecks.Check(rows[0].Name.Contains(mixture.Name) && rows[0].Text.Contains("滞在判定まで"), "滞在中の観察");
        Frame("Residue");
    }
}
