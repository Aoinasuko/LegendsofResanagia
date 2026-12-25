namespace Resanagia;

internal static class ArcanaChecks
{
    public static void Check(bool ok, string reason)
    {
        if (!ok) throw new InvalidOperationException("術の伝承 / " + reason);
    }

    public static void Run()
    {
        var g = new Game { Seed = 2128 };
        WorldGen.Generate(g);
        Society.Generate(g);
        var p = g.Player;
        p.ActionUses["読書"] = 600; // Exercise orders and binding even for a difficult historical spell.
        p.Gold = 10000;
        p.Id = g.Id();
        var home = g.Sites[0];
        (p.X, p.Y) = (home.X, home.Y);
        var branch = Guilds.Branches(g, home).First(b => Guilds.Rules[b.Guild].Service == GuildService.Magic);
        var studies = Discipline.Spells(g).ToList();
        Check(studies.Count > 1 && studies.All(f => !SkillDefinitions.All.Any(s => s.Id == f.Name) &&
            Guilds.Catalogue(g).Contains(f.Name) && Arcana.Skill(f).Id == f.Name), "世界ごとに独立した目録");
        Check(branch.Goods.Count(i => i.Formula is { Spell: true }) >= Math.Min(10, studies.Count) &&
            branch.Goods.Count == Guilds.Rules[branch.Guild].Stock, "生成術を中心に仕入れる");

        var mage = g.Actors.First(a => Markets.Fixed(a) && a.Facility == Facility.Magic && a.SiteId == home.Id);
        var stocked = Markets.Stock(g, mage).First(i => i.Kind == Kind.Book && i.Formula is { Spell: true } &&
            mage.SpellRanks.GetValueOrDefault(i.Effect) == i.Power);
        Check(mage.Skills.Contains(stocked.Effect) && mage.SpellRanks[stocked.Effect] == stocked.Power &&
            Markets.Stock(g, mage).Any(i => i.Kind == Kind.Scroll && i.Effect == stocked.Effect &&
                i.Formula?.Id == stocked.Formula!.Id), "店主の専門と本・巻物の対");
        var spell = studies.First(s => s.Offensive);
        Check(Guilds.Order(g, branch, spell.Name, Kind.Book), "新術を取り寄せる");
        g.Day += branch.Delivery - Markets.Date(g);
        Guilds.Advance(g);
        var book = branch.Goods.Single(i => i.Effect == spell.Name);
        Check(book.Formula?.Id == spell.Id && Guilds.Buy(g, branch, book) && Society.Use(g, book) &&
            Talents.Cost(p, spell.Name) == spell.Cost && p.Skills.Contains(spell.Name), "入荷・購入・習得");
        (p.X, p.Y) = (mage.Shop!.X, mage.Shop.Y);
        var costs = Workshop.Plans["Scroll-灯明"].Costs;
        foreach (var cost in costs)
            for (int j = 0; j < cost.Amount; j++) p.Bag.Add(cost.Part.Create(g));
        Check(Smithing.Craft(g, "Scroll-" + spell.Name) && p.Bag.Last().Formula?.Id == spell.Id, "既習の新術を製本");

        Effects();
        Collateral();
        Shapes();
    }

    static void Shapes()
    {
        var g = new Game { Year = 100, Seed = 813 };
        var p = g.Player;
        p.X = p.Y = 30; p.Id = g.Id(); p.Mp = 80;
        for (int x = 27; x <= 38; x++)
            for (int y = 27; y <= 35; y++)
                g.Surface[Game.Index(x, y, 0)] = new() { Terrain = Terrain.Floor };
        Actor Add(int x, int y)
        {
            var a = new Actor { X = x, Y = y, Id = g.Id(), Hostile = true, Role = Role.Monster };
            g.Actors.Add(a); return a;
        }
        Formula Make(Shape form, int range, int radius = 0, int duration = 0)
        {
            string name = "検証の" + form;
            var f = new Formula(name, name, 10, 0, "", "", [new(Essence.Poison, 3, 100)], "", true,
                true, 4, range, radius, form, duration);
            g.Formulas.Add(f); p.Skills.Add(name);
            return f;
        }
        var front = Add(31, 30);
        var rear = Add(33, 30);
        var behind = Add(34, 30);
        var blocked = Add(36, 30);
        var side = Add(31, 31);
        var below = Add(32, 30); below.Z = -1;
        g.At(35, 30).Terrain = Terrain.Wall;
        var dart = Make(Shape.発射物, 6);
        var beam = Make(Shape.光線, 6);
        var touch = Make(Shape.接触, 1);
        var pulse = Make(Shape.自己中心, 0, 1);
        var trap = Make(Shape.罠, 4, 1, 6);
        var mist = Make(Shape.霧, 4, 1, 6);
        g.State = 1;
        Check(!Arcana.Cast(g, p, blocked, dart) && !Arcana.Cast(g, p, below, dart) &&
            Arcana.Cast(g, p, rear, dart) && front.Poison == 4 && rear.Poison == 0, "発射物は手前の生物に命中");
        g.State = 1;
        Check(Arcana.Cast(g, p, rear, beam) && front.Poison == 8 && rear.Poison == 4 && behind.Poison == 4 &&
            blocked.Poison + side.Poison + below.Poison == 0 && p.SpellUses[beam.Name] == 1, "光線は標的の奥まで直進し壁で止まる");
        g.State = 1;
        Check(!Arcana.Cast(g, p, rear, touch) && Arcana.Cast(g, p, side, touch) && side.Poison == 4, "接触は隣接時に限定");
        Check(Arcana.Cast(g, p, null, pulse) && p.Poison == 0 && front.Poison == 12 && side.Poison == 8 &&
            rear.Poison == 4, "自己中心の攻撃術は近くの敵だけに届く");
        g.At(29, 30).Terrain = Terrain.Chasm;
        Check(!Arcana.CastAt(g, p, trap, 29, 30) && Arcana.CastAt(g, p, trap, 33, 31) &&
            g.Fields.Single().Armed && rear.Poison == 4, "罠は地面に置ける。隣の敵では発動しない");
        rear.Y = 31; Discipline.Cross(g, rear);
        Check(!g.Fields.Single().Armed && rear.Poison == 8 && behind.Poison == 8, "罠を踏むと周囲にも発動");
        Check(Arcana.CastAt(g, p, mist, 29, 33) && p.Mp == 56, "無人の地面に霧を設置できる");
        var arriving = Add(28, 33); Discipline.Cross(g, arriving);
        Check(arriving.Poison == 4 && p.SpellUses[mist.Name] == 1, "遅れて入った敵への霧の効能");

        var lingering = dart with
        {
            Duration = 5,
            Effects = [new(Essence.Poison, 3, 100),
            new(Essence.Paralysis, 2, 100, Delivery.魔力波, Trigger.滞在)]
        };
        g.State = 1;
        Check(Arcana.Cast(g, p, behind, lingering) && front.Poison == 16 && front.NervePoison == 0,
            "着弾時の効能だけを一度適用");
        g.Turn += 2; Discipline.Tick(g);
        Check(front.NervePoison == 3 && front.Poison == 16 && behind.NervePoison == 0,
            "滞在効果は狙った場所でなく実際の着弾点に残る");
        var afterglow = beam with { Duration = 4, Effects = lingering.Effects };
        g.State = 1;
        Check(Arcana.Cast(g, p, front, afterglow) &&
            g.Fields.Where(r => r.Formula == afterglow).Select(r => r.X).Order().SequenceEqual([31, 32, 33, 34]),
            "光線の残留は照準の先まで光路全体に続く");
        g.Turn += 2; Discipline.Tick(g);
        Check(behind.NervePoison == 3 && blocked.NervePoison == 0 && below.NervePoison == 0,
            "光路に留まった相手だけが次の効能を受ける");
        front.Mp = 12; front.Skills.Add(beam.Name);
        g.State = 1;
        Check(Arcana.Cast(g, front, p, beam) && p.Poison == 4 && front.Mp == 8, "NPC も同じ形態で発動");
        side.Companion = true; side.Hostile = false; side.Hp[2] = 1;
        var aid = touch with { Offensive = false, Effects = [new(Essence.Heal, 2, 100)] };
        Check(Arcana.Cast(g, p, side, aid) && side.Hp[2] == 4, "仲間を選んで接触治療");
    }

    static void Collateral()
    {
        var g = new Game { Seed = 403, Year = 20, State = 1 };
        var p = g.Player;
        p.X = p.Y = 31; p.Id = g.Id(); p.Hp[1] = 1;
        var site = new Site { Id = g.Id(), Kind = SiteKind.Town, X = 31, Y = 31 };
        g.Sites.Add(site);
        for (int x = 30; x <= 35; ++x)
            for (int y = 30; y <= 33; ++y)
                g.Surface[Game.Index(x, y, 0)] = new() { Terrain = Terrain.Floor };
        Actor Add(Role role, int x, int y)
        {
            var a = new Actor { Id = g.Id(), X = x, Y = y, Role = role, SiteId = site.Id };
            g.Actors.Add(a); return a;
        }
        var foe = Add(Role.Monster, 32, 31); foe.Hostile = true; foe.Hp[1] = 1;
        var ally = Add(Role.Recruit, 32, 32); ally.Companion = true; ally.Hp[1] = 1;
        var local = Add(Role.Resident, 33, 31);
        var guard = Add(Role.Guard, 35, 31);
        var below = Add(Role.Resident, 32, 31); below.Z = -1;
        var blast = new Formula("explosion", "爆煙の柱", 10, site.Id, "", "",
            [new(Essence.Blast, 7, 100)], "", true, true, 6, 4, 0);
        g.Formulas.Add(blast);
        var scroll = Spellcraft.Make(g, blast.Name, Kind.Scroll, 1);
        p.Bag.Add(scroll);
        Check(Society.Use(g, scroll) && !foe.Alive && !ally.Alive && !p.Alive, "爆発は術者と仲間も巻き込む");
        Check(!p.Bag.Contains(scroll) && !g.Ground.Contains(scroll) && p.SpellUses[blast.Name] == 1,
            "致死的な詠唱でも使用済み巻物は遺品に残らない");
        Check(local.Hp[1] == 36 && local.Hostile && guard.Hostile && guard.Hp[1] == 40 &&
              below.Hp[1] == 40 && !below.Hostile, "市民への誤爆と衛兵の反応・別階の住民");
    }

    static void Effects()
    {
        var g = new Game { Year = 300, Seed = 5187 };
        var p = g.Player;
        p.Id = g.Id();
        p.X = p.Y = 31;
        p.Species = "エルフ";
        g.Sites.Add(new Site { Id = g.Id(), X = 31, Y = 31, Kind = SiteKind.Village });
        for (int x = 30; x <= 38; ++x)
            for (int y = 30; y <= 34; ++y)
                g.Surface[Game.Index(x, y, 0)] = new() { Terrain = Terrain.Floor };
        Actor Add(int x, int y, bool friendly = false)
        {
            var a = new Actor { Id = g.Id(), X = x, Y = y, Hostile = !friendly, Companion = friendly, Role = Role.Monster };
            g.Actors.Add(a);
            return a;
        }
        var attack = new Formula("sting", "白露の棘", 291, g.Sites[0].Id, "", "",
            [new(Essence.Poison, 5, 100), new(Essence.Paralysis, 2, 100)], "", true, true, 7, 4, 2);
        var cure = new Formula("salve", "月の雫", 293, g.Sites[0].Id, "", "",
            [new(Essence.Heal, 4, 100), new(Essence.Antidote, 1, 100)], "", true, false, 6, 0, 3);
        g.Formulas.AddRange([attack, cure, attack with { Name = "未来の術", Id = "future", Year = 301 }]);
        Check(!Guilds.Catalogue(g).Contains("未来の術"), "未来の術を未公開にする");
        var scroll = Spellcraft.Make(g, attack.Name, Kind.Scroll, 2);
        var book = Spellcraft.Make(g, attack.Name, Kind.Book, 3);
        p.Bag.AddRange([scroll, book]);
        Check(!Society.Use(g, scroll) && p.Bag.Contains(scroll) && p.SpellUses.Count == 0, "標的なしで消費しない");
        var first = Add(34, 31);
        var next = Add(34, 32);
        var hidden = Add(36, 31);
        var otherFloor = Add(34, 32);
        otherFloor.Z = -1;
        var friend = Add(33, 32, true);
        g.At(35, 31).Terrain = Terrain.Wall;
        g.State = 1;
        Check(Society.Use(g, scroll) && !p.Bag.Contains(scroll) && !p.Skills.Contains(attack.Name) && p.Mp == 20 &&
            p.SpellUses[attack.Name] == 1 && first.Poison == 7 && next.Poison == 7 && first.NervePoison == 4 &&
            hidden.Poison == 0 && otherFloor.Poison == 0 && friend.Poison == 0, "巻物・複合効果・範囲・遮蔽・別階・仲間");
        Check(Society.Use(g, book) && !Spellcraft.Cast(g, otherFloor, attack.Name) && !Spellcraft.Cast(g, hidden, attack.Name) &&
            p.Mp == 20 && p.SpellUses[attack.Name] == 1, "射程と視界の確認");
        p.Mp = 1;
        p.HasVitality = false;
        Check(!Spellcraft.Cast(g, first, attack.Name) && p.Mp == 1 && p.SpellUses[attack.Name] == 1,
            "全体HPがない術者は不足分を補えない");
        p.HasVitality = true;
        g.State = 10; p.Mp = 20;
        Check(Spellcraft.Cast(g, first, attack.Name) && p.Mp == 13 && first.Poison == 7 &&
            p.SpellUses[attack.Name] == 2, "外れたときも MP と経験を一度処理する");
        next.Innate["魔法"] = 20; g.State = 1;
        Check(Spellcraft.Cast(g, first, attack.Name) && first.Poison == 15 && next.Poison == 7 &&
            p.SpellUses[attack.Name] == 3, "術者の原典と対象の魔法耐性");
        p.Hp[2] = friend.Hp[2] = 1;
        first.Hp[2] = 1;
        var healing = Spellcraft.Make(g, cure.Name, Kind.Book, 1);
        p.Bag.Add(healing);
        p.CareSlot = 2;
        Check(Society.Use(g, healing) && Talents.SpellLevel(p, cure.Name) == 3 && Society.Cast(g, cure.Name) &&
            p.Mp == 0 && p.Hp[2] == 13 && friend.Hp[2] == 7 && first.Hp[2] == 1 && p.SpellUses[cure.Name] == 1 &&
            !p.SpellUses.ContainsKey("治癒"), "血統の適性、個別の熟練、部位指定と範囲治療");
        first.Skills.Add(attack.Name); first.SpellRanks[attack.Name] = 2; g.State = 1;
        Check(Arcana.Cast(g, first, p, attack) && first.Mp == 13 && p.Poison == 7 && friend.Poison == 7,
            "魔術師も攻撃対象へ使える");
        string path = Path.Combine(Path.GetTempPath(), $"resanagia-arcana-{Guid.NewGuid():N}.lor");
        try
        {
            var store = new Store(path);
            store.Save(g);
            var saved = store.Load();
            Check(saved.Player.Skills.Contains(cure.Name) && Talents.SpellLevel(saved.Player, cure.Name) == 3 &&
                Talents.Cost(saved.Player, attack.Name) == 7 && saved.Player.SpellUses[attack.Name] == 3 &&
                saved.Player.SpellStocks[attack.Name] == p.SpellStocks[attack.Name] &&
                saved.Player.Bag.Single(i => i.Id == book.Id).ReadsLeft == book.MaxReads - 1 &&
                Discipline.Spell(saved, attack.Name)!.Effects.SequenceEqual(attack.Effects), "保存した術式と熟練・魔法書の残り回数の再開");
        }
        finally { File.Delete(path); File.Delete(path + ".tmp"); }
    }
}

internal sealed partial class Adventure
{
    internal void CheckArcana(string folder, bool preview)
    {
        g = store.Load(); active = true; page = Page.Play;
        P.ActionUses["読書"] = 600;
        var spells = Discipline.Spells(g).OrderByDescending(s => s.Form == Shape.霧)
            .ThenByDescending(s => s.Offensive).ThenByDescending(s => s.Radius).Take(5).ToList();
        foreach (var spell in spells)
        {
            var book = Spellcraft.Make(g, spell.Name, Kind.Book, 3);
            P.Bag.Add(book);
            ArcanaChecks.Check(Society.Use(g, book), "歴史上の魔法書を読む");
        }
        long turn = g.Turn;
        int mp = P.Mp;
        Key(Keys.K);
        Key(Keys.Home);
        int which = rows.FindIndex(r => r.Name.StartsWith(spells[0].Name));
        ArcanaChecks.Check(which >= 0, "術の一覧");
        for (int i = 0; i < which; i++) Key(Keys.Down);
        ArcanaChecks.Check(rows[cursor].Text.Contains("効能補正") && rows[cursor].Text.Contains("研究のもと"), "効能と来歴を表示");
        if (preview)
        {
            var grid = new Grid();
            Draw(grid);
            using var display = new Display(10);
            display.Render(grid);
            display.Image.Save(Path.Combine(folder, "Arcana.png"), System.Drawing.Imaging.ImageFormat.Png);
        }
        Key(Keys.Enter);
        ArcanaChecks.Check(page == Page.Aim && aiming.Formula == spells[0], "呪文の照準");
        Key(Keys.Home); Key(Keys.Right);
        ArcanaChecks.Check(lookX == P.X + 1 && lookY == P.Y, "照準の移動");
        if (preview)
        {
            var grid = new Grid();
            Draw(grid);
            using var display = new Display(10);
            display.Render(grid);
            display.Image.Save(Path.Combine(folder, "ArcaneAim.png"), System.Drawing.Imaging.ImageFormat.Png);
        }
        Key(Keys.Escape); Key(Keys.Escape);
        Key(Keys.N); Key(Keys.Tab); Key(Keys.Tab);
        ArcanaChecks.Check(rows.Any(r => r.Name.Contains(spells[0].Name)), "熟練の一覧");
        Key(Keys.Escape);
        var scroll = Spellcraft.Make(g, spells[0].Name, Kind.Scroll, 3);
        P.Bag.Add(scroll); ItemMenu(scroll, 0); Key(Keys.Enter); Key(Keys.Tab);
        ArcanaChecks.Check(page == Page.Aim && aiming.Item == scroll, "巻物からも照準を開ける");
        Key(Keys.Escape);
        var danger = Discipline.Potions(g).First(f => f.Effects.Any(d => Discipline.Harmful(d.Effect)));
        var vial = Discipline.Potion(danger, g.Year, 1, g.Id()); vial.Identified = true;
        P.Bag.Add(vial); ItemMenu(vial, 0);
        rows.First(r => r.Name.Contains("投げる")).Choose!();
        Key(Keys.Home); Key(Keys.Enter);
        ArcanaChecks.Check(page == Page.List && title.Contains("投げる"), "有害な薬を投げる前に確認");
        Key(Keys.Escape); Key(Keys.Escape); Key(Keys.Escape); Key(Keys.Escape);
        ArcanaChecks.Check(page == Page.Play && P.Bag.Contains(vial) && P.Bag.Contains(scroll) &&
            P.Mp == mp && turn == g.Turn, "取り消しで魔力、アイテム、時間を消費しない");
    }
}
