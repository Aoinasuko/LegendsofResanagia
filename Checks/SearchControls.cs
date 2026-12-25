using System.Drawing.Imaging;

namespace Resanagia;

internal sealed partial class Adventure
{
    internal static void CheckSearchControls(Store source, string folder, bool preview)
    {
        var g = source.Load();
        var a = new Adventure(source) { g = g, active = true, page = Page.Play };
        var p = g.Player;
        var grid = new Grid();
        void Check(bool ok, string message)
        {
            if (!ok) throw new InvalidOperationException("探索の操作 / " + message);
        }
        void Press(params Keys[] keys) { foreach (var key in keys) a.Key(key); }
        void Frame(string title)
        {
            a.Draw(grid);
            if (!preview) return;
            using var display = new Display(10);
            display.Render(grid);
            display.Image.Save(Path.Combine(folder, title + ".png"), ImageFormat.Png);
        }
        Grid.Cell Map(int dx, int dy) => grid.Cells[(MapHeight / 2 + dy) * Grid.W + 49 + 2 * dx];

        // One action should advance one turn regardless of the starting gear's speed bonus.
        p.Speed = 100 - Society.Bonus(p, "速度");
        Check(Sim.Speed(p) == 100, "探知・解除の検証は速度100で開始");
        var site = g.Sites.First(s => s.Kind == SiteKind.Dungeon && s.MinZ < -1);
        (p.X, p.Y, p.Z) = (site.X, site.Y, -1);
        g.Actors.Clear();
        g.Ground.Clear();
        g.Messages.Clear();
        p.Torch = 180;
        p.ActionUses["探知"] = 10000;
        for (int dy = -2; dy <= 2; dy++)
            for (int dx = -2; dx <= 2; dx++)
                g.Levels[Game.Index(p.X + dx, p.Y + dy, p.Z)] =
                    new() { SiteId = site.Id, Terrain = dy == -1 ? Terrain.Wall : Terrain.Floor };
        var east = g.At(p.X + 1, p.Y, p.Z);
        var north = g.At(p.X, p.Y - 1, p.Z);
        north.SecretDoor = true;
        east.Trap = new() { Kind = TrapKind.Arrow, Power = 7 };
        var box = ItemDefinitions.Supply(g, "chest");
        (box.X, box.Y, box.Z) = (p.X - 1, p.Y, p.Z);
        box.Trap = new() { Kind = TrapKind.Acid, Power = 9 };
        box.Contents.Add(ItemDefinitions.Supply(g, "rations"));
        g.Ground.Add(box);
        var start = (p.X, p.Y, g.Turn);
        Press(Keys.C, Keys.Shift | Keys.C);
        Check(a.page == Page.Play && !a.Walking && start == (p.X, p.Y, g.Turn) && Direction(Keys.C) == (0, 0), "c は移動せず、未発見の罠も選べない");
        a.Draw(grid);
        Check(Map(0, -1).Glyph == '#' && Map(1, 0).Glyph == '.' && Map(-1, 0).Fg != Ink.Coral &&
            !ItemText(box).Contains("腐食薬の罠"), "探知前に仕掛けを明かさない");
        g.Messages.Clear();
        Press(Keys.S);
        Frame("TrapDiscovery");
        Check(g.Turn == start.Turn + 1 && Map(0, -1).Glyph == '+' && Map(1, 0).Glyph == '^' &&
            Map(-1, 0).Fg == Ink.Coral && ItemText(box).Contains("腐食薬の罠"), "探知後の地形・床罠・容器");
        Press(Keys.OemSemicolon, Keys.Right, Keys.Enter);
        Check(a.rows.Any(r => r.Name.Contains("仕掛け矢")), "調査に床罠を含める");
        Press(Keys.OemSemicolon, Keys.Right);
        Check(a.page == Page.List && a.cursor == 0 && p.X == start.X, "既知の床罠は一歩手前で警告");
        Press(Keys.Escape);
        Check(a.WalkHazard(p.X + 1, p.Y) != null, "自動移動は発見済みの罠を回避");
        Press(Keys.C);
        Check(a.page == Page.List && a.rows.Count == 2 && a.rows[0].Text.Contains("100%"), "解除の選択と成功率");
        Frame("Disarm");
        Press(Keys.Enter);
        Check(east.Trap == null && box.Trap != null && g.Turn == start.Turn + 2, "選択した床罠だけ解除");
        Press(Keys.Left, Keys.G, Keys.Enter);
        Check(a.title.Contains("罠のある容器") && a.cursor == 0 && box.Contents.Count == 1, "罠を発見した宝箱の確認");
        Press(Keys.Escape);
        for (int i = 0; i < 4 && a.page != Page.Play; i++) Press(Keys.Escape);
        Press(Keys.Shift | Keys.C, Keys.Enter);
        Check(box.Trap == null, "大文字Cでも容器の罠を解除できる");
        Press(Keys.G, Keys.Enter);
        Check(a.title.Contains("取り出す"), "解除後の容器を開く");
        Press(Keys.Escape);
        for (int i = 0; i < 4 && a.page != Page.Play; i++) Press(Keys.Escape);
        box.Trap = new() { Kind = TrapKind.Stone, Power = 6 };
        long turn = g.Turn;
        Press(Keys.G, Keys.Enter);
        Check(a.page == Page.Play && box.Trap == null && box.Contents.Count == 1 && g.Turn == turn + 1 &&
            g.Messages.Any(s => s.Contains("投石の罠")), "未発見の罠で開封を中断");
        g.Ground.Remove(box);
        p.Bag.Add(box);
        box.Trap = new() { Kind = TrapKind.Firebolt, Power = 7 };
        Press(Keys.S, Keys.C);
        Check(a.rows.Count == 1 && a.rows[0].Name.Contains("手持ち"), "所持品の罠も選べる");
        Press(Keys.Enter);
        Check(box.Trap == null, "手持ちの罠を解除");
        foreach (var (key, speed) in new[] { (Keys.OemPeriod, 45), (Keys.Decimal, 190) })
        {
            p.Speed = speed - Society.Bonus(p, "速度");
            g.PendingTime = 0.25;
            var before = (p.X, p.Y, g.Turn, g.Minute);
            Press(key);
            Check(a.page == Page.Play && (p.X, p.Y, g.Turn, g.Minute) == (before.X, before.Y, before.Turn + 1, before.Minute + 5)
                && g.PendingTime == 0.25, "ピリオドは速度や端数にかかわらず1ターン");
        }
        Press(Keys.H);
        Check(a.page == Page.List && a.rows[0].Name == "体調と負傷", "hで体調");
        Press(Keys.Escape, Keys.Shift | Keys.H);
        Check(a.title.Contains("歴史閲覧"), "Shift+Hで歴史");
    }
}
