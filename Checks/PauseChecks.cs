using System.Drawing.Imaging;

namespace Resanagia;

internal sealed partial class Adventure
{
    internal static void CheckPause(Store source, string folder, bool preview)
    {
        var file = new Store(Path.Combine(Path.GetTempPath(), $"lor-options-{Guid.NewGuid():N}.lor"));
        var a = new Adventure(file) { g = source.Load(), active = true, page = Page.Play };
        int alerts = 0;
        a.Signal = warning => alerts += warning ? 100 : 1;
        (long, int, int, uint) Clock() => (a.g.Turn, a.g.Day, a.g.Minute, a.g.State);
        var start = Clock();
        void Check(bool yes, string reason)
        {
            if (!yes) throw new InvalidOperationException("一時停止 / " + reason);
        }
        void KeysIn(params Keys[] keys) { foreach (var k in keys) a.Key(k); }
        void Frame(string name)
        {
            var canvas = new Grid();
            a.Draw(canvas);
            if (!preview) return;
            using var display = new Display(10);
            display.Render(canvas);
            display.Image.Save(Path.Combine(folder, name + ".png"), ImageFormat.Png);
        }
        try
        {
            var baseline = new Grid();
            a.Draw(baseline);
            a.route.Enqueue((a.P.X + 1, a.P.Y));
            a.Key(Keys.Escape);
            Check(!a.Walking && a.page == Page.Pause && a.cursor == 0 && PauseItems.Length == 4, "移動を止めて開く");
            Frame("Pause");
            KeysIn(Keys.Down, Keys.Enter);
            Check(a.page == Page.List && a.title.Contains("手引き"), "ヘルプ");
            KeysIn(Keys.End, Keys.Escape);
            Check(a.page == Page.Pause && a.cursor == 1, "ヘルプから復帰");
            KeysIn(Keys.F1, Keys.Escape, Keys.Down, Keys.Enter);
            Check(a.page == Page.Options && a.settingTab == SettingTab.Sound && alerts == 0, "サウンドの初期状態");
            KeysIn(Keys.Enter, Keys.Down, Keys.Enter);
            Check(a.Settings.MenuSound && a.Settings.SaveSound && alerts == 2, "決定通知");
            Frame("Sound");
            a.Key(Keys.Tab, true);
            Check(a.settingTab == SettingTab.Keys, "タブ逆順");
            KeysIn(Keys.Left, Keys.Enter);
            Check(a.settingTab == SettingTab.Graphics && a.Settings.Fullscreen, "全画面");
            a.Key(Keys.F11);
            Check(a.Settings.Fullscreen, "廃止した全画面キーは無効");
            KeysIn(Keys.Enter, Keys.Down, Keys.Enter);
            Check(!a.Settings.Fullscreen && a.Settings.HighContrast, "表示設定");
            Frame("Graphics");
            KeysIn(Keys.Right, Keys.Enter, Keys.F11);
            Check(a.captureKey && !a.Settings.Fullscreen && a.notice != "", "登録中に予約キーを実行しない");
            KeysIn(Keys.F5, Keys.F1);
            Check(!file.Exists && a.captureKey, "登録中の保存とヘルプを拒否");
            KeysIn(Keys.Escape, Keys.Enter, Keys.D3, Keys.Down, Keys.Enter, Keys.D3);
            Check(a.Settings.Bindings.Count == 1 && a.notice.Contains("設定済み") && a.captureKey, "重複時にそのまま再入力");
            a.Key(Keys.Escape);
            a.Key(Keys.End);
            Check(Shortcuts.Actions[a.SettingRow].Command == (Keys.Shift | Keys.S), "保存の追加キー");
            a.Key(Keys.Enter);
            a.Key(Keys.D, true);
            Check(a.Settings.Bindings[Keys.Shift | Keys.S] == (Keys.Shift | Keys.D), "Shift と英字の登録");
            KeysIn(Keys.Delete, Keys.Home);
            Check(a.Settings.Bindings.Count == 1, "追加キーだけを解除");
            a.Key(Keys.R, true);
            KeysIn(Keys.Escape);
            Check(a.page == Page.Options && a.Settings.Bindings.Count == 1, "初期化の取消");
            a.Key(Keys.R, true);
            KeysIn(Keys.Down, Keys.Enter);
            Check(a.Settings.Bindings.Count == 0, "まとめて解除");
            KeysIn(Keys.Enter, Keys.D3);
            int target = Array.FindIndex(Shortcuts.Actions, s => s.Command == (Keys.Shift | Keys.F));
            for (int i = 0; i < target; i++) a.Key(Keys.Down);
            a.Key(Keys.Enter);
            a.Key(Keys.D, true);
            Frame("Shortcuts");
            a.Key(Keys.Escape);
            Check(a.page == Page.Pause && a.cursor == 2, "一時停止のオプションに戻る");
            a.Key(Keys.F1);
            Check(a.rows[0].Text.Contains("Shift+D") && Grid.Lines(a.rows[0].Text, 54).Count() <= 24, "早見表に追加キーを反映");
            Frame("Controls");
            a.Key(Keys.Escape);
            KeysIn(Keys.Escape, Keys.D3);
            Check(a.page == Page.List && a.title.Contains("持ち物"), "追加キーで持ち物へ");
            KeysIn(Keys.Escape, Keys.I);
            Check(a.page == Page.List && a.title.Contains("持ち物"), "元のキーも利用可能");
            KeysIn(Keys.Escape, Keys.D, Keys.Escape);
            Check(a.page == Page.Play, "方向選択で Esc は取消");
            a.Key(Keys.D, true);
            Check(a.page == Page.List && a.title.Contains("製作"), "追加キーで製作へ");
            KeysIn(Keys.Escape, Keys.Escape, Keys.Enter);
            Check(a.page == Page.Play && Clock() == start, "ターンを進めず冒険を続ける");
            var compact = new Grid();
            a.Draw(compact);
            for (int y = 0; y < 34; y++)
                for (int x = 1; x < 99; x++)
                    Check(baseline.Cells[y * Grid.W + x] == compact.Cells[y * Grid.W + x], "表示設定によって地形の色を変えない");
            Check(Enumerable.Range(0, 34 * Grid.W).Any(i => i % Grid.W >= SidebarX &&
                baseline.Cells[i].Fg == Ink.Dim && compact.Cells[i].Fg == Ink.Paper), "補助文字の明るさ");
            Frame("Compact");
            var saved = new Adventure(file);
            Check(saved.Settings.HighContrast &&
                saved.Settings.Bindings[Keys.Shift | Keys.F] == (Keys.Shift | Keys.D) && !file.Exists, "世界と独立した設定");
            KeysIn(Keys.Escape, Keys.End);
            int prior = alerts;
            // Simulate a write failure without touching a real save.
            Directory.CreateDirectory(file.FilePath + ".tmp");
            try
            {
                a.Key(Keys.Enter);
                Check(a.active && a.page == Page.Pause && a.notice.Contains("保存失敗") && alerts == prior + 100,
                    "保存失敗時は旅を維持");
            }
            finally { Directory.Delete(file.FilePath + ".tmp"); }
            a.Key(Keys.Enter);
            Check(!a.active && a.page == Page.Title && file.Exists && a.cursor == 0 && alerts == prior + 101, "保存してタイトルへ");
            int id = a.P.Id;
            a = new Adventure(file);
            a.Key(Keys.Enter);
            Check(a.active && a.page == Page.Play && a.P.Id == id && Clock() == start, "同一の旅人と時間で再開");
            Directory.CreateDirectory(file.PreferencesPath + ".tmp");
            try
            {
                KeysIn(Keys.Escape, Keys.Down, Keys.Down, Keys.Enter, Keys.Right, Keys.Enter);
                Check(!a.Settings.Fullscreen && a.notice.Contains("保存できません"), "設定の保存失敗を通知");
            }
            finally { Directory.Delete(file.PreferencesPath + ".tmp"); }
            File.WriteAllText(file.PreferencesPath, """{"Favorites":["H","S"],"Bindings":{"H":56,"S":57}}""");
            var updated = Preferences.Load(file.PreferencesPath, out _);
            Check(updated.Bindings[Keys.H] == Keys.D9 && updated.Bindings[Keys.Shift | Keys.H] == Keys.D8 &&
                updated.Favorites.SetEquals(["H", (Keys.Shift | Keys.H).ToString()]), "旧設定の体調と歴史を引き継ぐ");
            updated.Bindings[Keys.S] = Keys.D7;
            updated.Save(file.PreferencesPath);
            var current = Preferences.Load(file.PreferencesPath, out _);
            Check(current.Bindings[Keys.S] == Keys.D7 && current.Bindings[Keys.H] == Keys.D9 &&
                current.Favorites.SetEquals(updated.Favorites), "新設定を再変換しない");
            File.WriteAllText(file.PreferencesPath, "{");
            var repaired = new Adventure(file);
            Check(!repaired.Settings.Fullscreen && repaired.Settings.Bindings.Count == 0 && repaired.notice != "",
                "破損した設定から初期値で起動");
        }
        finally
        {
            File.Delete(file.FilePath);
            File.Delete(file.PreferencesPath);
        }
    }
}
