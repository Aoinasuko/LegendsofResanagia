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
        if (key is >= Keys.A and <= Keys.Z && !(key == Keys.F && allActions))
        {
            int first = MenuLetters.Start(cursor, ActionRows);
            int index = MenuLetters.Index(key, Math.Min(ActionRows, shownActions.Count - first), ActionReserved);
            if (index < 0) return;
            cursor = first + index;
            key = Keys.Enter;
        }
        else cursor = Cycle(cursor + Direction(key).Y, shownActions.Count);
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

    string ActionReserved => allActions ? "F" : "";

    void DrawActions(Grid c)
    {
        if (Editing)
        {
            c.Print(27, 17, Loc.T("UI.ActionMenu.DrawActions.19"), Gold);
            c.Print(27, 19, Loc.T("UI.ActionMenu.DrawActions.20"), Dim);
            c.Print(27, 24, Loc.T("UI.ActionMenu.DrawActions.21"), Aqua);
            return;
        }
        int first = MenuLetters.Start(cursor, ActionRows);
        int count = Math.Min(ActionRows, shownActions.Count - first);
        c.Print(6, 3, allActions ? Loc.T("UI.ActionMenu.DrawActions.01") : Loc.T("UI.ActionMenu.DrawActions.02"), Gold);
        c.Print(40, 3, actionQuery == "" ? Grid.Cut(Location, 50) : Loc.T("UI.ActionMenu.DrawActions.03") + Grid.Cut(actionQuery, 52), Aqua);
        c.Print(106, 3, Loc.T("UI.ActionMenu.DrawActions.04", shownActions.Count == 0 ? 0 : cursor + 1, shownActions.Count), Dim);
        if (allActions)
        {
            int x = 6;
            for (int i = 0; i < Groups.Length; i++)
            {
                c.Print(x, 6, (actionGroup == i ? "> " : "  ") + Groups[i], actionGroup == i ? Aqua : Dim);
                x += Grid.Width(Groups[i]) + 5;
            }
        }
        else c.Print(6, 6, Loc.T("UI.ActionMenu.DrawActions.05"), Dim);

        c.Print(13, 9, Loc.T("UI.ActionMenu.DrawActions.06"), Dim);
        c.Print(59, 9, Loc.T("UI.ActionMenu.DrawActions.07"), Dim);
        c.Print(76, 9, Loc.T("UI.ActionMenu.DrawActions.08"), Dim);
        for (int j = 0; j < count; j++)
        {
            int y = 11 + j, i = first + j;
            var action = shownActions[i];
            MenuLetters.Mark(c, 6, y, j, i == cursor, ActionReserved);
            if (allActions && Settings.Favorites.Contains(action.Id)) c.Print(11, y, "*", Gold);
            c.Print(13, y, Grid.Cut(action.Name, 44), action.Reason != "" ? Dim : i == cursor ? Aqua : Paper);
            c.Print(59, y, Grid.Cut(action.Key, 15), i == cursor ? Sun : Dim);
        }
        if (shownActions.Count == 0)
        {
            c.Print(13, 11, Loc.T("UI.ActionMenu.DrawActions.09"), Dim);
            c.Paragraph(76, 11, 53, actionGroup == Groups.Length - 1 ?
                Loc.T("UI.ActionMenu.DrawActions.10") : Loc.T("UI.ActionMenu.DrawActions.11"), Paper);
        }
        else
        {
            var current = shownActions[cursor];
            int next = c.Paragraph(76, 11, 53, current.Name, Sun, 3);
            if (current.Reason != "") next = c.Paragraph(76, next + 1, 53, current.Reason, Coral, 3);
            c.Paragraph(76, next + 1, 53, current.Info, Paper, 30 - next);
            if (allActions) c.Print(76, 32, Settings.Favorites.Contains(current.Id) ?
                Loc.T("UI.ActionMenu.DrawActions.12") : Loc.T("UI.ActionMenu.DrawActions.13"), Gold);
        }
        c.Print(6, 36, allActions ? Loc.T("UI.ActionMenu.DrawActions.14") : Loc.T("UI.ActionMenu.DrawActions.15"), Aqua);
        string letters = count == 0 ? "" : Loc.T("UI.Menu.Letters", MenuLetters.Range(count, ActionReserved)) + "    ";
        c.Print(6, 38, letters + Loc.T("UI.ActionMenu.DrawActions.16") + (actionQuery == "" ?
            Loc.T("UI.ActionMenu.DrawActions.17") : Loc.T("UI.ActionMenu.DrawActions.18")), Dim);
    }
}
