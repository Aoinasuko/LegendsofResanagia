using static Resanagia.Ink;

namespace Resanagia;

internal sealed partial class Adventure
{
    string ErrandRecord(int townId)
    {
        int completed = Errands.CompletedIn(g, townId);
        string record = Loc.T("Requests.Record.Total", completed);
        if (Society.DragonStage(g) != 2) return record;
        int remaining = Errands.DragonClueThreshold - completed;
        return record + "    " + (remaining > 0 ? Loc.T("Requests.Record.More", remaining) : Loc.T("Requests.Record.Ready"));
    }

    Row BoardGuide(Site town)
    {
        bool near = Errands.Nearby(g) == town;
        string help = (Errands.Period == 15 ? Loc.T("UI.Errands.BoardGuide.01") : Loc.T("Requests.Posting", Errands.Period)) +
            "\n" + ErrandRecord(town.Id);
        return new(Loc.T("UI.Errands.BoardGuide.05", Bearing(town.BoardX, town.BoardY)), help,
            near ? ErrandMenu : () => Travel(town.BoardX, town.BoardY), Gold);
    }

    void ErrandMenu()
    {
        var board = Errands.Nearby(g);
        ErrandList(board, board == null);
    }

    static string ErrandType(ErrandKind kind) => kind switch
    {
        ErrandKind.Herb => Loc.T("UI.Plant.Herb"),
        ErrandKind.Supply => Loc.T("UI.Errands.ErrandType.01"),
        ErrandKind.Meat => Loc.T("UI.Errands.ErrandType.02"),
        ErrandKind.Fish => Loc.T("Fishing.Order"),
        ErrandKind.BossHunt => Loc.T("Requests.Boss.Type"),
        ErrandKind.Assignment => Loc.T("Requests.Type"),
        ErrandKind.Courier => Loc.T("Request.Travel.Courier"),
        ErrandKind.Expedition => Loc.T("Request.Travel.Expedition"),
        ErrandKind.Flasia => Loc.T("Request.Flasia.Type"),
        _ => Loc.T("UI.Errands.ErrandType.03")
    };

    string ErrandProgress(Errand q) => q.Kind switch
    {
        ErrandKind.Courier => q.State == ErrandState.Posted ? "" :
            Loc.T(Errands.Goods(P, q).Any() ? "Request.Travel.Carrying" : "Request.Travel.Missing"),
        ErrandKind.Expedition => Loc.T(q.Progress == 0 ? "Request.Travel.Uncharted" : "Request.Travel.Checked"),
        ErrandKind.Flasia => Loc.T(q.Progress == 0 ? "Request.Flasia.Unreached" : "Request.Flasia.Reached") +
            "  " + Loc.T(q.Slain ? "Request.Flasia.Defeated" : "Request.Flasia.Guarding"),
        _ => q.Kind == ErrandKind.Assignment ? (Errands.Ready(g, q) ? "1 / 1" : "0 / 1") : q.IsHunt ? q.Slain ? Loc.T("UI.Errands.ErrandProgress.01") : Loc.T("UI.Errands.ErrandProgress.02") :
        Loc.T("UI.Errands.ErrandProgress.03", Errands.Goods(P, q).Count(), q.Count)
    };

    string CourierClue(Errand q)
    {
        if (Errands.ReportTo(g, q) is not { } recipient || Perception.Hidden(g, recipient))
            return Loc.T("UI.Errands.ErrandText.03");
        return Loc.T("Request.Travel.DeliveryClue", g.Site(q.DestinationId)?.Name ?? "", recipient.DisplayName(g),
            Bearing(recipient.X, recipient.Y), recipient.Sleep > 0 ? Loc.T("UI.Errands.ErrandText.04") : "");
    }

    string ErrandText(Errand q)
    {
        var client = Errands.Client(g, q);
        string name = client == null ? Loc.T("UI.Errands.ErrandText.01") : Loc.T("UI.Errands.ErrandText.02", client.DisplayName(g), client.Affinity);
        var town = g.Site(q.TownId);
        string where = client == null || Perception.Hidden(g, client) ? Loc.T("UI.Errands.ErrandText.03") : $"{town?.Name}  {Facilities[(int)client.Facility]}  " +
            (P.Z == client.Z ? Bearing(client.X, client.Y) : Game.LevelName(client.Z)) + (client.Sleep > 0 ? Loc.T("UI.Errands.ErrandText.04") : "");
        int end = (q.Until - 1) % 120;
        string deadline = Loc.T("UI.Errands.ErrandText.05", (q.Until - 1) / 120, SeasonName(end), end % 30 + 1);
        string reward = $"{q.Gold} G" + (q.RewardId == "" ? "" : " ＋ " + ItemDefinitions.All[q.RewardId].Name);
        string clue = q.Kind switch
        {
            ErrandKind.Herb => (q.X == 0 ? Loc.T("UI.Errands.ErrandText.06") : Loc.T("UI.Errands.ErrandText.07", Bearing(q.X, q.Y))) +
                Loc.T("UI.Errands.ErrandText.08"),
            ErrandKind.Meat => Loc.T("UI.Errands.ErrandText.09", Bearing(q.X, q.Y)),
            ErrandKind.Fish => Loc.T("Fishing.OrderHint", Loc.T("Fishing." + Fishing.PreferredWater(g, q.Key))),
            ErrandKind.Supply or ErrandKind.Assignment => "",
            ErrandKind.Courier => CourierClue(q),
            ErrandKind.Expedition => Loc.T("Request.Travel.SurveyClue", Game.LevelName(q.TargetZ), Bearing(q.X, q.Y)),
            ErrandKind.Flasia => Loc.T("Request.Flasia.Clue", g.Site(q.DestinationId)?.MinLevel ?? 0,
                Game.LevelName(q.TargetZ), Bearing(q.X, q.Y)),
            ErrandKind.BossHunt => Loc.T("Requests.Boss.Clue", q.Key, Bearing(q.X, q.Y)),
            _ => Loc.T("UI.Errands.ErrandText.11", q.Key, Bearing(q.X, q.Y))
        };
        string progress = q.State == ErrandState.Completed ? Loc.T("UI.Errands.ErrandText.12") : ErrandProgress(q);
        string brief = q.Kind == ErrandKind.Fish ? Loc.T(q.Brief) : q.Brief;
        return Loc.T("UI.Errands.ErrandText.13", brief, name, where, deadline, reward, q.Goodwill) +
            $"{q.GoalText(g)}    {progress}" + (clue.Length == 0 ? "" : "\n" + clue) +
            (q.IsHunt || q.NeedsReport || q.Kind == ErrandKind.Courier ? "" : Loc.T("UI.Errands.ErrandText.14")) +
            "\n\n" + ErrandRecord(q.TownId);
    }

    void ErrandList(Site? board, bool activeOnly, int selected = 0)
    {
        var entries = new List<Row>();
        if (!activeOnly && board != null && Justice.Wanted(g, board.Id))
            entries.Add(new(Loc.T("UI.Errands.ErrandList.01"), Loc.T("UI.Errands.ErrandList.02"), null, Coral));
        else
        {
            var jobs = g.Errands.Where(q => activeOnly ? q.State == ErrandState.Accepted :
                q.TownId == board?.Id && q.State != ErrandState.Withdrawn &&
                (q.State != ErrandState.Posted || Errands.Valid(g, q)));
            foreach (var q in jobs)
            {
                int n = entries.Count;
                bool accepted = q.State == ErrandState.Accepted;
                bool done = q.State == ErrandState.Completed;
                bool valid = Errands.Valid(g, q);
                string status = done ? Loc.T("UI.Errands.ErrandList.03") : !valid ? Loc.T("UI.Errands.ErrandList.04") : !accepted ? Loc.T("UI.Errands.ErrandList.05") :
                    Errands.Ready(g, q) ? Loc.T("UI.Errands.ErrandList.06") : Loc.T("UI.Errands.ErrandList.07");
                string goal = q.GoalText(g) + (q.Count > 1 ? $" ×{q.Count}" : "");
                string kind = ErrandType(q.Kind);
                string prefix = Column(status, 9) + Column(kind, 10);
                if (q.Kind == ErrandKind.BossHunt && Grid.Width(prefix + goal) > 45)
                {
                    // Preserve the individual's name and both quotes even for a long species name.
                    prefix = status + " " + kind + " ";
                    int quote = goal.IndexOf('『');
                    if (quote > 0 && Grid.Width(prefix + goal) > 45)
                        goal = Grid.Cut(goal[..quote], Math.Max(0, 45 - Grid.Width(prefix + goal[quote..]))) + goal[quote..];
                }
                string label = Grid.Cut(prefix + goal, 45);
                string name = label + new string(' ', 48 - Grid.Width(label)) + $"{q.Gold,3} G";
                entries.Add(new(name, ErrandText(q),
                    done ? null : () => ErrandOptions(q, () => ErrandList(board, activeOnly, n)),
                    done || !valid ? Dim : !accepted ? Paper : Errands.Ready(g, q) ? Moss : Aqua));
            }
        }
        if (entries.Count == 0)
            entries.Add(new(activeOnly ? Loc.T("UI.Errands.ErrandList.10") : Loc.T("UI.Errands.ErrandList.11"),
                Loc.T("UI.Errands.ErrandList.12") + (board != null && !activeOnly ? "\n" + ErrandRecord(board.Id) : ""), null, Dim));
        if (board == null && Local is { IsTown: true } town) entries.Add(BoardGuide(town));
        string heading = activeOnly ? Loc.T("UI.Errands.ErrandList.13") : Loc.T("UI.Errands.ErrandList.14", board!.Name);
        Open(heading + Loc.T("UI.Errands.ErrandList.17", Errands.Period), entries, null, selected, tab:
            board == null ? null : () => ErrandList(board, !activeOnly));
    }

    void ErrandActions(Actor client, List<Row> menu)
    {
        if (Justice.Refuses(g, client)) return;
        foreach (var incoming in g.Errands.Where(e => e.ReportToId == client.Id && e.State == ErrandState.Accepted &&
                     Errands.Valid(g, e) && !Justice.Wanted(g, e.TownId)))
        {
            string title = Loc.T(incoming.Kind == ErrandKind.Courier ? "Request.Travel.HandOver" : "Requests.Report");
            menu.Add(new(title + "    " + incoming.GoalText(g), ErrandText(incoming),
                () => ErrandOptions(incoming, () => Meet(client)), Gold));
        }
        var q = g.Errands.Find(e => e.ClientId == client.Id && e.State is ErrandState.Posted or ErrandState.Accepted);
        if (q == null || !Errands.Valid(g, q) || Justice.Wanted(g, q.TownId)) return;
        string action = q.State == ErrandState.Posted ? Loc.T("UI.Errands.ErrandActions.01") : Errands.Ready(g, q) ? Loc.T("UI.Errands.ErrandActions.02") : Loc.T("UI.Errands.ErrandActions.03");
        menu.Add(new(action + "    " + q.GoalText(g), ErrandText(q), () => ErrandOptions(q, () => Meet(client)), Gold));
    }

    void ErrandOptions(Errand q, Action cancel)
    {
        string details = ErrandText(q);
        List<Row> options = [];
        bool valid = Errands.Valid(g, q);
        var client = Errands.Client(g, q);
        if (q.State == ErrandState.Posted && valid)
            options.Add(new(Loc.T("UI.Errands.ErrandOptions.01"), details, () => Act(() => Errands.Accept(g, q)), Moss));
        var recipient = Errands.ReportTo(g, q);
        if (valid && q.State == ErrandState.Accepted && Errands.Ready(g, q) && recipient != null && Errands.CanSpeak(g, recipient))
        {
            string report = q.Kind switch
            {
                ErrandKind.Courier => Loc.T("Request.Travel.HandOverTo", recipient.DisplayName(g)),
                _ when q.NeedsReport => Loc.T("Requests.Report"),
                _ => q.IsHunt ? Loc.T("UI.Errands.ErrandOptions.03") : Loc.T("UI.Errands.ErrandOptions.04", q.GoalText(g), q.Count)
            };
            options.Add(new(report, details, () => Act(() => Errands.Deliver(g, q)), Moss));
        }
        if (valid && client != null)
        {
            if (q.DestinationId != 0 && g.Site(q.DestinationId) is { } destination)
            {
                options.Add(new(Loc.T("Request.Travel.Atlas", destination.Name), details,
                    () => Atlas(destination.X, destination.Y, destination.Name), Aqua));
                options.Add(new(destination.Name + Loc.T("UI.Errands.ErrandOptions.08"), details,
                    () => Mark(destination.X, destination.Y, destination.Name), Aqua));
                if (q.ReportToId != 0 && recipient != null && !Perception.Hidden(g, recipient))
                    options.Add(new(Loc.T("Request.Travel.Locate", recipient.DisplayName(g)), details,
                        () => Mark(recipient.X, recipient.Y, recipient.DisplayName(g)), Gold));
            }
            else if (!q.Slain && q.X != 0 && q.Y != 0)
            {
                string label = q.Kind switch
                {
                    ErrandKind.Herb => Loc.T("UI.Errands.ErrandOptions.06"),
                    ErrandKind.Meat => Loc.T("UI.Errands.ErrandOptions.07"),
                    ErrandKind.BossHunt => Loc.T("Requests.Boss.Lair"),
                    _ => Loc.T("UI.Errands.Hideout")
                };
                options.Add(new(label + Loc.T("UI.Errands.ErrandOptions.08"), details + Loc.T("UI.Errands.ErrandOptions.09"),
                    () => Mark(q.X, q.Y, label + Loc.T("UI.Errands.ErrandOptions.10") + q.GoalText(g)), Aqua));
            }
            if (q.ReportToId == 0 && !Perception.Hidden(g, client)) options.Add(new(Loc.T("UI.Errands.ErrandOptions.11"), details, () => Mark(client.X, client.Y, client.DisplayName(g)), Gold));
        }
        if (q.State == ErrandState.Accepted)
        {
            void Withdraw()
            {
                RequestRules.Changed(g, q, ErrandState.Withdrawn);
                g.Log(Loc.T("Log.Errands.Withdraw.01", q.GoalText(g)));
                CloseMenu();
            }
            options.Add(new(valid ? Loc.T("UI.Errands.ErrandOptions.12") : Loc.T("UI.Errands.ErrandOptions.13"),
                valid ? Loc.T("UI.Errands.ErrandOptions.14") : Loc.T("UI.Errands.ErrandOptions.15"),
                () => Confirm(Loc.T("UI.Errands.ErrandOptions.16"), Loc.T("UI.Errands.ErrandOptions.17"), Withdraw,
                    () => ErrandOptions(q, cancel)), Coral));
        }
        Open(Loc.T("UI.Errands.ErrandOptions.18", ErrandType(q.Kind), q.GoalText(g)), options, cancel);
    }
}
