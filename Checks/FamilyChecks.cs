namespace Resanagia;

internal static class FamilyChecks
{
    internal static void Check(bool ok, string text)
    {
        if (!ok) throw new InvalidOperationException("家族 / " + text);
    }

    internal static Actor Mate(Game g, Actor p, string species)
    {
        var a = new Actor
        {
            Id = g.Id(),
            Name = "ユリエ",
            X = p.X + 1,
            Y = p.Y,
            Z = p.Z,
            Age = "28",
            HomeX = p.X + 1,
            HomeY = p.Y,
            HomeZ = p.Z,
            Description = "青い瞳、白い肌、白銀の髪。",
            Role = Role.Resident,
            Affinity = Family.Marriage
        };
        CreatureDefinitions.Playable.Single(r => r.Type.Name == species).Type.Apply(a);
        Family.Person(g, a);
        a.Sex = p.Sex == Sex.Male ? Sex.Female : Sex.Male;
        g.Actors.Add(a);
        return a;
    }

    public static void Run()
    {
        var g = new Game { Seed = 481, Year = 501, Day = 104 };
        var p = g.Player;
        p.Id = g.Id(); p.X = p.Y = 100; p.Age = "27"; p.Name = "リア";
        for (int x = 97; x <= 103; x++)
            for (int y = 97; y <= 103; y++)
                g.Surface[Game.Index(x, y, 0)] = new Tile { Terrain = Terrain.Floor };
        CreatureDefinitions.Playable.Single(r => r.Type.Name == "人間").Type.Apply(p);
        Family.Player(g, p, Sex.Female);
        Family.Generate(g);
        var elf = Mate(g, p, "エルフ");
        var slime = new Actor { Id = g.Id(), Species = "スライム" };
        Family.Wild(g, slime);
        Check(slime.Sex == Sex.Unknown && Family.Life("エルフ") > Family.Life("人間") &&
            Family.Life("フェアリー") > Family.Life("人間"), "性別なしと長寿");
        p.Age = "17";
        Check(!Family.Marry(g, elf), "未成年");
        p.Age = "27";
        elf.Affinity--;
        Check(!Family.Marry(g, elf), "親密度");
        elf.Affinity++;
        Check(Family.Marry(g, elf) && elf.SpouseId == p.Id && p.SpouseId == elf.Id, "婚姻");
        elf.Z++;
        Check(!Family.Together(g, elf), "異なる階");
        elf.Z--;
        Check(Family.Together(g, elf) && !Family.Together(g, elf) && Sim.Speed(p) == 95, "妊娠");
        void Advance(int days)
        {
            for (int i = 0; i < days; i++)
            {
                if (++g.Day == 120) { g.Day = 0; g.Year++; Family.Year(g); }
                Family.Day(g);
            }
        }
        Advance(15);
        Check(Sim.Speed(p) == 90 && Family.Evasion(p) == -5, "妊娠中期");
        Advance(29);
        Check(Sim.Speed(p) == 85 && Family.Evasion(p) == -10 && g.Actors.Count == 1, "妊娠後期");
        Advance(1);
        var child = g.Actors.Single(a => Family.SonOrDaughter(p, a));
        Check(p.Expected == null && p.DeliveryDay == 0 && Sim.Speed(p) == 100 && child.Age == "0" &&
            Family.Profile(child).Contains("赤ん坊"), "45日目に出産");
        Check(child.Parents!.Blood["人間"] == 0.5 && child.Parents.Blood["エルフ"] == 0.5 &&
            child.Attributes.SequenceEqual([9, 9, 11, 11, 11, 10]) && child.MaxMp == 29 && child.MinTemp == -12 && child.Id != elf.Id, "半分ずつ遺伝");
        Advance(15);
        Check(Family.Profile(child).Contains("子供") && child.Age == "1", "幼児");
        Advance(45);
        Check(Family.Profile(child).Contains("少年期") && Family.Child(child), "少年期");
        Advance(60);
        Check(child.Age == "13" && Family.Child(child), "誕生から1年");
        Advance(120 * 5);
        Check(child.Age == "18" && Family.Adult(child), "成人");
        elf.Dead = true;
        Family.OnDeath(g, elf);
        Check(p.SpouseId == 0 && !Family.Candidate(g, p, child), "死別後の近親婚禁止");
        var town = new Site { Id = g.Id(), X = p.X, Y = p.Y, Name = "桐見", Kind = SiteKind.Town };
        g.Sites.Add(town);
        foreach (var tile in g.Surface.Values) tile.SiteId = town.Id;
        var spouse = Mate(g, p, "人間");
        spouse.Role = Role.Merchant;
        spouse.SiteId = town.Id;
        spouse.Facility = Facility.Magic;
        spouse.Shop = new Shopfront { X = 100, Y = 101, NextDelivery = Markets.Date(g) + 6 };
        g.At(100, 101).ShelfId = spouse.Id;
        var goods = ItemDefinitions.Supply(g, "rations");
        Markets.Display(g, spouse, goods);
        Check(Family.Marry(g, spouse), "再婚");
        var due = new Item { ShopId = spouse.Id };
        p.Bag.Add(due);
        Check(!Family.TravelTogether(g, spouse), "精算前の店番は交代できない");
        p.Bag.Remove(due);
        Check(Family.TravelTogether(g, spouse) && spouse.Companion && spouse.Shop == null,
            "配偶者と旅に出る");
        var replacement = g.Actors.Single(Markets.Fixed);
        Check(replacement.Id == g.At(100, 101).ShelfId && replacement.Shop!.NextDelivery == Markets.Date(g) + 6 &&
            Markets.Stock(g, replacement).Single() == goods && goods.ShopId == replacement.Id, "棚・現物・入荷日の継承");
        Check(Family.TravelTogether(g, spouse) && !spouse.Companion && spouse.SiteId == town.Id &&
            spouse.SpouseId == p.Id, "同行中の伴侶の定住");

        var resident = Mate(g, p, "エルフ");
        var neighbor = Mate(g, p, "ノーム");
        resident.Name = "アスカ";
        neighbor.Name = "ルナ";
        resident.Y++; neighbor.Y--;
        resident.SiteId = neighbor.SiteId = town.Id;
        resident.Affinity = neighbor.Affinity = 5;
        resident.Sex = Sex.Male;
        neighbor.Sex = Sex.Female;
        resident.Bonds = new() { [neighbor.Id] = 100 };
        neighbor.Bonds = new() { [resident.Id] = 100 };
        Advance(30);
        Check(resident.SpouseId == neighbor.Id && neighbor.SpouseId == resident.Id, "住民同士の婚姻");
        for (int i = 0; i < 60 && neighbor.ChildCount == 0; i++) Advance(30);
        Check(g.Actors.Any(c => Family.SonOrDaughter(resident, c) && Family.SonOrDaughter(neighbor, c) &&
            !c.Companion), "住民同士の出産");
        resident.Lifespan = int.Parse(resident.Age) + 1;
        Advance(120);
        Check(!resident.Alive && neighbor.SpouseId != resident.Id, "寿命と生存者の婚姻関係");
    }
}

internal sealed partial class Adventure
{
    internal void CheckHeir(string folder, bool preview)
    {
        string temp = Path.Combine(Path.GetTempPath(), "resanagia-heir-" + Guid.NewGuid().ToString("N") + ".lor");
        var copy = new Store(temp);
        try
        {
            copy.Save(store.Load());
            var a = new Adventure(copy);
            void Check(bool ok, string text) => FamilyChecks.Check(ok, text);
            void KeysIn(params Keys[] keys) { foreach (var k in keys) a.Key(k); }
            void Frame(string name)
            {
                if (!preview) return;
                var canvas = new Grid();
                a.Draw(canvas);
                using var display = new Display(10);
                display.Render(canvas);
                display.Image.Save(Path.Combine(folder, name + ".png"), System.Drawing.Imaging.ImageFormat.Png);
            }

            KeysIn(Keys.Enter);
            var world = a.g;
            var p = a.P;
            Check(world.Nations.Any(n => n.Reigns > 1) && world.History.Any(h => h.Text.Contains("王位を継承")) &&
                world.Actors.Any(n => n.Parents != null && n.Bonds != null), "王朝と住民の家系");
            p.Sex = Sex.Male;
            var wife = FamilyChecks.Mate(world, p, "フェアリー");
            a.Meet(wife);
            int propose = a.rows.FindIndex(r => r.Name == "婚姻を申し込む");
            Check(propose >= 0, "求婚操作");
            for (int i = 0; i < propose; i++) a.Key(Keys.Down);
            KeysIn(Keys.Enter, Keys.Down, Keys.Enter);
            Check(a.page == Page.Play && p.SpouseId == wife.Id, "結婚の確認");
            KeysIn(Keys.R, Keys.Down);
            Check(a.rows[a.cursor].Name == "熱い一夜を過ごす", "休息の選択");
            KeysIn(Keys.Enter);
            Check(wife.Expected != null, "伴侶の妊娠");
            KeysIn(Keys.P, Keys.End, Keys.Enter, Keys.Down); Frame("Family"); KeysIn(Keys.Escape, Keys.Escape);
            int parentWeapon = p.Weapon!.Id;
            p.Dead = true;
            Society.OnDeath(world, p);
            a.page = Page.Dead;
            KeysIn(Keys.Enter);
            Check(world.AwaitingHeir && world.Year == 503 && a.page == Page.List && wife.SpouseId == 0, "継承と死別");
            var child = world.Actors.Single(c => Family.SonOrDaughter(p, c));
            Check(child.Age == "13" && child.Parents!.Father == p.Id && child.Parents.Mother == wife.Id,
                "妊娠時点の両親と世代交代中の誕生");
            var equipment = world.Catalog.First(i => i.Kind == Kind.Weapon).MakeCopy(world.Id(), true);
            child.Weapon = equipment;
            child.WeaponUses[equipment.BaseId] = 12;
            Stats.Refresh(child);
            Stats.Gain(world, child, Stat.耐久, 137);
            child.ActionUses["採食"] = 14;
            child.SpellUses["治癒"] = 7;
            child.Gold = 17;
            child.Bag.Add(ItemDefinitions.Supply(world, "rations"));
            child.Hp[2] -= 1;
            a.SaveAtExit();
            a = new Adventure(copy);
            KeysIn(Keys.Enter); Frame("Heir");
            Check(a.g.Year == 503 && a.page == Page.List && a.rows.Count == 2 && a.rows[1].Name.Contains("新しい旅人"),
                "後継者選択の保存・再開");
            Check(a.rows[0].Text.Contains(equipment.Label) && a.rows[0].Text.Contains(child.Bag[0].Label) && a.rows[0].Text.Contains("Lv 3") &&
                a.rows[0].Text.Contains("採食  Lv 3") && a.rows[0].Text.Contains("治癒  Lv 2"),
                "継承候補の装備と所持品の表示");
            a.Key(Keys.PageDown, true); Frame("Inheritance");
            KeysIn(Keys.Enter);
            Check(a.P.Id == child.Id && a.P.Role == Role.Player && a.P.Glyph == '@' && !a.g.AwaitingHeir &&
                a.P.Age == child.Age && a.P.Name == child.Name && a.P.Parents!.Blood["フェアリー"] == 0.5 &&
                a.P.Weapon?.Id == equipment.Id && a.P.WeaponUses[equipment.BaseId] == 12 &&
                Stats.Xp(a.P, Stat.耐久) == 37 && Stats.Base(a.P, Stat.耐久) == Stats.Base(child, Stat.耐久) &&
                Talents.Level(a.P, Talent.採食) == 3 && Talents.SpellLevel(a.P, "治癒") == 2 &&
                a.P.Hp[2] == child.Hp[2] && a.P.Gold == 17 && a.P.Bag.Single().Id == child.Bag.Single().Id &&
                a.g.Actors.All(c => c.Id != child.Id) && a.g.Ground.Count(i => i.Id == parentWeapon) == 1, "実子本人の継承");
            a = new Adventure(copy);
            KeysIn(Keys.Enter);
            Check(a.g.Year == 503 && a.page == Page.Play && a.P.Id == child.Id, "継承直後の再開");

            // Replay the same succession with two other children, only one of them alive.
            var siblings = world.Actors.Where(c => c.Alive && c.Role == Role.Resident &&
                c.Parents == null && c.Id != wife.Id && !c.Detained).Take(2).ToArray();
            siblings[0].Parents = siblings[1].Parents = child.Parents;
            siblings[1].Dead = true;
            copy.Save(world);
            a = new Adventure(copy);
            KeysIn(Keys.Enter);
            Check(a.rows.Count == 3 && a.rows[0].Name.StartsWith(siblings[0].Name) &&
                a.rows[1].Name.StartsWith(child.Name), "実子が複数のときは存命の子だけを列挙");
            KeysIn(Keys.Down, Keys.Enter);
            Check(a.P.Id == child.Id && a.g.Actors.Any(c => c.Id == siblings[0].Id && c.Alive),
                "二人目を選んでも他の子は元の世界に残る");

            copy.Save(world);
            a = new Adventure(copy);
            KeysIn(Keys.Enter, Keys.End, Keys.Enter, Keys.Shift | Keys.Enter);
            Check(a.page == Page.Play && a.g.Year == 503 && a.g.Generation == 2 &&
                a.P.Id != child.Id && a.g.Actors.Any(c => c.Id == child.Id && c.Alive) &&
                a.g.Actors.Any(c => c.Id == siblings[0].Id && c.Alive), "実子を選ばずに旅人を新規作成");
        }
        finally { File.Delete(temp); File.Delete(temp + ".bak"); File.Delete(temp + ".tmp"); }
    }
}
