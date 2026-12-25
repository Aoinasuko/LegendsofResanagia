using System.Drawing.Imaging;

namespace Resanagia;

internal sealed partial class Adventure
{
    internal static void CheckSpellStocks(Store source, string folder, bool preview)
    {
        var file = new Store(Path.Combine(Path.GetTempPath(), $"lor-stocks-{Guid.NewGuid():N}.lor"));
        var g = source.Load();
        var p = g.Player;
        var ui = new Adventure(file) { g = g, page = Page.Play, active = true };
        void Check(bool ok, string reason)
        {
            if (!ok) throw new InvalidOperationException($"魔法のストック / {reason}  {ui.page} {ui.title}");
        }
        void Press(params Keys[] keys) { foreach (var key in keys) ui.Key(key); }
        Row Focus(string term)
        {
            int index = ui.rows.FindIndex(r => r.Name.Contains(term));
            Check(index >= 0 && ui.page == Page.List, term);
            Press(Keys.Home);
            for (int i = 0; i < index; i++) Press(Keys.Down);
            return ui.rows[ui.cursor];
        }
        void Frame(string name)
        {
            if (!preview) return;
            var grid = new Grid();
            ui.Draw(grid);
            using var display = new Display(10);
            display.Render(grid);
            display.Image.Save(Path.Combine(folder, name + ".png"), ImageFormat.Png);
        }

        try
        {
            p.Bag.Clear();
            p.Skills.Clear();
            p.SpellRanks.Clear();
            p.SpellStocks.Clear();
            p.UntriedSpells.Clear();
            p.Attributes[(int)Stat.知力] = p.Attributes[(int)Stat.魔力] = 18;
            Stats.Refresh(p);
            p.Mp = p.MaxMp;
            var book = Spellcraft.Make(g, "灯明", Kind.Book, 1);
            book.Identified = true;
            p.Bag.Add(book);
            Press(Keys.I);
            var volume = Focus(book.Name);
            Check(volume.Text.Contains("読書 Lv") && volume.Text.Contains("成功率 100%") &&
                volume.Text.Contains("成功時のストック") && volume.Name.Contains($"/{book.MaxReads}回"), "本の詳細");
            Frame("SpellBook");
            Press(Keys.Enter);
            Focus("読む");
            Press(Keys.Enter);
            int stock = p.SpellStocks.GetValueOrDefault("灯明");
            Check(ui.page == Page.Play && book.ReadCount == 1 && p.Bag.Contains(book) && stock is >= 5 and <= 30,
                "魔法書を一度だけ読み、残り回数と術のストックを別に管理");
            var fresh = Spellcraft.Make(g, "灯明", Kind.Book, 1);
            fresh.Identified = true;
            Check(Inventory.Count([book, fresh]) == 1 && Inventory.Stacks([book, fresh]).Count() == 2,
                "読んだ本と新品は別の行で同じ種類");

            Press(Keys.K);
            Check(Focus("灯明").Name.Contains($"残り {stock} 回"), "習得後の残り回数");
            Press(Keys.Escape);
            Check(p.SpellStocks["灯明"] == stock, "取り消し");
            Press(Keys.K, Keys.Enter);
            Check(p.SpellStocks["灯明"] == stock - 1 && book.ReadCount == 1 && p.Torch > 0, "詠唱を一回だけ消費");

            p.Skills.Add("守護");
            p.SpellStocks["灯明"] = 1;
            Press(Keys.K, Keys.Enter, Keys.K);
            var empty = Focus("灯明");
            Check(empty.Name.Contains("残り 0 回") && empty.Color == Ink.Dim && empty.Choose == null &&
                empty.Text.Contains("補充") && ui.rows.Single(r => r.Name.Contains("守護")).Name.Contains("無制限"),
                "空の術は灰色・補充案内、固有術は無制限");
            Frame("SpellStocks");
            long turn = g.Turn;
            int mp = p.Mp, hp = p.VitalHp;
            Press(Keys.Enter);
            Check(ui.page == Page.List && !Society.Cast(g, "灯明") && turn == g.Turn && p.Mp == mp &&
                p.VitalHp == hp && p.SpellStocks["灯明"] == 0, "残りゼロなら無消費");
            Press(Keys.Escape, Keys.N, Keys.Tab);
            Check(Focus("読書").Text.Contains("ストック"), "行動技能で読書を確認");
            Press(Keys.Tab);
            Check(Focus("灯明").Name.Contains("残り 0 回"), "呪文熟練も残り表示");
            Press(Keys.Escape);
            file.Save(g);
            var resumed = file.Load().Player;
            Check(SpellStock.Remaining(resumed, "灯明") == 0 && SpellStock.Remaining(resumed, "守護") == null &&
                resumed.Bag.Single(i => i.Id == book.Id).ReadsLeft == book.MaxReads - 1, "保存・再開");

            Press(Keys.A);
            Focus(book.Name);
            Press(Keys.Enter);
            Focus("読む");
            Press(Keys.Enter);
            int refill = p.SpellStocks["灯明"];
            Check(book.ReadCount == 2 && refill is >= 5 and <= 30, "再読するとゼロから補充");
            Check(Society.Use(g, book) && p.SpellStocks["灯明"] - refill is >= 5 and <= 30,
                "使い切る前の再読も加算");

            int current = p.SpellStocks["灯明"];
            p.Silenced = 2;
            Press(Keys.K);
            Check(ui.rows.All(r => r.Choose == null && r.Color == Ink.Dim && r.Text.Contains("沈黙中")) &&
                !Society.Cast(g, "灯明") && !Society.Cast(g, "守護") && !Mana.CanPay(g, p, 0), "沈黙中は固有術も不可");
            Press(Keys.Escape);
            var scroll = Spellcraft.Make(g, "灯明", Kind.Scroll, 1);
            scroll.Identified = true;
            p.Bag.Add(scroll);
            Check(Society.Use(g, scroll) && !p.Bag.Contains(scroll) && p.SpellStocks["灯明"] == current,
                "沈黙中でも巻物は使え、術のストックに影響しない");
            p.Silenced = 0;
            Check(Society.Cast(g, "守護") && !p.SpellStocks.ContainsKey("守護") &&
                SpellStock.Remaining(p, "渡りの術") == null, "固有術と渡りの術は無制限");

            var wand = Wands.Make(g, new Random(4));
            wand.Identified = false;
            wand.Charges = 0;
            p.Bag.Add(wand);
            p.Skills.AddRange(["鑑定", Wands.ChargeSpell]);
            p.SpellStocks["鑑定"] = p.SpellStocks[Wands.ChargeSpell] = 0;
            Check(!Society.Identify(g, wand, true) && !wand.Identified, "鑑定の残りゼロ");
            p.SpellStocks["鑑定"] = 1;
            Check(Society.Identify(g, wand, true) && wand.Identified && p.SpellStocks["鑑定"] == 0 &&
                !Wands.Recharge(g, p, wand) && wand.Charges == 0, "鑑定と充填は別管理");
            p.SpellStocks[Wands.ChargeSpell] = 1;
            Check(Wands.Recharge(g, p, wand) && p.SpellStocks[Wands.ChargeSpell] == 0 && wand.Charges > 0, "充填も一回だけ消費");

            var f = Discipline.Spells(g).First(formula => !formula.Offensive && Arcana.Centered(formula));
            Arcana.Study(p, f);
            p.Skills.Add(f.Name);
            p.SpellStocks[f.Name] = 1;
            Press(Keys.K);
            Focus(f.Name);
            Press(Keys.Enter, Keys.Escape);
            Check(p.SpellStocks[f.Name] == 1, "照準取り消し");
            Check(Arcana.CastAt(g, p, f, p.X, p.Y) && p.SpellStocks[f.Name] == 0 &&
                !Arcana.CastAt(g, p, f, p.X, p.Y), "歴史上の術も一回だけ消費");

            CheckSharedBlessings(Check);
        }
        finally
        {
            File.Delete(file.FilePath);
            File.Delete(file.FilePath + ".bak");
        }
    }

    static void CheckSharedBlessings(Action<bool, string> check)
    {
        var g = new Game();
        g.Player.Id = g.Id();
        var villager = new Actor { Id = g.Id(), Role = Role.Resident, Air = 1, Exposure = 10 };
        var guard = new Actor { Id = g.Id(), Role = Role.Guard, X = 6 };
        var hostile = new Actor { Id = g.Id(), Role = Role.Monster, Hostile = true, X = 1 };
        var below = new Actor { Id = g.Id(), Role = Role.Resident, Z = -1 };
        g.Actors.AddRange([villager, guard, hostile, below]);
        foreach (var a in g.Actors.Append(g.Player)) a.Hp[2] -= 10;

        var def = ItemDefinitions.All["sword"];
        var weapon = def.Create(g, def.Materials[0]);
        villager.Weapon = weapon;
        weapon.Durability = 50;
        Flora.Apply(g, villager, Essence.Repair, 7);
        Flora.Apply(g, villager, Essence.Shelter, 5);
        Flora.Apply(g, villager, Essence.Air, 3);
        Flora.Apply(g, villager, Essence.Light, 2);
        Flora.Apply(g, villager, Essence.Ward, 3);
        check(weapon.Durability == 57 && villager.Exposure == 5 && villager.Air == 4 &&
            villager.Torch == 24 && villager.Protection == 12 && g.Player.Torch == 0, "共通の祝福は対象の住民に作用");

        var place = new Site { Id = g.Id(), Kind = SiteKind.Ruin };
        var rumor = new Rumor { SiteId = place.Id };
        g.Sites.Add(place);
        g.Rumors.Add(rumor);
        Flora.Apply(g, villager, Essence.Map, 1);
        check(!place.Discovered && villager.MappedSites?.Contains(place.Id) == true && rumor.Witnesses.Contains(villager.Id),
            "非同行者の発見は本人の知識になる");
        Flora.Apply(g, villager, Essence.Rescue, 4);
        check(guard.Hp[2] == 14 && hostile.Hp[2] == 10 && below.Hp[2] == 10 && g.Player.Hp[2] == 10,
            "救援は同じ階の近くにいる味方だけを回復");
        villager.Companion = true;
        Flora.Apply(g, villager, Essence.Map, 1);
        Flora.Apply(g, villager, Essence.Rescue, 4);
        check(place.Discovered && g.Player.Hp[2] == 14 && guard.Hp[2] == 14,
            "同行者の探索と救援はプレイヤー側に適用");
    }
}
