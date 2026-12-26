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
            filtered = filtered.Where(a => $"{a.Name} {a.Key} {a.Info} {a.SearchTerms}".Normalize(NormalizationForm.FormKC)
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
        allActions = true;
        choicesHere = allChoices;
        actionVisits.Clear();
        detailPage = 0;
        actionGroup = 0;
        FilterActions();
    }

    readonly Dictionary<(int Group, int Page), int> actionVisits = [];
    int ActionCategory => allActions ? actionGroup : -1;
    List<Choice> nearbyChoices = [], allChoices = [];
    int ActionPageCount(int group)
    {
        int n = group switch
        {
            -1 => nearbyChoices.Count,
            0 => allChoices.Count,
            _ when group == Groups.Length - 1 => allChoices.Count(c => Settings.Favorites.Contains(c.Id)),
            _ => allChoices.Count(c => c.Group == group)
        };
        return Math.Max(1, (n + ActionRows - 1) / ActionRows);
    }

    void TurnActions(Keys key, bool shift)
    {
        int step = Step(key, shift), group = ActionCategory, part = cursor / ActionRows;
        int pages = Math.Max(1, (shownActions.Count + ActionRows - 1) / ActionRows);
        if (actionQuery.Length > 0 && pages == 1) return;
        actionVisits[(group, part)] = cursor;
        part += step;
        if (actionQuery.Length != 0) part = Cycle(part, pages);
        else if (key != Keys.Tab || part < 0 || part >= pages)
        {
            group = Cycle(group + 1 + step, Groups.Length + 1) - 1;
            allActions = group >= 0;
            actionGroup = Math.Max(0, group);
            choicesHere = allActions ? allChoices : nearbyChoices;
            FilterActions();
            part = key == Keys.Tab && step < 0 ? ActionPageCount(group) - 1 : 0;
        }
        int first = part * ActionRows;
        cursor = Math.Clamp(actionVisits.GetValueOrDefault((group, part), first), first,
            Math.Max(first, Math.Min(first + ActionRows, shownActions.Count) - 1));
        detailPage = 0;
    }

    static string[][] ActionInfo(Choice choice) => SplitText(choice.Reason.Length == 0 ? choice.Info :
        choice.Info.Length == 0 ? choice.Reason : choice.Reason + "\n" + choice.Info);
    void ActionKey(Keys key, bool shift)
    {
        if (key == Keys.Escape)
        {
            if (actionQuery != "") SubmitQuery("");
            else CloseMenu();
            return;
        }
        if (key is Keys.OemQuestion or Keys.Divide) { Editing = true; return; }
        if (IsTurn(key)) { TurnActions(key, shift); return; }
        if (shownActions.Count == 0) return;
        int first = MenuLetters.Start(cursor, ActionRows);
        int count = Math.Min(ActionRows, shownActions.Count - first);
        int prior = cursor;
        if (key is >= Keys.A and <= Keys.Z && key != Keys.F)
        {
            int index = MenuLetters.Index(key, count, ActionReserved);
            if (index < 0) return;
            cursor = first + index;
            key = Keys.Enter;
        }
        else if (Direction(key).X != 0)
        {
            detailPage = Cycle(detailPage + Direction(key).X, ActionInfo(shownActions[cursor]).Length);
            return;
        }
        else cursor = MoveRow(key, cursor, first, count);
        if (prior != cursor) detailPage = 0;
        var choice = shownActions[cursor];
        if (allActions && key == Keys.F)
        {
            var favorites = new HashSet<string>(Settings.Favorites);
            if (!favorites.Add(choice.Id)) favorites.Remove(choice.Id);
            if (Apply(Settings with { Favorites = favorites })) FilterActions(choice.Id);
            detailPage = 0;
        }
        if (key is not (Keys.Enter or Keys.Space) || choice.Reason != "") return;
        MenuSignal();
        if (choice.Id != Keys.G.ToString()) CloseMenu();
        choice.Run();
    }

    const string ActionReserved = "F";
    void DrawActions(Grid c)
    {
        if (Editing)
        {
            c.Print(27, 17, Loc.T("UI.ActionMenu.DrawActions.19"), Gold);
            c.Print(27, 18, Loc.T("UI.ActionMenu.DrawActions.20"), Dim);
            c.Print(2, 43, Loc.T("UI.ActionMenu.DrawActions.21"), Aqua);
            return;
        }
        int first = MenuLetters.Start(cursor, ActionRows);
        int count = Math.Min(ActionRows, shownActions.Count - first);
        bool search = actionQuery.Length != 0;
        string group = search ? Loc.T("UI.ActionMenu.DrawActions.03") + actionQuery :
            allActions ? Groups[actionGroup] : Loc.T("UI.ActionMenu.DrawActions.02");
        int number = cursor / ActionRows + 1;
        int pages = Math.Max(1, (shownActions.Count + ActionRows - 1) / ActionRows);
        if (!search)
        {
            number += Enumerable.Range(-1, ActionCategory + 1).Sum(ActionPageCount);
            pages = Enumerable.Range(-1, Groups.Length + 1).Sum(ActionPageCount);
        }
        ListHead(c, Ui("Actions") + "  " + Location, group, number, pages, count == 0 ? 0 : cursor + 1, shownActions.Count);
        for (int j = 0; j < count; j++)
        {
            var choice = shownActions[j + first];
            ListLine(c, j, choice.Name, j + first == cursor, choice.Reason != "" ? Dim : Paper, ActionReserved,
                Settings.Favorites.Contains(choice.Id) ? "*" : "");
        }
        string extra = Ui("Search");
        bool accept = false, more = false;
        if (count == 0)
        {
            c.Print(2, 2, Loc.T("UI.ActionMenu.DrawActions.09"), Dim);
        }
        else
        {
            var choice = shownActions[cursor];
            accept = choice.Reason == "";
            if (!accept || choice.Info.Length != 0)
            {
                var info = ActionInfo(choice);
                more = info.Length > 1;
                ReadPane(c, choice.Name, info, detailPage, accept ? Paper : Coral);
            }
            if (allActions) extra = Ui(Settings.Favorites.Contains(choice.Id) ? "Unstar" : "Favorite") + "  " + extra;
            if (choice.Key.Length != 0) extra += "  " + Loc.T("ListUI.Key", choice.Key);
        }
        Guide(c, count, more, pages > 1, accept, ActionReserved, extra, search ? "Clear" : "Back");
    }
}
