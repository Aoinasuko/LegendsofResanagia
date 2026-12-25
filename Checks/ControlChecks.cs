using System.Drawing.Imaging;

namespace Resanagia;

internal sealed partial class Adventure
{
    internal static void CheckControls(Store source, string folder, bool preview)
    {
        var file = new Store(Path.Combine(Path.GetTempPath(), $"lor-controls-{Guid.NewGuid():N}.lor"));
        var a = new Adventure(file);
        void Check(bool ok, string reason)
        {
            if (!ok) throw new InvalidOperationException($"操作 / {reason} 画面={a.page} {a.title}");
        }
        void Press(params Keys[] keys) { foreach (var k in keys) a.Key(k); }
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
            Press(Keys.Down, Keys.Down, Keys.Down, Keys.Enter);
            Check(a.page == Page.Options, "タイトルの設定");
            Press(Keys.Escape);
            Check(a.page == Page.Title && a.cursor == 4, "設定を閉じてタイトルへ");
            Press(Keys.N, Keys.F2);
            Check(a.page == Page.Create && !file.Exists, "F2で出発しない");
            Press(Keys.Tab, Keys.Shift | Keys.Tab);
            Check(a.cursor == 0, "登録の逆順");
            var g = a.g = source.Load();
            var p = g.Player;
            a.page = Page.Play;
            a.active = true;
            var sign = ItemDefinitions.Supply(g, "sign");
            var second = ItemDefinitions.Supply(g, "sign");
            sign.Inscription = "東の街道を進み、橋を渡ると森に出る。";
            second.Inscription = "酒場は西の通り。";
            int x = p.X + 1, y = p.Y;
            var npc = g.Actors.First(person => person.Alive && person.Role == Role.Resident && person.Z == p.Z);
            (npc.X, npc.Y) = (x, y);
            foreach (var item in new[] { sign, second })
            {
                (item.X, item.Y, item.Z) = (x, y, p.Z);
                g.Ground.Add(item);
            }
            var start = (p.X, p.Y, p.Z, g.Turn, g.State, p.Mp, p.Bag.Count);
            for (Keys f = Keys.F2; f <= Keys.F12; f++) a.Key(f);
            Check(a.page == Page.Play && !file.Exists && !a.Settings.Fullscreen, "廃止キーを押しても無反応");
            Press(Keys.Shift | Keys.A, Keys.Shift | Keys.W);
            Check(a.page == Page.Play, "未設定のShift入力を実行しない");
            Press(Keys.H, Keys.Shift | Keys.Tab);
            Check(a.page == Page.List && a.title.Contains("突然変異"), "体調と逆順タブ");
            Press(Keys.Escape, Keys.W);
            Check(a.page == Page.List && a.title.Contains("装備"), "Wで装備");
            Press(Keys.Escape, Keys.A);
            Check(a.page == Page.List && a.title.Contains("使う"), "Aで使う");
            Press(Keys.Escape, Keys.J, Keys.Left);
            Check(a.title.Contains("生物"), "情報を逆順で開く");
            Press(Keys.Shift | Keys.Tab);
            Check(a.title.Contains("生活の知恵"), "情報の２つ前のタブ");
            Press(Keys.Shift | Keys.Tab);
            Check(a.title.Contains("不要な情報"), "情報の３つ前のタブ");
            Press(Keys.Escape, Keys.Enter);
            Check(a.page == Page.Actions && !a.allActions && a.shownActions.Any(c => c.Name.Contains(npc.Name)) &&
                a.shownActions.Any(c => c.Name.Contains("看板")), "同一マスの複数の行動");
            Frame("Nearby");
            Press(Keys.Tab);
            Check(a.allActions && a.shownActions.Count > 40 && a.shownActions.Any(i => i.Id == "guild"), "全行動");
            a.cursor = a.shownActions.FindIndex(c => c.Id == "run");
            Press(Keys.Enter);
            Check(a.page == Page.RunDirection && !a.Walking, "方向選択前は移動しない");
            Press(Keys.Escape);
            Check(a.page == Page.Actions && a.shownActions[a.cursor].Id == "run", "移動取消で行動一覧へ");
            Press(Keys.OemQuestion);
            Check(a.Editing, "検索入力");
            a.Key(Keys.F);
            Check(a.Settings.Favorites.Count == 0, "文字入力が操作に漏れない");
            a.CommitText("道標　書く");
            a.Editing = false;
            Check(a.shownActions.Count == 1 && a.shownActions[0].Id == "A", "全角空白と複数語検索");
            Press(Keys.F);
            Check(new Adventure(file).Settings.Favorites.SetEquals(["A"]) && !file.Exists, "お気に入りの永続化");
            Frame("Search");
            Press(Keys.Escape);
            Check(a.page == Page.Actions && a.actionQuery == "" && a.shownActions[0].Id == "A", "検索解除と先頭表示");
            Frame("Actions");
            Press(Keys.Left);
            Check(a.shownActions.Count == 1, "登録した行動だけを表示");
            Press(Keys.Enter);
            Check(a.page == Page.List && a.title.Contains("使う"), "登録した行動からも対象を選ぶ");
            Press(Keys.Escape, Keys.Tab, Keys.F);
            Check(new Adventure(file).Settings.Favorites.Count == 0, "登録を解除");
            Press(Keys.Escape, Keys.OemSemicolon, Keys.NumPad6);
            Check(a.page == Page.Inspect && a.lookX == x && a.lookY == y, "調査カーソル");
            Frame("Inspect");
            Press(Keys.Enter);
            Check(a.rows.Any(r => r.Name.Contains(npc.Name)) && a.rows.Any(r => r.Text == sign.Inscription)
                && a.rows.Any(r => r.Text == second.Inscription), "同じマスの生物と看板を個別に調査");
            Frame("Targets");
            int target = a.rows.FindIndex(r => r.Text == second.Inscription);
            for (int i = 0; i < target; i++) a.Key(Keys.Down);
            Press(Keys.Enter);
            Check(a.rows.Count == 1 && a.rows[0].Text == second.Inscription, "選んだ看板の本文");
            Press(Keys.Escape);
            Check(a.cursor == target, "調査の対象を維持");
            Press(Keys.OemSemicolon);
            Check(a.page == Page.Play && !a.inspectingDetails, "詳細から直接閉じる");
            Press(Keys.Oemplus, Keys.Shift | Keys.Right, Keys.Shift | Keys.Down);
            Check(a.lookX == p.X + 5 && a.lookY == p.Y + 5, "調査中だけ５マス");
            Press(Keys.Shift | Keys.Down, Keys.Shift | Keys.Down, Keys.Shift | Keys.Down, Keys.Enter);
            Check(a.page == Page.Inspect && a.notice.Contains("視界外"), "視界外を調べない");
            Press(Keys.Home, Keys.X);
            Check(a.page == Page.Play && !a.Walking, "調査終了");
            g.Messages.Clear();
            for (int i = 1; i <= 75; i++) g.Log($"記録 {i}  " + (i % 3 == 0 ? "街道に戻った。" : i % 3 == 1 ? "休息して傷が回復した。" : "旅人から証言を得た。"));
            var field = new Grid();
            a.Draw(field);
            string Line(int row) => new string(field.Cells.Skip(row * Grid.W).Take(Grid.W).Select(cell => cell.Glyph).Where(ch => ch != '\0').ToArray());
            Check(Line(35).Contains("記録 67") && Line(43).Contains("記録 75") && !Line(43).Contains("[Esc]"), "ログ９行");
            Press(Keys.OemQuestion);
            int end = a.logTop;
            Check(a.page == Page.Log && end == 75 - LogHeight, "ログは末尾から開く");
            Press(Keys.Up);
            Check(a.logTop == end - 1, "ログを一行戻る");
            Press(Keys.Down);
            Check(a.logTop == end, "ログを一行進む");
            Press(Keys.Home, Keys.Up);
            Check(a.logTop == 0, "最古の行");
            Press(Keys.PageDown, Keys.End, Keys.Down);
            Check(a.logTop == end, "最新の行");
            Press(Keys.OemQuestion, Keys.L, Keys.Divide);
            Check(a.page == Page.Play && (p.X, p.Y, p.Z, g.Turn, g.State, p.Mp, p.Bag.Count) == start, "閲覧で冒険が進まない");
            Press(Keys.Shift | Keys.S);
            Check(file.Exists && file.Load().Player.Id == p.Id, "新しいキーで保存");
        }
        finally
        {
            File.Delete(file.PreferencesPath);
            File.Delete(file.FilePath);
        }
    }
}
