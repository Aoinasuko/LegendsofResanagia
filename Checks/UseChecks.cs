namespace Resanagia;

internal sealed partial class Adventure
{
    internal static void CheckUse(Store source)
    {
        var a = new Adventure(source) { g = source.Load(), page = Page.Play };
        var world = a.g;
        var p = a.P;
        void Check(bool ok, string why)
        {
            if (!ok) throw new InvalidOperationException($"道具・拾う / {why}（{a.page} {a.title}）");
        }
        void Choose(string label)
        {
            int n = a.rows.FindIndex(r => r.Name.Contains(label));
            Check(a.page == Page.List && n >= 0, label + " を選べない");
            a.Key(Keys.Home);
            for (int j = 0; j < n; j++) a.Key(Keys.Down);
            a.Key(Keys.Enter);
        }
        void Place(Item item)
        {
            (item.X, item.Y, item.Z) = (p.X, p.Y, p.Z);
            world.Ground.Add(item);
        }
        void Back(int steps = 1) { for (int n = 0; n < steps; n++) a.Key(Keys.Escape); }
        p.Bag.Clear();
        world.Ground.RemoveAll(a.AtFeet);
        var sign = ItemDefinitions.Supply(world, "sign");
        sign.Inscription = "港は東";
        Place(sign);
        long start = world.Turn;
        a.Key(Keys.Oemcomma);
        Check(a.rows.Count == 3 && world.Ground.Contains(sign), "看板を勝手に拾わない");
        Choose("読む");
        Check(a.rows[0].Text == "港は東", "看板の本文");
        Back();
        Choose("文字を書く");
        Check(a.Editing && a.InputBox.Value == "港は東", "看板を編集");
        a.Key(Keys.G);
        a.CancelInscription();
        Check(sign.Inscription == "港は東" && a.page == Page.List && !a.Editing, "取り消して操作に戻る");
        Back();
        a.Key(Keys.A); Choose(sign.Label); Choose("文字を書く");
        a.CommitText(" ");
        Check(a.rows[0].Name == "戻る" && a.cursor == 0 && sign.Inscription == "港は東", "消去前に確認");
        a.Key(Keys.Enter);
        Check(world.Turn == start && sign.Inscription == "港は東", "閲覧と消去取消は時間を使わない");
        Choose("文字を書く"); a.CommitText(""); a.Key(Keys.End); a.Key(Keys.Enter);
        Check(sign.Inscription == "" && world.Ground.Contains(sign) && a.page == Page.Play, "足元の看板を消去");
        a.Key(Keys.G); Choose("拾う");
        a.Key(Keys.I); Choose(sign.Label); Choose("文字を書く");
        a.CommitText(new string('西', 41));
        Check(sign.Inscription == new string('西', 40) && p.Bag.Contains(sign), "荷物の看板を40文字まで編集");

        var owner = world.Actors.First(Markets.Fixed);
        var unknown = Discipline.Potion(Discipline.Potions(world).First(), world.Year, 1, world.Id());
        unknown.ShopId = sign.ShopId = owner.Id;
        unknown.Identified = false;
        Place(unknown);
        a.Key(Keys.G);
        Check(a.page == Page.List && a.rows.Count == 1 && a.rows[0].Name.StartsWith("取る") &&
            a.rows[0].Text.Contains(owner.Name) && a.rows[0].Text.Contains(Society.Cost(world, owner, unknown)) &&
            !a.rows[0].Name.Contains(unknown.Name) && !a.rows[0].Text.Contains(unknown.Recipe), "棚の未鑑定品と店主・価格");
        Back();
        world.Ground.Remove(unknown);
        p.Bag.Add(unknown);
        var box = ItemDefinitions.Supply(world, "box");
        box.ShopId = owner.Id;
        Place(box);
        Check(!a.HasUsableItem() && !a.CanWriteSign(sign), "未払いの看板・容器・薬は使用不可");
        a.Key(Keys.A);
        Check(a.rows.All(r => r.Choose == null), "未払い品を操作できない");
        Back();

        p.Bag.Clear();
        box.ShopId = 0;
        a.Key(Keys.G); Choose("開く"); a.Key(Keys.Tab); Back();
        Check(a.rows.Any(r => r.Name.StartsWith("拾う")) && world.Ground.Contains(box), "箱を開いて収納タブから戻る");
        Back();
        var shaft = Arrows.Make(world, 1);
        var part = Workshop.Parts.Values.First().Create(world);
        var torch = ItemDefinitions.Supply(world, "torch");
        var order = world.Errands.First(q => q.Kind == ErrandKind.Supply && Errands.Valid(world, q));
        order.State = ErrandState.Accepted;
        order.Key = torch.BaseId;
        Place(part); Place(shaft); Place(torch);
        p.Bag.Add(ItemDefinitions.Supply(world, "torch"));
        box.Contents.Add(ItemDefinitions.Supply(world, "rations"));
        box.Weight = 42000;
        a.Key(Keys.Oemcomma);
        Check(a.rows[0].Name.Contains("依頼品") && a.rows[0].Text.Contains("1/27") &&
            a.rows[1].Name.Contains(shaft.Label) && a.rows[2].Name.Contains(part.Label), "優先順と既存の束");
        a.Key(Keys.Tab, true);
        Check(a.rows.Count == 1 && a.rows[0].Name.Contains(part.Label), "素材へ逆送り");
        a.Key(Keys.Tab); a.Key(Keys.Tab);
        Check(a.rows.Count == 1 && a.rows[0].Name.Contains(torch.Label), "納品できる依頼品");
        a.Key(Keys.Right);
        Check(a.rows.Count == 1 && a.rows[0].Name.Contains(shaft.Label), "矢だけを表示");
        a.Key(Keys.Tab); a.Key(Keys.Tab);
        string forecast = a.rows.Single(r => r.Name.StartsWith("拾う") && r.Name.Contains(box.Label)).Text;
        Choose("拾う  " + box.Label);
        Check(p.Bag.Contains(box) && forecast.Contains($"{Society.StackCount(p)}/27") &&
            forecast.Contains(Inventory.Kg(Society.LoadGrams(p))) && forecast.Contains("→ " + Sim.Speed(p)),
            "中身込みの重量と速度が予告と一致");

        p.Bag.Clear();
        var pick = ItemDefinitions.Supply(world, "pickaxe");
        var wand = Wands.Make(world, new Random(811));
        var vial = Discipline.Potion(Discipline.Potions(world).First(), world.Year, 1, world.Id());
        var bench = Workshop.Benches.Values.First().Create(world);
        var cage = ItemDefinitions.Supply(world, "cage");
        var seed = Flora.Seed(world, world.Plants.First());
        p.Bag.AddRange([pick, wand, vial, Arrows.Make(world, 0), bench, cage, seed]);
        start = world.Turn;
        int mp = p.Mp, charges = wand.Charges;
        foreach (var key in new[] { Keys.A, Keys.I })
        {
            a.Key(key);
            foreach (var tool in new[] { bench, cage, seed })
            {
                Choose(tool.Label);
                Check(a.rows[0].Name == (tool == seed ? "種をまく" : "ここに設置する"), "道具の共通操作");
                Back();
            }
            Back();
        }
        a.Key(Keys.A); Choose(pick.Label); Choose("伐採・採掘");
        Check(a.page == Page.DigDirection, "道具から掘削の方向選択へ");
        Back();
        Check(a.page == Page.List && a.title == pick.Label, "方向選択を取り消して道具の操作へ");
        Back();
        Choose(vial.Label);
        Check(a.rows.Any(r => r.Name == "飲む") && a.rows.Any(r => r.Name == "矢に塗る"), "薬の用途を選択");
        Choose("矢に塗る"); Back();
        Choose("投げる・撒く");
        Check(a.page == Page.Aim && a.aiming.Item == vial, "選んだ薬で照準");
        Back(2);
        Choose(wand.Label); Choose("魔法杖を振る");
        Check(a.page == Page.Aim && a.aiming.Item == wand, "選んだ杖で照準");
        Back(3);
        Check(a.page == Page.Play && p.Bag.Contains(vial) && wand.Charges == charges && world.Turn == start &&
            p.Mp == mp, "道具・照準の取消で消費しない");
    }
}
