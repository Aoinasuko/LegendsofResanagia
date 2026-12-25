namespace Resanagia;

internal sealed partial class Adventure
{
    internal static void CheckTextMenus()
    {
        var a = new Adventure(new Store(Path.Combine(Path.GetTempPath(), $"letters-{Guid.NewGuid():N}.lor")));
        var grid = new Grid();
        void Check(bool valid, string test)
        {
            if (!valid) throw new InvalidOperationException("英字選択 / " + test);
        }
        string Screen()
        {
            a.Draw(grid);
            return new string(grid.Cells.Where(c => c.Span != 0).Select(c => c.Glyph).ToArray());
        }
        void Press(params Keys[] keys) { foreach (var key in keys) a.Key(key); }
        Check(Screen().Contains("B)  " + Loc.T("UI.Title.NewWorld")), "タイトルのキー");
        Press(Keys.Shift | Keys.B);
        Check(a.page == Page.Create && Screen().Contains("C) " + Fields[2]) &&
            grid.Cells.All(c => c.Bg == Ink.Void), "登録画面");
        Press(Keys.C, Keys.B);
        Check(a.page == Page.Create && a.choices[2] == 1 && a.cursor == 2, "種族を直接選択");
        Press(Keys.D, Keys.C, Keys.B);
        Check(a.choices[3] == 2 && a.Editing && a.InputBox.Numeric, "瞳、年齢");
        a.CommitText("103");
        a.Editing = false;
        Press(Keys.A);
        a.CommitText("Iona");
        a.Editing = false;
        Check(a.Value(1) == "103" && a.Value(0) == "Iona", "自由入力と英字の分離");
        Press(Keys.Escape, Keys.F);
        Check(a.page == Page.List && a.rows.Count > ListRows, "手引き");
        Press(Keys.PageDown, Keys.B);
        Check(a.cursor == 27 && Screen().Contains("B) " + a.rows[27].Name), "手引きの第2頁");
        Press(Keys.Escape);
        Check(a.page == Page.Title, "手引きから戻る");

        int picked = -1;
        a.Open("Letter test", Enumerable.Range(0, 29).Select(i => new Row("Item " + i, "", () => picked = i)));
        Press(Keys.Down, Keys.NumPad2, Keys.Shift | Keys.Z);
        Check(picked == 25 && a.cursor == 25, "カーソルと独立した行ラベル");
        Press(Keys.Down);
        Check(Screen().Contains("A) Item 26") && !Screen().Contains("D) Item"), "次ページで A に戻る");
        Press(Keys.Q, Keys.Z, Keys.D);
        Check(a.cursor == 26 && picked == 25, "欄外の文字を無視");
        Press(Keys.C);
        Check(picked == 28, "最終頁で選択");

        int performed = 0;
        void ConfirmTest() => a.Confirm("Test", "Warning", () => performed++);
        ConfirmTest(); Press(Keys.A);
        ConfirmTest(); Press(Keys.N);
        ConfirmTest(); Press(Keys.Enter);
        Check(performed == 0, "確認の初期値と取消");
        ConfirmTest(); Press(Keys.B);
        ConfirmTest(); Press(Keys.Y);
        Check(performed == 2, "確認でのみ実行");

        a.g = AnatomyChecks.Field();
        a.page = Page.Actions;
        a.allActions = true;
        a.shownActions = Enumerable.Range(0, 24)
            .Select(i => new Choice(i.ToString(), 1, "Test " + i, "", "", () => picked = i)).ToList();
        a.cursor = 0;
        string actions = Screen();
        Check(!actions.Contains("F)") && System.Text.RegularExpressions.Regex.IsMatch(actions, @"G\) +Test 5"), "お気に入りキーを予約");
        Press(Keys.G);
        Check(picked == 5 && a.page == Page.Play, "全行動");
        a.page = Page.Actions;
        Press(Keys.PageDown, Keys.A);
        Check(picked == ActionRows, "全行動の第2頁");
        a.page = Page.Dead;
        a.P.Name = "アレクサンドリアの旅人";
        var grave = Screen();
        Check(grave.Contains(a.P.Name) && grave.Contains("安らかに眠れ") && grave.Contains(a.Date), "墓碑銘");
        a.page = Page.End;
        string ending = Screen();
        Check(!ending.Contains("安らかに眠れ") && ending.Contains("D  " + Loc.T(Scenarios.Current(a.g).Title)), "墓は死亡時だけ");
        Press(Keys.A);
        Check(a.page == Page.Play && a.g.Turn == 0, "継続");
    }
}
