namespace Resanagia;

internal static class SharingChecks
{
    const int X = 50025, Y = 50025;
    internal static void Check(bool ok, string message)
    {
        if (!ok) throw new InvalidOperationException("共有収納 / " + message);
    }

    internal static Item Craft(Game g, string id)
    {
        var p = g.Player;
        var plan = Workshop.Plans[id];
        p.Blueprints.Add(plan.Lesson);
        var bench = plan.Bench.Create(g);
        (bench.X, bench.Y, bench.Z) = (p.X, p.Y, p.Z);
        g.Ground.Add(bench);
        foreach (var cost in plan.Costs)
            for (int j = 0; j < cost.Amount; j++) p.Bag.Add(cost.Part.Create(g));
        Check(Smithing.Craft(g, id), id + "の製作");
        g.Ground.Remove(bench);
        var box = p.Bag.Last();
        Check(box.BaseId == id && box.BuilderId == p.Id && !box.Shared && Sharing.Owned(g, box),
            id + "の製作者と初期状態");
        return box;
    }

    internal static Furnishing Rack(Game g)
    {
        var plan = Construction.Plans["rack"];
        g.Player.Blueprints.Add(plan.Lesson);
        for (int j = 0; j < plan.Units; j++) g.Player.Bag.Add(Workshop.Parts["cedar"].Create(g));
        Check(Construction.Build(g, plan.Id, "cedar", X, Y + 1), "防具立ての製作 " + g.Messages.LastOrDefault());
        var rack = Construction.At(g, X, Y + 1, 0)!;
        Check(rack.BuilderId == g.Player.Id && !rack.Shared && Sharing.Owned(g, rack), "防具立ての所有権");
        return rack;
    }

    internal static void Clearing(Game g)
    {
        (g.Player.X, g.Player.Y, g.Player.Z) = (X, Y, 0);
        ConstructionChecks.Clearing(g, X, Y);
    }

    public static void Run()
    {
        var g = new Game { Year = 501, Seed = 317 };
        var p = g.Player;
        p.Id = g.Id(); p.Name = "レナ"; p.Species = "人間";
        var town = new Site { Id = g.Id(), Kind = SiteKind.Village, X = X, Y = Y, PlayerFounded = true };
        g.Sites.Add(town);
        Flora.Generate(g);
        Clearing(g);
        ConstructionChecks.Clearing(g, X + 3, Y);
        g.At(X, Y).SiteId = town.Id;
        var bag = Craft(g, "bag");
        foreach (var id in new[] { "dryBag", "box", "chest" })
        {
            var work = Craft(g, id);
            Check(Sharing.Toggle(g, work) && work.Shared && Sharing.Toggle(g, work) && !work.Shared, "切り替え " + id);
        }
        var bought = ItemDefinitions.Supply(g, "bag");
        p.Bag.Add(bought);
        Check(!Sharing.Toggle(g, bought) && !bought.Shared, "購入品は共有不可");
        var rack = Rack(g);
        var original = p.Id;
        p.Id = g.Id();
        Check(!Sharing.Toggle(g, bag) && !Sharing.Toggle(g, rack), "別の旅人は共有設定を変更できない");
        p.Id = original;

        var ally = new Actor
        {
            Id = g.Id(),
            Name = "リカ",
            Role = Role.Resident,
            Companion = true,
            Species = "人間",
            Age = "28",
            Wits = Intellect.人間並み,
            X = X + 1,
            Y = Y,
            HomeX = X + 1,
            HomeY = Y
        };
        g.Actors.Add(ally);
        Item Put(string id)
        {
            var i = ItemDefinitions.Supply(g, id);
            p.Bag.Add(i);
            Check(Society.StoreIn(g, bag, i), id + "を収納");
            return i;
        }
        ally.Hunger = 33;
        var ration = Put("rations");
        Sim.Tick(g);
        Check(bag.Contents.Contains(ration) && !Sharing.Sources(g).Any(), "非共有の鞄は仲間も開けない");
        Check(Sharing.Toggle(g, bag), "携行品を共有");
        var held = Sharing.Sources(g).Single();
        Check(Sharing.Choose(g, ally, held) == ration, "近くの仲間は携行品から取れる");
        bag.ShopId = 99;
        Check(!Sharing.Toggle(g, bag) && !Sharing.Take(g, ally, held, ration), "店の棚に出された自作品は共有不可");
        bag.ShopId = 0;
        p.Id = g.Id();
        Check(!Sharing.Take(g, ally, held, ration), "世代交代後は先代の共有許可を流用しない");
        p.Id = original;
        ally.Hostile = true;
        Check(!Sharing.Take(g, ally, held, ration), "敵対時");
        ally.Hostile = false; ally.Sleep = 2;
        Check(!Sharing.Take(g, ally, held, ration), "睡眠時");
        ally.Sleep = 0; ally.Z = -1;
        Check(!Sharing.Take(g, ally, held, ration), "別階");
        ally.Z = 0; ally.CustodyState = Custody.Cell;
        Check(!Sharing.Take(g, ally, held, ration), "拘束中");
        ally.CustodyState = Custody.Free;
        Check(Sharing.Toggle(g, bag) && !Sharing.Take(g, ally, held, ration) && Sharing.Toggle(g, bag),
            "判断後に非共有になった場合も再確認");
        Sim.Tick(g);
        Check(bag.Contents.Count == 0 && !ally.Bag.Contains(ration) && ally.Hunger > 33, "携行中の鞄から食べる");

        ally.Hp[2] = 4;
        var medicine = Put("healing");
        medicine.Identified = false;
        Check(!Sharing.Take(g, ally, held, medicine), "未鑑定品を保護");
        medicine.Identified = true;
        Sim.Tick(g);
        Check(ally.Bag.Single() == medicine && !bag.Contents.Contains(medicine), "薬を複製しない");
        Sim.Tick(g);
        Check(!ally.Bag.Contains(medicine) && ally.Hp[2] > 4, "次の行動で薬を使う");

        var scroll = Put("fireScroll");
        Check(Society.Drop(g, bag) && bag.Shared, "地面に置いた後も共有");
        var ground = Sharing.Sources(g).Single();
        ally.Companion = false;
        Check(!Sharing.Take(g, ally, ground, scroll), "通行人は利用不可");
        ally.SiteId = town.Id + 1;
        Check(!Sharing.Take(g, ally, ground, scroll), "他の村から来た住民は利用不可");
        ally.SiteId = town.Id;
        town.PlayerFounded = false;
        Check(!Sharing.Take(g, ally, ground, scroll), "他の街の住民は利用不可");
        town.PlayerFounded = true;
        town.Warning = new(p.Id, town.Id, ally.Id);
        Check(!Sharing.Take(g, ally, ground, scroll), "手配中の集落は利用を拒否");
        town.Warning = null;
        g.At(X, Y).SiteId = 0;
        Check(!Sharing.Take(g, ally, ground, scroll), "村外の鞄は住民に貸さない");
        g.At(X, Y).SiteId = town.Id;
        ally.X = X + 4;
        Check(!Sharing.Take(g, ally, ground, scroll), "離れた箱から直接持ち出せない");
        p.X = X - 1;
        Check(!Sharing.Toggle(g, bag), "地面の容器は足元でのみ切り替え");
        for (int i = 0; i < 6 && !ally.Bag.Contains(scroll); i++) Sim.Tick(g);
        Check(ally.Distance(X, Y, 0) <= 1 && ally.Bag.Single() == scroll && bag.Contents.Count == 0,
            "開拓村の住民が歩いて地面の鞄から巻物を取る");

        p.X = X;
        var book = Put("lightBook");
        Sim.Tick(g);
        Check(bag.Contents.Contains(book) && book.ReadCount == 1 && ally.Skills.Contains(book.Effect) &&
            ally.SpellRanks[book.Effect] == book.Power && !Sharing.Take(g, ally, ground, book) &&
            SpellStock.Remaining(ally, book.Effect) == null, "住民が本を一度だけ読み、残りを共有");
        var reader = new Actor
        {
            Id = g.Id(),
            Role = Role.Resident,
            Companion = true,
            Species = "人間",
            Age = "33",
            Wits = Intellect.人間並み,
            X = X,
            Y = Y + 1
        };
        book.ReadCount = book.MaxReads - 1;
        Check(Sharing.Take(g, reader, ground, book) && reader.Skills.Contains(book.Effect) &&
            book.ReadsLeft == 0 && !bag.Contents.Contains(book), "最後の一回を別の仲間が読んで本が崩れる");
        g.Formulas.Add(new("test-shared", "火球", 500, town.Id, "", "",
            [new(Essence.Blast, 10, 100)], "", true, true, 5, 5, 1, Shape.発射物));
        var wand = Put("wand");
        int remaining = --wand.Charges;
        ally.Wits = Intellect.低い;
        Check(!Sharing.Take(g, ally, ground, wand), "低い賢さでは魔法杖は持ち出さない");
        ally.Wits = Intellect.人間並み;
        Sim.Tick(g);
        Check(ally.Bag.Contains(wand) && !bag.Contents.Contains(wand) && wand.Charges == remaining, "杖の残量もそのまま");
        Check(Sharing.Toggle(g, bag) && !bag.Shared && ally.Bag.Contains(scroll), "返却の強制はしない");

        Item Piece(string id, int power)
        {
            var def = ItemDefinitions.All[id];
            var item = def.Create(g, def.Materials[0]);
            item.Power = power;
            return item;
        }
        ally.X = X + 1; ally.Y = Y;
        var old = ally.Armor = Piece("armor", 1);
        var spare = Piece("armor", 9);
        p.Bag.Add(spare);
        Check(Construction.Hang(g, rack, spare), "防具を掛ける");
        g.At(rack.X, rack.Y).SiteId = town.Id;
        Sim.Tick(g);
        Check(ally.Armor == old && rack.Suits.Values.Single() == spare && Sharing.Toggle(g, rack), "防具立ては初期非共有");
        Sim.Tick(g);
        Check(ally.Armor == spare && rack.Suits.Values.Single() == old, "防具立てとの交換で現物を保持");
        var shield = Piece("shield", 8);
        p.Bag.Add(shield);
        Check(Construction.Hang(g, rack, shield), "追加の盾を掛ける");
        ally.Weapon = Piece("bow", 10);
        Sim.Tick(g);
        Check(rack.Suits[WearSlot.Shield] == shield && Gear.At(ally, WearSlot.Shield) == null &&
            Construction.Take(g, rack, WearSlot.Shield), "弓を持つ仲間が盾を取らない");
        var sword = Piece("sword", 12);
        var prior = ally.Weapon = Piece("sword", 3);
        p.Bag.Add(sword);
        Check(Society.StoreIn(g, bag, sword) && Sharing.Toggle(g, bag), "地面の鞄に剣を収納して共有");
        Sim.Tick(g);
        Check(ally.Weapon == sword && bag.Contents.Single() == prior && ally.Armor == spare,
            "古い剣は鞄に戻り、弱い防具とは取り替えない");

        string path = Path.Combine(Path.GetTempPath(), $"resanagia-sharing-{Guid.NewGuid():N}.lor");
        try
        {
            var save = new Store(path);
            save.Save(g);
            var restored = save.Load();
            var box = restored.Ground.Single(i => i.Id == bag.Id);
            var stand = Construction.At(restored, rack.X, rack.Y, rack.Z)!;
            var user = restored.Actors.Single(a => a.Id == ally.Id);
            Check(Sharing.Owned(restored, box) && Sharing.Owned(restored, stand) && box.Shared && stand.Shared &&
                box.Contents.Single().Id == prior.Id && stand.Suits.Values.Single().Id == old.Id &&
                user.Armor?.Id == spare.Id && user.Weapon?.Id == sword.Id &&
                user.Bag.Single(i => i.Id == wand.Id).Charges == remaining, "権限、装備、杖の残量を保存・再開");
        }
        finally { File.Delete(path); }
    }
}

internal sealed partial class Adventure
{
    internal void CheckSharing(string folder, bool preview)
    {
        g = store.Load(); active = true; page = Page.Play;
        SharingChecks.Clearing(g);
        var bag = SharingChecks.Craft(g, "bag");
        var rack = SharingChecks.Rack(g);
        P.Bag.Add(ItemDefinitions.Supply(g, "rations"));
        SharingChecks.Check(Society.StoreIn(g, bag, P.Bag.Last()), "共有画面の収納");
        void Select(string name, bool enter = true)
        {
            int index = rows.FindIndex(r => r.Name.Contains(name));
            SharingChecks.Check(page == Page.List && index >= 0, title + " に " + name + " がない");
            Key(Keys.Home);
            for (int i = 0; i < index; i++) Key(Keys.Down);
            if (enter) Key(Keys.Enter);
        }
        Key(Keys.I); Select(bag.Label); Select("共有する");
        SharingChecks.Check(bag.Shared && page == Page.Play, "携行品の共有操作");
        Key(Keys.I); Select(bag.Label); Select("地面に置く");
        Key(Keys.G); Select("開く"); Select("非共有に戻す", false);
        if (preview)
        {
            var grid = new Grid();
            Draw(grid);
            using var display = new Display(10);
            display.Render(grid);
            display.Image.Save(Path.Combine(folder, "Sharing.png"), System.Drawing.Imaging.ImageFormat.Png);
        }
        Key(Keys.Enter);
        SharingChecks.Check(!bag.Shared && page == Page.Play, "足元の共有解除操作");
        Key(Keys.D2); Select("設置済"); Select("共有する");
        SharingChecks.Check(rack.Shared && page == Page.Play, "防具立ての共有操作");
    }
}
