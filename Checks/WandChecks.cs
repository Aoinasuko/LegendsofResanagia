namespace Resanagia;

internal static class WandChecks
{
    internal static void Check(bool ok, string reason)
    {
        if (!ok) throw new InvalidOperationException("魔法杖 / " + reason);
    }

    public static void Run()
    {
        var xml = XmlData.Root("Wands.xml", "Wands");
        xml.Elements().First().SetAttributeValue("material", "invalid-crystal");
        bool rejected = false;
        try { Wands.Read(xml); }
        catch (InvalidDataException) { rejected = true; }
        Check(rejected, "未定義の触媒");
        var g = new Game { Seed = 274021 };
        WorldGen.Generate(g);
        Society.Generate(g);
        var mage = g.Actors.Single(a => a.SiteId == g.Sites[0].Id && a.Facility == Facility.Magic && Markets.Fixed(a));
        var shelf = Markets.Stock(g, mage).ToList();
        var wands = g.Ground.Concat(g.Ground.SelectMany(i => i.Contents)).Where(i => i.Kind == Kind.Wand).ToArray();
        Check(wands.Any(w => Markets.Unpaid(w)) && wands.Any(w => !Markets.Unpaid(w)) &&
            wands.DistinctBy(w => w.MaterialId).Count() > 1 && wands.DistinctBy(w => w.CatalystId).Count() > 1 &&
            wands.DistinctBy(w => w.Effect).Count() > 1 && wands.All(w => w.MaxCharges >= 2 && w.Charges == w.MaxCharges &&
                w.Weight > 0 && w.Formula is { Spell: true } f && Discipline.Spell(g, w.Effect)?.Id == f.Id),
            "店と宝箱の軸、触媒、歴史上の呪文");
        var wand = shelf.First(i => i.Kind == Kind.Wand);
        var p = g.Player;
        p.Id = g.Id();
        (p.X, p.Y, p.Z, p.Gold) = (wand.X, wand.Y, wand.Z, 10000);
        Check(Society.Pickup(g, wand) && !Society.Use(g, wand) && wand.Charges == wand.MaxCharges &&
            Society.Pay(g, mage, wand), "会計前に使えない");
        wand.Identified = false;
        Check(!wand.NameKnown && !Society.Describe(wand).Contains(wand.Effect) &&
            Society.Identify(g, wand, false) && Society.Describe(wand).Contains("触媒"), "鑑定");
        var book = shelf.First(i => i.Kind == Kind.Book && i.Effect == Wands.ChargeSpell);
        Check(Society.Pickup(g, book) && Society.Pay(g, mage, book) &&
            (book.Identified || Society.Identify(g, book, false)) && Society.Use(g, book) &&
            p.Skills.Contains(Wands.ChargeSpell), "魔力充填の習得");
        wand.Charges = 0;
        p.Mp = 0;
        p.HasVitality = false;
        Check(!Society.Cast(g, Wands.ChargeSpell) && wand.Charges == 0 && p.Mp == 0, "全体HPがなく MP 不足なら充填できない");
        p.HasVitality = true;
        p.Mp = 20;
        int expected = Math.Min(wand.MaxCharges, Wands.Recovery(p, book.Power));
        Check(Society.Cast(g, Wands.ChargeSpell) && wand.Charges == expected && p.Mp == 16, "詠唱で補充");
        var scroll = Spellcraft.Make(g, Wands.ChargeSpell, Kind.Scroll, 99);
        p.Bag.Add(scroll);
        wand.Charges = 0;
        Check(Society.Use(g, scroll) && wand.Charges == wand.MaxCharges && !p.Bag.Contains(scroll) && p.Mp == 16 &&
            !Wands.Recharge(g, p, wand) && p.Mp == 16, "巻物・過充填防止");
        wand.Charges = 1;
        int paid = Wands.Price(wand), till = mage.Gold;
        p.Gold = paid - 1;
        Check(!Wands.Recharge(g, p, wand, mage: mage) && wand.Charges == 1 && p.Gold == paid - 1, "代金不足");
        p.Gold = paid;
        mage.Sleep = 1;
        Check(!Wands.Recharge(g, p, wand, mage: mage) && p.Gold == paid, "休業中");
        mage.Sleep = 0;
        Check(Wands.Recharge(g, p, wand, mage: mage) && p.Gold == 0 && mage.Gold == till + paid &&
            wand.Charges == wand.MaxCharges, "魔術師への依頼");
        Exercise();
    }

    static void Exercise()
    {
        var g = new Game { Seed = 410, Year = 99, State = 1 };
        var p = g.Player;
        p.Id = g.Id();
        p.X = p.Y = 50;
        g.Sites.Add(new() { Id = g.Id(), Kind = SiteKind.Village, X = 50, Y = 50 });
        p.Mp = 0;
        for (int x = 49; x <= 55; x++)
            for (int y = 49; y <= 51; y++)
                g.Surface[Game.Index(x, y, 0)] = new() { Terrain = Terrain.Floor };
        var spell = new Formula("wand-test", "影の鱗", 87, 0, "", "", [new(Essence.Poison, 3, 100)], "",
            true, true, 7, 4, 0, Shape.発射物);
        g.Formulas.AddRange([spell, spell with { Year = 100, Id = "future" }]);
        var wand = Wands.Make(g, new Random(71), 50);
        p.Bag.Add(wand);
        p.Bag.Add(wand.MakeCopy(g.Id(), true));
        int initial = wand.Charges;
        Check(Inventory.Count(p.Bag) == 2 && !Society.Use(g, wand) && wand.Charges == initial, "個体別の残り回数と射程");
        var target = new Actor { Id = g.Id(), Role = Role.Monster, X = 53, Y = 50, Hostile = true, Mp = 0 };
        g.Actors.Add(target);
        g.At(52, 50).Terrain = Terrain.Wall;
        Check(!Arcana.CastAt(g, p, spell, 53, 50, wand) && wand.Charges == initial, "遮蔽時に未消費");
        g.At(52, 50).Terrain = Terrain.Floor;
        Check(Society.Use(g, wand) && wand.Charges == initial - 1 && target.Poison > 0 &&
            p.Mp == 0 && !p.Skills.Contains(spell.Name) && p.Bag.Contains(wand), "MP も習得も不要");
        g.State = 10;
        int venom = target.Poison;
        Check(Society.Use(g, wand) && target.Poison == venom && wand.Charges == initial - 2, "外れても使用回数を引く");
        wand.Charges = 0;
        Check(!Society.Use(g, wand) && p.Bag.Contains(wand) && p.Bag[1].Charges == initial, "空の杖と同型の満充填品");
        p.Bag.Remove(wand);
        target.Bag.Add(wand);
        wand.Charges = 2;
        g.State = 1;
        Check(Arcana.CastAt(g, target, spell, p.X, p.Y, wand) && target.Mp == 0 &&
            wand.Charges == 1 && target.Bag.Contains(wand) && p.Poison > 0, "NPC の発動");
        var path = Path.Combine(Path.GetTempPath(), $"wand-{Guid.NewGuid():N}.lor");
        try
        {
            var save = new Store(path);
            save.Save(g);
            var loaded = save.Load();
            var owner = loaded.Actors.Single();
            var saved = owner.Bag.Single();
            Check(saved.Charges == 1 && saved.MaxCharges == initial && saved.MaterialId == wand.MaterialId &&
                saved.CatalystId == wand.CatalystId && saved.Formula?.Id == spell.Id &&
                Arcana.CastAt(loaded, owner, saved.Formula, p.X, p.Y, saved) &&
                saved.Charges == 0 && owner.Bag.Contains(saved), "術式、残量、触媒の保存と再開");
        }
        finally { File.Delete(path); File.Delete(path + ".tmp"); }
    }
}

internal sealed partial class Adventure
{
    internal void CheckWands(string folder, bool preview)
    {
        g = store.Load(); active = true; page = Page.Play;
        var rng = new Random(803);
        var wand = Wands.Make(g, rng);
        P.Bag.Add(wand);
        void Select(string name)
        {
            int index = rows.FindIndex(r => r.Name.Contains(name));
            WandChecks.Check(page == Page.List && index >= 0, title + " に " + name + " がない");
            Key(Keys.Home);
            for (int n = 0; n < index; n++) Key(Keys.Down);
            Key(Keys.Enter);
        }
        Key(Keys.I); Select(wand.Label);
        WandChecks.Check(rows[0].Text.Contains("触媒") && rows[0].Text.Contains("軸"), "魔法杖の操作");
        if (preview)
        {
            var grid = new Grid();
            Draw(grid);
            using var display = new Display(10);
            display.Render(grid);
            display.Image.Save(Path.Combine(folder, "Wands.png"), System.Drawing.Imaging.ImageFormat.Png);
        }
        long turn = g.Turn;
        Key(Keys.Enter);
        WandChecks.Check(page == Page.Aim && aiming.Item == wand, "照準");
        Key(Keys.Escape);
        WandChecks.Check(page == Page.List && wand.Charges == wand.MaxCharges && g.Turn == turn, "取消");
        Key(Keys.Escape); Key(Keys.Escape);
        var book = Spellcraft.Make(g, Wands.ChargeSpell, Kind.Book, 1);
        P.Bag.Add(book);
        Key(Keys.I); Select(book.Name); Select("読む");
        wand.Charges = 0;
        Key(Keys.K); Select(Wands.ChargeSpell);
        WandChecks.Check(title.Contains("魔力充填"), "充填対象の選択");
        Select(wand.Label);
        WandChecks.Check(page == Page.Play && wand.Charges > 0, "キーボードから詠唱");
        wand.Charges = 0;
        var mage = g.Actors.First(a => a.SiteId == g.Sites[0].Id && a.Facility == Facility.Magic && Markets.Fixed(a));
        (P.X, P.Y, P.Z, P.Gold) = (mage.Shop!.X, mage.Shop.Y, mage.Shop.Z, 300);
        int price = Wands.Price(wand);
        Key(Keys.T);
        if (title == "話しかける相手") Select(mage.Name);
        Select("魔法杖の充填"); Select(wand.Label);
        WandChecks.Check(page == Page.Play && P.Gold == 300 - price && wand.Charges == wand.MaxCharges, "店頭での充填");
    }
}
