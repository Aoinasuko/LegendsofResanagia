using System.Text;
using static Resanagia.Ink;

namespace Resanagia;

internal sealed partial class Adventure
{
    void FilterActions(string? selected = null)
    {
        IEnumerable<Choice> filtered = choicesHere;
        if (actionGroup == Groups.Length - 1) filtered = filtered.Where(a => Settings.Favorites.Contains(a.Id));
        else if (actionGroup > 0) filtered = filtered.Where(a => a.Group == actionGroup);
        foreach (var word in actionQuery.Split(' ', StringSplitOptions.RemoveEmptyEntries))
            filtered = filtered.Where(a => $"{a.Name} {a.Key} {a.Info}".Normalize(NormalizationForm.FormKC)
                .Contains(word, StringComparison.OrdinalIgnoreCase));
        if (allActions)
            filtered = filtered.OrderByDescending(a => Settings.Favorites.Contains(a.Id))
                .ThenBy(a => actionQuery != "" && a.Name.Contains(actionQuery, StringComparison.OrdinalIgnoreCase) ? 0 : 1)
                .ThenBy(a => a.Group);
        shownActions = filtered.ToList();
        cursor = selected == null ? 0 : Math.Max(0, shownActions.FindIndex(a => a.Id == selected));
    }

    void SubmitQuery(string input)
    {
        actionQuery = new string(input.Where(ch => !char.IsControl(ch) && !char.IsSurrogate(ch)).ToArray())
            .Normalize(NormalizationForm.FormKC).Trim();
        if (!allActions) { allActions = true; choicesHere = AllChoices(); }
        actionGroup = 0;
        FilterActions();
    }

    void ActionKey(Keys key, bool shift)
    {
        if (key == Keys.Escape)
        {
            if (actionQuery != "") { actionQuery = ""; FilterActions(); }
            else CloseMenu();
            return;
        }
        if (key is Keys.OemQuestion or Keys.Divide) { Editing = true; return; }
        if (key == Keys.Tab) { ActionMenu(!allActions); return; }
        if (allActions && key is Keys.Left or Keys.Right or Keys.NumPad4 or Keys.NumPad6)
        {
            actionGroup = Cycle(actionGroup + Direction(key).X, Groups.Length);
            FilterActions();
            return;
        }
        if (shownActions.Count == 0) return;
        if (key == Keys.Home) cursor = 0;
        if (key == Keys.End) cursor = shownActions.Count - 1;
        if (key is Keys.PageUp or Keys.PageDown)
            cursor = Math.Clamp(cursor + (key == Keys.PageUp ? -ActionRows : ActionRows), 0, shownActions.Count - 1);
        cursor = Cycle(cursor + Direction(key).Y, shownActions.Count);
        var choice = shownActions[cursor];
        if (allActions && key == Keys.F)
        {
            var favorites = new HashSet<string>(Settings.Favorites);
            if (!favorites.Add(choice.Id)) favorites.Remove(choice.Id);
            if (Apply(Settings with { Favorites = favorites })) FilterActions(choice.Id);
        }
        if (key is not (Keys.Enter or Keys.Space) || choice.Reason != "") return;
        MenuSignal();
        // Start with the same state as a direct command, but always show the pickup choices here.
        if (choice.Id != Keys.G.ToString()) CloseMenu();
        choice.Run();
    }

    void DrawActions(Grid c)
    {
        c.Shade();
        c.Box(6, 2, 124, 40, Base);
        c.Print(10, 4, allActions ? "+  全行動" : "+  ここでできること", Gold);
        c.Print(40, 4, actionQuery == "" ? Grid.Cut(Location, 50) : "検索   " + Grid.Cut(actionQuery, 52), Aqua);
        c.Print(104, 4, $"{(shownActions.Count == 0 ? 0 : cursor + 1),3} / {shownActions.Count} 件", Dim);
        c.Rule(9, 6, 118);
        if (allActions)
        {
            int x = 10;
            for (int i = 0; i < Groups.Length; i++)
            {
                int w = Grid.Width(Groups[i]) + 4;
                if (actionGroup == i) c.Fill(x, 8, w, 1, Focus);
                c.Center(x, 8, w, Groups[i], actionGroup == i ? Aqua : Dim);
                x += w + 1;
            }
        }
        else c.Print(11, 8, "足元と隣のマス   /   対象を選んでから行動します。", Paper);
        c.Print(14, 10, "行動・対象", Dim);
        c.Print(60, 10, "入口", Dim);
        c.Print(77, 10, "詳細", Dim);
        c.Rule(9, 11, 118);
        int first = Math.Clamp(cursor - ActionRows / 2, 0, Math.Max(0, shownActions.Count - ActionRows));
        for (int i = first; i < Math.Min(shownActions.Count, first + ActionRows); i++)
        {
            int y = 13 + i - first;
            var action = shownActions[i];
            if (i == cursor)
            {
                c.Fill(9, y, 63, 1, Focus);
                c.Print(10, y, ">", Aqua);
            }
            if (allActions && Settings.Favorites.Contains(action.Id)) c.Print(12, y, "*", Gold);
            c.Print(14, y, Grid.Cut(action.Name, 44), action.Reason != "" ? Dim : i == cursor ? Aqua : Paper);
            c.Print(60, y, action.Key, i == cursor ? Sun : Dim);
        }
        for (int y = 12; y <= 33; y++) c.Put(73, y, '│', Line);
        if (shownActions.Count == 0)
        {
            c.Print(12, 15, "該当する行動がありません。", Dim);
            c.Paragraph(77, 13, 46, actionGroup == Groups.Length - 1 ?
                "全行動で [F] を押すと、よく使う行動を登録できます。" : "別の分類を選ぶか、検索する言葉を変えてみましょう。", Paper);
        }
        else
        {
            var current = shownActions[cursor];
            int next = c.Paragraph(77, 13, 47, current.Name, Sun, 3);
            if (current.Reason != "") next = c.Paragraph(77, next + 1, 47, current.Reason, Coral, 3);
            c.Paragraph(77, next + 1, 47, current.Info, Paper, 32 - next);
            if (allActions) c.Print(77, 33, Settings.Favorites.Contains(current.Id) ?
                "* お気に入り   [F] 解除" : "[F] お気に入りに登録", Gold);
        }
        c.Rule(9, 35, 118);
        c.Center(7, 37, 122, allActions ?
            "[Tab] 周囲の行動    [←→] 分類    [/] 検索    [F] お気に入り    [PgUp/Dn] 頁" :
            "[Tab] 全行動とお気に入り    [/] 行動を検索", Aqua);
        c.Center(7, 39, 122, "[↑↓] 選択    [Enter] 決定    [Esc] " + (actionQuery == "" ? "閉じる" : "検索を解除"), Dim);
        if (Editing)
        {
            c.Shade();
            c.Box(22, 15, 92, 13, Base);
            c.Print(27, 17, "行動を検索", Gold);
            c.Print(27, 19, "行動名や説明を検索。例   看板、書く、道標、鍛冶", Dim);
            c.Fill(27, 21, 80, 1, Focus);
            c.Print(27, 24, "[Enter] 検索    [Esc] 取り消す", Aqua);
        }
    }
}
