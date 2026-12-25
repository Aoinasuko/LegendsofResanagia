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
        void Gauge(int index, Actor actor, int count)
        {
            int y = 23 + index * 2;
            Check(At(105, y).Glyph == actor.Glyph && At(105, y).Fg == actor.Color, "生物の色とシンボル");
            Check(RowText(y, 108, 22) == "[" + new string('■', count) + new string(' ', (10 - count) * 2) + "]", "HP の目盛り " + actor.Glyph);
        }
        g.Actors.Clear();
        Actor Add(char glyph, int dx, int color, int hp)
        {
            var actor = new Actor { Id = g.Id(), X = p.X + dx, Y = p.Y, Glyph = glyph, Color = color, Role = Role.Animal };
            actor.MaxHp[0] = actor.Hp[0] = 40;
            actor.MaxHp[1] = actor.Hp[1] = 60;
            actor.VitalLoss = 100 - hp;
            g.Actors.Add(actor);
            return actor;
        }
        var sixth = Add('d', 7, Ink.Dim, 100);
        var fifth = Add('o', 5, Ink.Sky, 20);
        var fourth = Add('a', -4, Ink.Moss, 30);
        var third = Add('n', 3, Ink.Lilac, 100);
        third.HasVitality = false;
        third.Hp[1] = 30;
        var second = Add('&', 2, Ink.Coral, 80);
        second.Hostile = true;
        var first = Add('@', -1, Ink.Sun, 100);
        first.Companion = true;
        p.Hp[1] -= 6;
        p.VitalLoss = 12;
        p.Mp /= 2;
        p.Hunger = 78;
        var start = (g.Turn, g.State);
        a.Draw(grid);
        Check(At(49, 17).Glyph == '@' && RowText(1, SidebarX).Contains(g.Name) && RowText(3, SidebarX).Contains(a.Date)
            && RowText(8, SidebarX).Contains(p.Name) && RowText(10, SidebarX).Contains($"{p.VitalHp}/{p.MaxVitalHp}")
            && RowText(16, SidebarX).Contains($"{p.Hp[1]}/{p.MaxHp[1]}"), "地図とワールド・プレイヤーの右欄");
        NoCoordinates();
        Check(RowText(23, SidebarX).Contains("不明") && !grid.Cells.Any(c => c.Glyph == '■'), "未判明の生物に残りHPを表示しない");
        foreach (var creature in g.Actors) g.CreatureRecords[creature.Id] = new() { Stage = 3 };
        a.Draw(grid);
        Gauge(0, first, 10);
        Gauge(1, second, 8);
        Gauge(2, third, 5);
        Gauge(3, fourth, 3);
        Gauge(4, fifth, 2);
        Check(Enumerable.Range(20, 14).Count(y => RowText(y, SidebarX).Contains('[')) == 5, "表示上限は5体");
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
        Gauge(2, third, 6);
        third.Passives.Remove("HeadOnly");
        third.Hp[0] = third.MaxHp[0];
        third.Hp[1] = 30;
        second.X = p.X + 1;
        a.Draw(grid);
        Gauge(0, second, 8);
        Gauge(1, first, 10);
        first.Dead = true;
        second.Z = -1;
        third.Hp[1] = 1;
        fourth.VitalLoss = 105;
        fourth.Unconscious = true;
        fifth.X = p.X; fifth.Y = p.Y + 2;
        g.Pin(p.X, p.Y + 1).Terrain = Terrain.Wall;
        sixth.Y = p.Y - 19;
        a.Draw(grid);
        Gauge(0, third, 1);
        Gauge(1, fourth, 0);
        Check(!RowText(27, SidebarX).Contains('['), "死亡・別階・壁越し・画面外を除く");
        fourth.VitalLoss = 100;
        a.Draw(grid);
        Gauge(1, fourth, 0);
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
        Check(RowText(23, SidebarX).Contains("見当たらない") && (g.Turn, g.State) == start, "周囲に生物なし・表示で時間や乱数が進まない");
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
