using System.Drawing.Imaging;

namespace Resanagia;

internal sealed partial class Adventure
{
    internal static void CheckItemKnowledge(Store source, string folder, bool preview)
    {
        var file = new Store(Path.Combine(Path.GetTempPath(), $"lor-items-{Guid.NewGuid():N}.lor"));
        var g = source.Load();
        var p = g.Player;
        var a = new Adventure(file) { g = g, page = Page.Play, active = true };
        void Check(bool ok, string reason)
        {
            if (!ok) throw new InvalidOperationException($"品物と術の知識 / {reason}  {a.page} {a.title}");
        }
        void Press(params Keys[] keys) { foreach (var key in keys) a.Key(key); }
        void Focus(string term)
        {
            int n = a.rows.FindIndex(r => r.Name.Contains(term));
            Check(n >= 0 && a.page == Page.List, term);
            Press(Keys.Home);
            for (int i = 0; i < n; i++) Press(Keys.Down);
        }
        void Choose(string name) { Focus(name); Press(Keys.Enter); }
        void Frame(string name)
        {
            if (!preview) return;
            var grid = new Grid();
            a.Draw(grid);
            using var display = new Display(10);
            display.Render(grid);
            display.Image.Save(Path.Combine(folder, name + ".png"), ImageFormat.Png);
        }

        try
        {
            p.Bag.Clear();
            p.Skills.Clear();
            p.SpellRanks.Clear();
            p.Mp = 0;
            g.Messages.Clear();
            var book = Spellcraft.Make(g, "灯明", Kind.Book, 1);
            book.Identified = false;
            book.Name = "月白の魔法書";
            book.Appearance = "銀色の魔法書";
            var spare = book.MakeCopy(g.Id(), false);
            var scroll = Spellcraft.Make(g, "灯明", Kind.Scroll, 1);
            scroll.Identified = false;
            var box = ItemDefinitions.Supply(g, "box");
            var stored = book.MakeCopy(g.Id(), false);
            box.Contents.Add(stored);
            p.Bag.AddRange([book, spare, scroll, box]);
            var other = book.MakeCopy(g.Id(), false);
            other.Effect = "守護";
            p.Bag.Add(other);
            var before = g.Turn;
            Press(Keys.I);
            Choose(book.Appearance);
            Check(a.rows.All(r => !r.Text.Contains(book.Name) && !r.Text.Contains("灯明")), "試す前の名前と効能");
            Choose("読む");
            Check(a.cursor == 0 && a.title.Contains("未鑑定"), "初回は試す前に確認");
            Press(Keys.Enter);
            Check(!spare.NameKnown && !stored.NameKnown && !p.Skills.Contains("灯明") && before == g.Turn, "初回の取消");
            Choose("読む");
            Press(Keys.End, Keys.Enter);
            Check(a.page == Page.Play && p.Bag.Contains(book) && book.ReadCount == 1 && p.Skills.Contains("灯明") && SpellKnowledge.Unknown(p, "灯明") &&
                !g.Messages.Any(s => s.Contains("灯明")), "本の消費・習得時に術名を伏せる");
            Check(spare.Label == book.Name && stored.NameKnown && !spare.Identified && !scroll.NameKnown &&
                !other.NameKnown && !ItemText(spare).Contains("術の強さ"), "同じ本の名前だけ判明、同名の別術や巻物には波及しない");
            Press(Keys.I);
            Focus(book.Name);
            Frame("ItemName");
            Press(Keys.Escape, Keys.K);
            Focus("不明な魔法");
            Check(!a.rows.Any(r => (r.Text + r.Name).Contains("灯明")), "魔法一覧を匿名化");
            Frame("UntriedSpell");
            int initialLight = p.Torch, hp = p.VitalHp;
            before = g.Turn;
            Press(Keys.Enter);
            Check(a.title.Contains("全体HP") && a.rows[0].Text.Contains("10") && a.cursor == 0, "代償の確認");
            Frame("ManaCost");
            Press(Keys.Enter);
            Check(p.VitalHp == hp && p.Torch == initialLight && before == g.Turn && SpellKnowledge.Unknown(p, "灯明"), "代償と詠唱の取消");
            Press(Keys.Escape);
            file.Save(g);
            var saved = file.Load();
            Check(SpellKnowledge.Unknown(saved.Player, "灯明") && saved.Player.Bag.Single(i => i.Id == spare.Id).Label == book.Name &&
                saved.Player.Bag.Single(i => i.Id == box.Id).Contents.Single().NameKnown &&
                !saved.Player.Bag.Single(i => i.Id == other.Id).NameKnown, "未知の術と容器を含む名称記録の再開");

            Check(Society.Use(g, scroll) && scroll.NameKnown && !scroll.Identified && p.VitalHp == hp &&
                SpellKnowledge.Unknown(p, "灯明"), "巻物はMPと全体HPを消費せず、自分の術の知識と区別");
            initialLight = p.Torch;
            Press(Keys.K, Keys.Enter, Keys.End, Keys.Enter);
            Check(a.page == Page.Play && p.Torch > initialLight && p.Mp == 0 && p.VitalHp == hp - 10 &&
                !SpellKnowledge.Unknown(p, "灯明") && g.Messages.Any(s => s.Contains("魔法の知識") && s.Contains("灯明")),
                "初回詠唱で効果を実行し、名前を開示して代償を支払う");
            Press(Keys.K);
            Focus("灯明");
            Check(a.rows[a.cursor].Text.Contains("夜道"), "二度目から詳細表示");
            Press(Keys.Escape);

            var weapon = g.Catalog.First(i => i.Kind == Kind.Weapon && !Gear.TwoHands(i)).MakeCopy(g.Id(), false);
            p.Bag.Add(weapon);
            Check(!Society.Equip(g, weapon, WearSlot.Body) && !weapon.NameKnown, "装備失敗時は未知のまま");
            Check(Society.Equip(g, weapon) && weapon.NameKnown && !weapon.Identified && Gear.Details(weapon) == "", "未鑑定で装備");
            var newWeapon = g.Catalog.First(i => i.Identity == weapon.Identity).MakeCopy(g.Id(), false);
            ItemLevels.Apply(newWeapon, 55);
            Check(newWeapon.NameKnown && !newWeapon.Identified, "今後の入荷分や別レベルでも同じ名前を記憶");
            p.Skills.Add("鑑定");
            p.Mp = 10;
            Check(Society.Identify(g, weapon, true) && weapon.Identified && !newWeapon.Identified, "装備中の現物だけ鑑定");
            var food = ItemDefinitions.Supply(g, "rations");
            food.Identified = false;
            food.Appearance = "紙包み";
            p.Bag.Add(food);
            p.Hunger = 100;
            Check(!Society.Use(g, food) && !food.NameKnown, "満腹で食べられない");
            p.Hunger = 35;
            Check(Society.Use(g, food) && !p.Bag.Contains(food) && !food.Identified &&
                ItemDefinitions.Supply(g, "rations").MakeCopy(g.Id(), false).Label == food.Name, "食料の名前を記憶");
            var medicine = g.Catalog.First(i => i.Kind == Kind.Potion && i.Effect == "治癒");
            var dose = medicine.MakeCopy(g.Id(), false);
            p.Bag.Add(dose);
            Check(Society.Use(g, dose) && dose.NameKnown && !dose.Identified && !p.Bag.Contains(dose), "薬を飲んで記憶");
            p.ActionUses["読書"] = 600;
            var formula = Discipline.Spells(g).First(f => !f.Offensive && Arcana.Centered(f));
            var tome = Spellcraft.Make(g, formula.Name, Kind.Book, 2);
            tome.Identified = false;
            p.Bag.Add(tome);
            Check(Society.Use(g, tome) && SpellKnowledge.Unknown(p, formula.Name) &&
                !a.SpellSummary(formula.Name).Contains(formula.Name), "歴史上の呪文も初回まで秘匿");
            var wand = Wands.Make(g, new Random(1));
            wand.Identified = false;
            wand.Formula = formula;
            wand.Effect = formula.Name;
            p.Bag.Add(wand);
            int charges = wand.Charges;
            Check(Society.Use(g, wand) && wand.NameKnown && !wand.Identified && wand.Charges == charges - 1 &&
                SpellKnowledge.Unknown(p, formula.Name), "杖で使っても自分の術は未知のまま");
            Check(Society.Cast(g, formula.Name) && !SpellKnowledge.Unknown(p, formula.Name), "歴史上の呪文の開示");
            file.Save(g);
            saved = file.Load();
            Check(!SpellKnowledge.Unknown(saved.Player, "灯明") && !SpellKnowledge.Unknown(saved.Player, formula.Name) &&
                saved.Catalog.Single(i => i.Id == medicine.Id).MakeCopy(saved.Id(), false).NameKnown, "詠唱後と同じ処方の知識の再開");
            Check(!source.Load().Catalog.Single(i => i.Id == medicine.Id).MakeCopy(g.Id(), false).NameKnown, "別の記録へ漏れない");
            var undeciphered = Spellcraft.Make(g, "守護", Kind.Book, 2);
            undeciphered.Identified = false;
            p.Bag.Add(undeciphered);
            Check(Society.Use(g, undeciphered) && SpellKnowledge.Unknown(p, "守護"), "世代交代前に未試行の魔法を覚える");
            p.Dead = true;
            Society.OnDeath(g, p);
            a.page = Page.Dead;
            Press(Keys.Enter);
            a = new Adventure(file);
            Press(Keys.Enter, Keys.Shift | Keys.Enter);
            Check(a.page == Page.Play && a.P.Id != p.Id && !SpellKnowledge.Unknown(a.P, "守護") &&
                a.g.Catalog.Single(i => i.Id == medicine.Id).MakeCopy(a.g.Id(), false).NameKnown,
                "次の旅人には品名を継承、未試行の術は本人だけ");
        }
        finally
        {
            File.Delete(file.FilePath);
            File.Delete(file.FilePath + ".bak");
        }
    }
}
