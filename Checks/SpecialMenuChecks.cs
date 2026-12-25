using System.Xml.Linq;

namespace Resanagia;

internal sealed partial class Adventure
{
    internal static void CheckSpecialMenus()
    {
        var file = new Store(Path.Combine(Path.GetTempPath(), $"lor-menus-{Guid.NewGuid():N}.lor"));
        var a = new Adventure(file) { g = AnatomyChecks.Field(), active = true, page = Page.Play };
        var canvas = new Grid();
        void Check(bool valid, string message)
        {
            if (!valid) throw new InvalidOperationException("英字選択 / " + message);
        }
        void Press(params Keys[] keys) { foreach (var key in keys) a.Key(key); }
        string Screen()
        {
            a.Draw(canvas);
            return new string(canvas.Cells.Where(c => c.Span != 0).Select(c => c.Glyph).ToArray());
        }
        try
        {
            Press(Keys.Escape);
            Check(Screen().Contains("D)") && a.BlockRepeat(Keys.A, false), "一時停止のラベルと連打防止");
            Press(Keys.Shift | Keys.C, Keys.B);
            Check(a.page == Page.Options && a.Settings.SaveSound && !a.Settings.MenuSound, "音設定");
            Press(Keys.Right, Keys.B);
            Check(a.Settings.HighContrast, "画面設定");
            Press(Keys.Tab, Keys.PageDown, Keys.E);
            Check(a.captureKey && a.SettingRow == ShortcutPage + 4, "キー設定の次頁");
            Press(Keys.Shift | Keys.D);
            Check(!a.captureKey && a.Settings.Bindings[Shortcuts.Actions[a.SettingRow].Command] == (Keys.Shift | Keys.D),
                "入力中は英字選択を停止");
            Press(Keys.End);
            int last = a.SettingRow;
            Press(Keys.O);
            Check(last == a.SettingRow && !a.captureKey && !Screen().Contains("O)"), "最終頁の範囲外は無効");
            Press(Keys.Escape, Keys.A);
            Check(a.page == Page.Play && a.g.Turn == 0, "冒険に戻る");

            a.active = false;
            a.OpenMods(file.FilePath);
            var mods = a.catalog!.Entries;
            for (int i = 0; i < 16; i++)
                mods.Add(new(file.FilePath, new XElement("Mod", new XAttribute("id", $"Menu{i}")), null));
            string list = Screen();
            Check(list.Contains("M)") && !list.Contains("L)"), "MOD 再読込キーは行に使わない");
            Press(Keys.M, Keys.PageDown, Keys.A);
            Check(!mods[11].Enabled && !mods[14].Enabled && a.cursor == 14, "MOD 選択と頁送り");
            Press(Keys.L, Keys.A);
            Check(a.modPrompt == ModPrompt.Reload && !mods[14].Enabled, "確認中は選択しない");
            Press(Keys.N, Keys.Escape, Keys.Y);
            Check(a.page == Page.Title && a.cursor == 3, "MOD 一覧から戻る");

            Press(Keys.C);
            for (int i = 0; i < 11; i++)
                a.exhibits.Add(new(Guid.NewGuid(), i, "Test", 1, 1, "A", 501, $"Gem{i}", '*', "Item", "Origin", default));
            Press(Keys.NumPad6, Keys.B);
            Check(a.cursor == 10 && a.showOrigin && Screen().Contains("Origin"), "博物館の次頁と来歴");
            Press(Keys.Delete, Keys.A);
            Check(!a.removing && a.cursor == 10 && a.exhibits.Count == 11, "博物館の削除確認を維持");
            Press(Keys.Escape);

            a.active = true;
            a.g.ChartSurroundings();
            a.g.At(199, 200).Up = true;
            a.g.At(201, 200).Down = true;
            a.OpenFloors();
            Check(Screen().Contains("B)"), "階段の英字");
            Press(Keys.B);
            Check(a.page == Page.Play && a.route.Last() == (201, 200), "指定した階段へ移動");
        }
        finally { File.Delete(file.PreferencesPath); }
    }
}
