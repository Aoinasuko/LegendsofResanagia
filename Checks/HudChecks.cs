using System.Drawing.Imaging;

namespace Resanagia;

internal sealed partial class Adventure
{
    internal static void CheckHud(Store source, string folder, bool preview)
    {
        var g = source.Load();
        var a = new Adventure(source) { g = g, page = Page.Play, active = true };
        var p = g.Player;
        var grid = new Grid();
        void Check(bool ok, string message)
        {
            if (!ok) throw new InvalidOperationException("フィールド表示 / " + message);
        }
        Grid.Cell At(int x, int y) => grid.Cells[y * Grid.W + x];
        string RowText(int y, int x = 0, int width = Grid.W) =>
            new(grid.Cells.Skip(y * Grid.W + x).Take(width).Where(c => c.Span > 0).Select(c => c.Glyph).ToArray());
        string Screen() => string.Join("\n", Enumerable.Range(0, Grid.H).Select(y => RowText(y)));
        void NoCoordinates()
        {
            string text = Screen();
            Check(!text.Contains(p.X.ToString()) && !text.Contains(p.Y.ToString()) && !text.Contains("Z -"), "内部座標を表示しない");
        }
        void NearbyHp(int index, Actor actor, string health)
        {
            int y = NearbyRow + index;
            Check(At(105, y).Glyph == actor.Glyph && At(105, y).Fg == actor.Color, "生物の色とシンボル");
            Check(RowText(y, SidebarX, SidebarWidth).EndsWith(health, StringComparison.Ordinal), "HP の現在値と最大値 " + actor.Glyph);
        }
        g.Actors.Clear();
        Actor Add(char glyph, string name, int dx, int color, int hp)
        {
            var actor = new Actor { Id = g.Id(), Name = name, X = p.X + dx, Y = p.Y, Glyph = glyph, Color = color, Role = Role.Animal };
            actor.MaxHp[0] = actor.Hp[0] = 40;
            actor.MaxHp[1] = actor.Hp[1] = 60;
            actor.VitalLoss = 100 - hp;
            g.Actors.Add(actor);
            return actor;
        }
        var sixth = Add('d', "ウルフ", 7, Ink.Dim, 100);
        var fifth = Add('o', "オーク", 5, Ink.Sky, 20);
        var fourth = Add('a', "ジャイアントアント", -4, Ink.Moss, 30);
        var third = Add('n', "ニンフ", 3, Ink.Lilac, 100);
        third.HasVitality = false;
        third.Hp[1] = 30;
        var second = Add('&', "アズレル", 2, Ink.Coral, 80);
        second.Hostile = true;
        var first = Add('@', "アルカ", -1, Ink.Sun, 100);
        first.Companion = true;
        p.Hp[1] -= 6;
        p.VitalLoss = 12;
        p.Mp /= 2;
        p.Hunger = 78;
        var start = (g.Turn, g.State);
        a.Draw(grid);
        Check(At(49, 17).Glyph == '@' && RowText(1, SidebarX).Contains(g.Name) && RowText(2, SidebarX).Contains(a.Date)
            && RowText(6, SidebarX).Contains(p.Name) && RowText(7, SidebarX).Contains($"{p.VitalHp}/{p.MaxVitalHp}")
            && RowText(16, SidebarX).Contains($"{p.Hp[1]}/{p.MaxHp[1]}"), "地図とワールド・プレイヤーの右欄");
        NoCoordinates();
        string firstRow = RowText(NearbyRow, SidebarX, SidebarWidth);
        Check(firstRow.Contains("アルカ") && firstRow.Contains("不明") && !firstRow.Contains('/'), "未判明の生物に残りHPを表示しない");
        for (int stage = 1; stage < 3; stage++)
        {
            g.CreatureRecords[first.Id] = new() { Stage = stage };
            a.Draw(grid);
            string display = RowText(NearbyRow, SidebarX, SidebarWidth);
            Check(display.Contains(CreatureLore.Label(g, first)) && !display.Contains('/'), "確信前の知識とHPの非表示");
        }
        foreach (var creature in g.Actors) g.CreatureRecords[creature.Id] = new() { Stage = 3 };
        a.Draw(grid);
        NearbyHp(0, first, "100/100");
        NearbyHp(1, second, "80/100");
        NearbyHp(2, third, "30/60");
        NearbyHp(3, fourth, "30/100");
        NearbyHp(4, fifth, "20/100");
        Check(Enumerable.Range(NearbyRow, 6).Count(y => RowText(y, SidebarX, SidebarWidth).Contains('/')) == 5, "表示上限は5体");
        Check(!grid.Cells.Any(c => c.Glyph is '■' or '▄' or '█'), "残りHPと部位は数値のみ");
        if (preview)
        {
            using var display = new Display(10);
            display.Render(grid);
            display.Image.Save(Path.Combine(folder, "NearbyHealth.png"), ImageFormat.Png);
        }

        // An undead creature remains on the map with a destroyed torso.
        third.Passives.Add("HeadOnly");
        third.Hp[1] = 0;
        third.Hp[0] = 24;
        a.Draw(grid);
        NearbyHp(2, third, "24/40");
        third.Passives.Remove("HeadOnly");
        third.Hp[0] = third.MaxHp[0];
        third.Hp[1] = 30;
        second.X = p.X + 1;
        a.Draw(grid);
        NearbyHp(0, second, "80/100");
        NearbyHp(1, first, "100/100");
        first.Dead = true;
        second.Z = -1;
        third.Hp[1] = 1;
        fourth.VitalLoss = 105;
        fourth.Unconscious = true;
        fifth.X = p.X; fifth.Y = p.Y + 2;
        g.Pin(p.X, p.Y + 1).Terrain = Terrain.Wall;
        sixth.Y = p.Y - 19;
        a.Draw(grid);
        NearbyHp(0, third, "1/60");
        NearbyHp(1, fourth, "-5/100");
        Check(string.IsNullOrWhiteSpace(RowText(NearbyRow + 2, SidebarX, SidebarWidth)), "死亡・別階・壁越し・画面外を除く");
        fourth.VitalLoss = 100;
        a.Draw(grid);
        NearbyHp(1, fourth, "0/100");
        a.StartInspect(p.X, p.Y - 20);
        a.Draw(grid);
        Check(At(49, 0).Bg == Ink.Aqua && RowText(20, SidebarX).Contains("北 20歩") && !Screen().Contains("付近の生物"), "上端の調査");
        NoCoordinates();
        a.StartInspect(p.X, p.Y + 20);
        a.Draw(grid);
        Check(At(49, 33).Bg == Ink.Aqua, "下端の調査");
        g.Actors.Clear();
        a.page = Page.Play;
        a.Draw(grid);
        Check(RowText(NearbyRow, SidebarX).Contains("見当たらない") && (g.Turn, g.State) == start, "周囲に生物なし・表示で時間や乱数が進まない");
        a.Key(Keys.H);
        Check(Enumerable.Range(0, 6).All(i => a.rows[0].Text.Contains($"{Sim.BodyPart(p, i)} {p.Hp[i]}/{p.MaxHp[i]}")), "体調と負傷で全身の部位HPを確認");
        a.Key(Keys.Escape);
        a.Key(Keys.M);
        a.Key(Keys.Shift | Keys.Right);
        a.Draw(grid);
        NoCoordinates();
        Check(Screen().Contains("自分から 東 1歩"), "世界地図の方角と距離");
        a.Key(Keys.Escape);
        string saved = $"連続歩行  ({p.X + 1},{p.Y},Z-2)  停止。";
        g.Log(saved);
        a.Key(Keys.OemQuestion);
        a.Draw(grid);
        NoCoordinates();
        Check(Screen().Contains("現在地から東 1歩  地下2階") && g.Messages[^1] == saved, "記録中の地点は表示時だけ変換");
        const string sign = "看板に「(1,2)」と記した。";
        Check(a.RecordText(sign) == sign, "看板の自由記述を保つ");
    }
}
