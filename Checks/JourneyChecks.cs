namespace Resanagia;

internal sealed partial class Adventure
{
    internal static string CheckJourney(string folder, bool preview)
    {
        string path = Path.Combine(Path.GetTempPath(), "resanagia-" + Guid.NewGuid().ToString("N") + ".lor");
        try { return new Adventure(new Store(path)).DwarfJourney(folder, preview); }
        finally { File.Delete(path); File.Delete(path + ".bak"); File.Delete(path + ".tmp"); }
    }

    string DwarfJourney(string folder, bool preview)
    {
        Key(Keys.N);
        Key(Keys.Down); Key(Keys.Down); Key(Keys.Right); Key(Keys.Right);
        Key(Keys.Up); Key(Keys.Up); Key(Keys.Up); Key(Keys.Up); Key(Keys.Up);
        Key(Keys.Enter); CommitText("6"); Editing = false;
        Key(Keys.Shift | Keys.Enter);
        var p = P;
        var home = Local!;
        void Frame(string name)
        {
            if (!preview) return;
            var grid = new Grid(); Draw(grid);
            using var display = new Display(10);
            display.Render(grid);
            display.Image.Save(Path.Combine(folder, name + ".png"), System.Drawing.Imaging.ImageFormat.Png);
        }

        void Check(bool ok, string detail)
        {
            if (!ok) throw new InvalidOperationException($"旅 {g.Seed} / {g.Turn} 手 ({p.X},{p.Y},{p.Z}) {detail} {g.Messages.LastOrDefault()}");
        }
        void Select(string prefix)
        {
            int index = rows.FindIndex(r => r.Name.TrimStart().StartsWith(prefix, StringComparison.Ordinal));
            Check(page == Page.List && index >= 0, $"選択肢 {prefix} / {title}");
            Key(Keys.Home);
            for (int i = 0; i < index; i++) Key(Keys.Down);
            Key(Keys.Enter);
        }
        void MeetPerson(Actor npc)
        {
            Key(Keys.T);
            if (title == "話しかける相手") Select(npc.Name);
            Check(title.StartsWith(npc.Name), "面会 " + npc.Name);
        }
        void Trade(Actor npc, Item item, bool sell = false)
        {
            MeetPerson(npc);
            if (sell)
            {
                Select("品物を売る");
                Select(item.Label + "    ");
            }
            else
            {
                Select("商品棚");
                while (Walking) StepRoute();
                if (page == Page.Play) Key(Keys.G);
                Check(Here.ShelfId == npc.Id && item.ShopId == npc.Id, "商品棚へ移動");
                if (item.Kind == Kind.Book) Frame("Shelf");
                Select("取る  " + item.Label + "    ");
                Check(p.Bag.Contains(item) && Markets.Unpaid(item), "会計前に拾った品");
                MeetPerson(npc);
                if (item.Kind == Kind.Book) { Key(Keys.Down); Frame("Checkout"); }
                Select("代金を支払う");
                Check(!item.Stolen && !Markets.Unpaid(item), "店主に支払う");
                if (!item.Identified)
                {
                    MeetPerson(npc);
                    Select("鑑定を依頼");
                    Select(item.Label);
                    Check(item.Identified, "購入した品を鑑定");
                }
            }
            Check(p.Bag.Contains(item) != sell, $"売買 {item.Label} 値段{item.Price} 所持金{p.Gold}");
        }
        void UseItem(Item item)
        {
            Key(Keys.I); Select((p.Bag.Contains(item) ? "" : "装 ") + Symbol(item) + "  " + item.Label);
            Key(Keys.Enter);
            if (page == Page.List && item.Kind == Kind.Potion && item.Effect is "治癒" or "解毒") Key(Keys.Enter);
            Check(page == Page.Play, "装備と使用");
        }
        void Step(int dx, int dy) => Key(Keys.NumPad5 + dx - dy * 3);
        Actor Person(Facility room, Role role) => g.Actors.Single(a =>
            a.SiteId == home.Id && a.Facility == room && a.Role == role);
        void Visit(Facility room)
        {
            Key(Keys.V);
            Select(Facilities[(int)room]);
            while (Walking) StepRoute();
            Check(Person(room, Role.Merchant).Distance(p) == 1, $"{room} への道");
        }
        Check(p.Attack == 9 && p.Defense == 3 && p.Hp[1] == 50 + Stats.Delta(p, Stat.耐久) * 2 &&
            p.Mp == 20 + 2 * Stats.Delta(p, Stat.魔力) + Stats.Delta(p, Stat.知力) && p.Gold == 80, "旅立ち");
        Check(g.Occupant(p.X, p.Y) == null && !g.Actors.Any(a => a.Alive && a.Hostile && a.Distance(p) <= 8), "広場");

        // A knowledgeable witness may finish the report before the third conversation.
        Visit(Facility.Tavern);
        MeetPerson(Person(Facility.Tavern, Role.Merchant)); Select("噂話");
        MeetPerson(Person(Facility.Tavern, Role.Recruit)); Select("噂話");
        Visit(Facility.Magic);
        var mage = Person(Facility.Magic, Role.Merchant);
        MeetPerson(mage); Select("噂話");
        var location = g.Rumors.Single(r => r.Subject == "不老不死の竜");
        var speakers = new[] { Person(Facility.Tavern, Role.Merchant), Person(Facility.Tavern, Role.Recruit), mage };
        int knowledge = 0;
        var sources = new List<int>();
        foreach (var speaker in speakers)
        {
            sources.Add(speaker.Id);
            knowledge += speaker.Knowledge;
            if (knowledge >= 3) break;
        }
        Check(location.Level == 3 && location.Sources.SequenceEqual(sources), "証言");
        Key(Keys.J); Select(location.Name.Insert(0, "[確実]  "));
        var lair = g.Site(location.SiteId)!;
        Check(page == Page.Atlas && lookX == lair.X && lookY == lair.Y && location.Z == lair.MinZ,
            "竜の位置と地表の入口");
        Key(Keys.Enter);
        Trade(mage, p.Bag.Single(i => i.Kind == Kind.Book), true);
        var healing = Markets.Stock(g, mage).First(i => i.Kind == Kind.Book && i.Effect == "治癒");
        Trade(mage, healing);
        UseItem(healing);
        Check(p.SpellStocks.GetValueOrDefault("治癒") is >= 5 and <= 30 && p.Bag.Contains(healing) &&
            healing.ReadsLeft == healing.MaxReads - 1, "治癒の習得・魔法書の残り回数");
        Visit(Facility.Smith);
        var smith = Person(Facility.Smith, Role.Merchant);
        foreach (var old in new[] { p.Weapon!, p.Armor! })
        {
            UseItem(old);
            Trade(smith, old, true);
        }
        foreach (var kind in new[] { Kind.Weapon, Kind.Armor })
        {
            var gear = Markets.Stock(g, smith).First(i => i.Kind == kind && i.Rarity == Rarity.Uncommon);
            while (gear.Price > p.Gold && p.Bag.Count(i => i.Kind == Kind.Food) > 2)
                Trade(smith, p.Bag.First(i => i.Kind == Kind.Food), true);
            Trade(smith, gear);
            UseItem(gear);
        }
        Check(p.Weapon?.Rarity == Rarity.Uncommon && p.Armor?.Rarity == Rarity.Uncommon, "装備");
        var dragon = g.Actors.Single(a => a.Id == location.ActorId);
        int heals = 0, blows = 0, descents = 0;
        var view = new Grid();
        // Explore only terrain the normal field view has revealed. Route to
        // a visible stair, a known enemy, or the nearest unexplored frontier.
        void Explore()
        {
            Draw(view);
            var queue = new Queue<(int X, int Y, int Dx, int Dy)>();
            HashSet<(int X, int Y)> visited = [(p.X, p.Y)];
            queue.Enqueue((p.X, p.Y, 0, 0));
            (int Dx, int Dy)? frontier = null;
            var target = Visible().FirstOrDefault(a => a.Hostile);
            while (queue.TryDequeue(out var c))
            {
                var tile = g.At(c.X, c.Y, p.Z);
                if (tile.Down || target?.Distance(c.X, c.Y, p.Z) == 0)
                {
                    Step(c.Dx, c.Dy);
                    return;
                }
                for (int dy = -1; dy <= 1; dy++)
                    for (int dx = -1; dx <= 1; dx++)
                    {
                        int x = c.X + dx, y = c.Y + dy;
                        var cell = g.At(x, y, p.Z);
                        if (!cell.Seen)
                        {
                            if (Math.Abs(dx) + Math.Abs(dy) == 1 && (c.Dx, c.Dy) != (0, 0))
                                frontier ??= (c.Dx, c.Dy);
                            continue;
                        }
                        if (!cell.Walkable || cell.Terrain == Terrain.Lava || !visited.Add((x, y))) continue;
                        var step = (c.Dx, c.Dy) == (0, 0) ? (dx, dy) : (c.Dx, c.Dy);
                        queue.Enqueue((x, y, step.Item1, step.Item2));
                    }
            }
            Check(frontier != null, "探索経路");
            var move = frontier!.Value;
            Step(move.Dx, move.Dy);
        }
        int attempts = 0;
        while (!g.Won)
        {
            Check(p.Alive && ++attempts < 850 && g.Turn < 800 && page == Page.Play, "生存");
            if (Walking) { StepRoute(); continue; }
            bool wounded = p.HasVitality && p.MaxVitalHp - p.VitalHp >= 16 || p.Hp[0] <= 15 || p.Hp[1] <= 28 || p.Hp.Where((h, j) => p.MaxHp[j] - h >= 16).Any();
            if (wounded && p.Mp >= 4 && p.SpellStocks["治癒"] == 0 && p.Bag.Contains(healing))
            {
                UseItem(healing);
                continue;
            }
            if (wounded && p.Mp >= 4 && p.SpellStocks["治癒"] > 0)
            {
                Key(Keys.K); Select("治癒"); Key(Keys.Enter);
                heals++;
                continue;
            }
            if (p.Hp[0] <= 13 || p.Hp[1] <= 20)
            {
                var potion = p.Bag.FirstOrDefault(i => i.Kind == Kind.Potion);
                if (potion != null) { UseItem(potion); continue; }
            }
            var foe = Visible(1).FirstOrDefault(a => a.Hostile);
            if (foe != null)
            {
                if (foe == dragon && blows++ == 0) Frame("Dragon");
                Step(foe.X - p.X, foe.Y - p.Y);
                continue;
            }
            if (p.Torch == 0 && (p.Z < 0 || g.Minute >= 1080) && p.Bag.FirstOrDefault(i => i.Kind == Kind.Torch) is { } torch)
            {
                UseItem(torch);
                continue;
            }
            if (p.Hunger <= 20 && p.Bag.FirstOrDefault(i => i.Kind == Kind.Food) is { } food)
            {
                UseItem(food);
                continue;
            }
            if (Here.Down && Here.SiteId == lair.Id)
            {
                Key(Keys.PageDown);
                ++descents;
                Check(p.Z == -descents && Here.Up && Here.SiteId == lair.Id, "階段の接続");
                continue;
            }
            if (p.Z < 0) Explore();
            else if (Visible(8).Any(a => a.Hostile)) Key(Keys.Space);
            else
            {
                Key(Keys.U);
                if (page == Page.List && title.StartsWith("渡りの術")) Select("実行する");
            }
        }
        Check(descents == -lair.MinZ && p.Z == location.Z, "最深部までの踏破");
        Check(!dragon.Alive && location.Obsolete && blows > 0 && heals > 0, $"竜の撃破（生存 {dragon.Alive} 情報更新 {location.Obsolete} 攻撃 {blows} 治癒 {heals}）");
        Check(page == Page.End, "勝利画面");
        Frame("Victory");
        Key(Keys.Enter); Key(Keys.OemQuestion);
        Check(page == Page.Log && logRows.Length >= LogHeight, "冒険の記録を展開");
        Frame("Log");
        Key(Keys.OemQuestion);
        Check(p.Bag.Count(i => i.Kind == Kind.Blood && i.Name == "不老不死の血") == 1, "勝利報酬");
        Check(g.History.Any(e => e.Year == g.Year && e.Text.Contains(p.Name) &&
            e.Text.Contains("不老不死の血")), "勝利の記録");
        return $"Seed {g.Seed} dwarf journey, {g.Turn} turns, {descents} descents, {blows} attempts against dragon, {heals} heals";
    }
}
