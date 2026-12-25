using System.Drawing.Imaging;

namespace Resanagia;

internal sealed partial class Adventure
{
    internal static void CheckAnatomyUi(Store source, string folder, bool preview)
    {
        static void Check(bool value, string message)
        {
            if (!value) throw new InvalidOperationException("部位表示 / " + message);
        }

        var game = source.Load();
        var a = new Adventure(source) { g = game, page = Page.Play, active = true };
        var p = game.Player;
        var grid = new Grid();

        string Side(int y) => new(grid.Cells.Skip(y * Grid.W + SidebarX).Take(SidebarWidth)
            .Where(cell => cell.Span > 0).Select(cell => cell.Glyph).ToArray());
        void Capture(string name)
        {
            a.Draw(grid);
            if (!preview) return;
            using var display = new Display(10);
            display.Render(grid);
            display.Image.Save(Path.Combine(folder, name + ".png"), ImageFormat.Png);
        }

        var slots = Enumerable.Range(0, p.Hp.Length).ToArray();
        int heart = AnatomyRules.Index(p, BodySlot.Heart);
        int eye = AnatomyRules.Index(p, BodySlot.RightEye);
        Sim.BodyHit(game, null, p, 2, 6, "短剣", "切傷");
        Sim.BodyHit(game, null, p, 4, 1, "落下", "打撲");
        Sim.BodyHit(game, null, p, eye, 2, "氷の矢", "凍傷");
        Sim.BodyHit(game, null, p, heart, p.Hp[heart], "貫通", "刺傷");
        Check(AnatomyRules.Failing(p) && p.Alive && !p.Unconscious, "生存中の臓器不全");
        var start = (game.Turn, game.State, p.Mp);
        Capture("VitalDanger");
        var urgent = AnatomyRules.Urgent(p).ToArray();
        Check(urgent.SequenceEqual([heart, 2, eye, 4]), "臓器不全、出血、残りHPの割合で並ぶ");
        Check(Side(13).Contains("臓器不全") && Side(13).Contains($"−{AnatomyRules.LossPerTurn(p)}/ターン")
            && Side(16).Contains("欠損"), "臓器不全と欠損の警告");
        for (int j = 0; j < 3; j++)
        {
            int i = urgent[j];
            Check(Side(16 + j).Contains(Sim.BodyPart(p, i)) && Side(16 + j).Contains($"{p.Hp[i]}/{p.MaxHp[i]}"),
                "右欄の部位とHP " + i);
        }
        Check(!Enumerable.Range(15, 5).Any(y => Side(y).Contains(Sim.BodyPart(p, urgent[3]))), "４件目を表示しない");
        a.Key(Keys.H);
        Capture("Anatomy");
        Check(a.rows.Count == p.Hp.Length + 1 && a.rows[0].Text.Split("臓器不全").Length == 2 &&
            slots.All(i => a.rows[0].Text.Contains($"{Sim.BodyPart(p, i)} {p.Hp[i]}/{p.MaxHp[i]}")),
            "全身の部位別表示");
        a.Key(Keys.Down);
        Check(a.rows[a.cursor].Name.Contains("心臓") && a.rows[a.cursor].Text.Contains("欠損再生"), "臓器の説明と処置");
        a.Key(Keys.End);
        Check(a.cursor == p.Hp.Length, "末尾の部位まで選択");
        void Part(string name)
        {
            int index = a.rows.FindIndex(r => r.Name.StartsWith(name + " "));
            Check(index > 0, name + " の行");
            a.Key(Keys.Home);
            for (int i = 0; i < index; i++) a.Key(Keys.Down);
        }
        Part("頭");
        Check(a.rows[a.cursor].Text.Contains("外層") && a.rows[a.cursor].Text.Contains("脳 12%"), "頭と脳の関係");
        Part("脳");
        Check(a.rows[a.cursor].Text.Contains("頭の内側") && a.rows[a.cursor].Text.Contains("50%"), "内層の損傷率");
        Capture("BodyLayers");
        Part("首");
        Check(a.rows[a.cursor].Text.Contains("外層") && a.rows[a.cursor].Text.Contains("重要部位")
            && a.rows[a.cursor].Text.Contains("失うと即死"), "首を重要部位として表示");
        Capture("Neck");
        a.Key(Keys.Escape);

        int slot = -1;
        a.Healing(() => slot = p.CareSlot, a.CloseMenu);
        a.Key(Keys.Down);
        a.Key(Keys.Enter);
        Check(a.rows.Count == 3 && !a.rows.Any(r => r.Name.Contains("心臓")), "欠損は通常の部位治療から除外");
        int chosen = a.rows.FindIndex(r => r.Name.Contains("右目"));
        Check(chosen >= 0, "眼の治療を選べる");
        for (int j = 0; j < chosen; j++) a.Key(Keys.Down);
        a.Key(Keys.Enter);
        Check(slot == eye && p.CareSlot == -1, "追加部位の指定と解除");
        a.Key(Keys.Escape);
        a.Key(Keys.End);
        a.Key(Keys.Enter);
        Check(!a.rows.Any(r => r.Name.Contains("心臓")) && a.rows.Any(r => r.Name.Contains("右目")), "通常治療の傷の絞り込み");
        a.Key(Keys.Escape);
        a.Key(Keys.Escape);
        Check(a.page == Page.Play && start == (game.Turn, game.State, p.Mp), "閲覧と取消による消費なし");

        AnatomyRules.RestoreAll(p);
        a.Draw(grid);
        Check(!Side(15).Contains("臓器不全") && !Enumerable.Range(16, 3).Any(y => Side(y).Contains("欠損")), "再生後に表示更新");
        Sim.BodyHit(game, null, p, 2, p.Hp[2], "切断");
        a.Key(Keys.W);
        Check(a.rows.Count(r => r.Name.Contains("欠損のため装備不可")) == 2, "左手の武器と盾の欄を閉じる");
        a.Key(Keys.Down);
        Capture("HandLoss");
        a.Key(Keys.Escape);
        Check(AnatomyRules.Fit(p, 2), "義手の装着");
        a.Key(Keys.H);
        Check(a.rows.Any(r => r.Name.Contains("左腕") && r.Name.Contains("義手")), "義手の表示");
    }
}
