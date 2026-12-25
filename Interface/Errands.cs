using static Resanagia.Ink;

namespace Resanagia;

internal sealed partial class Adventure
{
    Row BoardGuide(Site town)
    {
        bool near = Errands.Nearby(g) == town;
        string help = "広場の「?」に貼られた住民の依頼。毎節 1 日と 16 日に入れ替わる。\n\n" +
            (near ? "[Enter] 掲示板を読む" : "[Enter] 掲示板まで歩く") +
            "\n[Shift+J] 掲示板の足元か隣で募集を見る\n[Shift+J] 離れた場所で受注中の依頼を見る\n[T] 依頼人に納品・報告";
        return new($"依頼掲示板   ?   {Bearing(town.BoardX, town.BoardY)}", help,
            near ? ErrandMenu : () => Travel(town.BoardX, town.BoardY), Gold);
    }

    void ErrandMenu()
    {
        var board = Errands.Nearby(g);
        ErrandList(board, board == null);
    }

    static string ErrandType(ErrandKind kind) => kind switch
    {
        ErrandKind.Herb => "薬草",
        ErrandKind.Supply => "配達",
        ErrandKind.Meat => "狩猟",
        _ => "討伐"
    };

    string ErrandProgress(Errand q) => q.Kind == ErrandKind.Bounty ? q.Slain ? "討伐済" : "未討伐" :
        $"所持 {Errands.Goods(P, q).Count()} / {q.Count}";

    string ErrandText(Errand q)
    {
        var client = Errands.Client(g, q);
        string name = client == null ? "不在" : $"{client.DisplayName(g)}  [好感度 {client.Affinity}]";
        var town = g.Site(q.TownId);
        string where = client == null || Perception.Hidden(g, client) ? "不明" : $"{town?.Name}  {Facilities[(int)client.Facility]}  " +
            (P.Z == client.Z ? Bearing(client.X, client.Y) : Game.LevelName(client.Z)) + (client.Sleep > 0 ? "  就寝中" : "");
        int end = (q.Until - 1) % 120;
        string deadline = $"{(q.Until - 1) / 120}年 {"春夏秋冬"[end / 30]}節 {end % 30 + 1}日まで";
        string reward = $"{q.Gold} G" + (q.RewardId == "" ? "" : " ＋ " + ItemDefinitions.All[q.RewardId].Name);
        string clue = q.Kind switch
        {
            ErrandKind.Herb => (q.X == 0 ? "市場で実物や種を探そう。" : $"自生地の目撃情報    {Bearing(q.X, q.Y)}") +
                "\n[Shift+F] 栽培・採取。種や料理は対象外。",
            ErrandKind.Meat => $"猟場    {Bearing(q.X, q.Y)}\n[Shift+F] 料理 → 死体を解体。指定種の生肉が必要。",
            ErrandKind.Supply => "市場の棚で [G]、店主の隣で [T] で支払う。",
            _ => $"根城    {q.Key}  {Bearing(q.X, q.Y)}\n受注後に自分か仲間で指定の一人を倒す。"
        };
        string progress = q.State == ErrandState.Completed ? "報酬受取済み" : ErrandProgress(q);
        return $"{q.Brief}\n\n依頼人    {name}\n居所      {where}\n期限      {deadline}\n報酬      {reward}    好感度 +{q.Goodwill}\n\n" +
            $"{q.GoalText(g)}    {progress}\n{clue}" +
            (q.Kind == ErrandKind.Bounty ? "" : "\n鑑定済みの私物を鞄や箱から出しておく。盗品不可。");
    }

    void ErrandList(Site? board, bool activeOnly, int selected = 0)
    {
        var entries = new List<Row>();
        if (!activeOnly && board != null && Justice.Wanted(g, board.Id))
            entries.Add(new("依頼を拒まれている", "この集落にはあなたの悪評が伝わっている。", null, Coral));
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
                string status = done ? "達成済" : !valid ? "中止" : !accepted ? "募集中" :
                    Errands.Ready(g, q) ? "報告可" : "受注中";
                string name = Column(status, 9) + ErrandType(q.Kind) + "  " +
                    Column(q.GoalText(g) + (q.Count > 1 ? $" ×{q.Count}" : ""), 29) + $"{q.Gold,3} G";
                string hint = done ? "" : accepted ? "\n\n[Enter] 報告先・目印・辞退" : "\n\n[Enter] 受注と目的地の確認";
                entries.Add(new(name, ErrandText(q) + hint,
                    done ? null : () => ErrandOptions(q, () => ErrandList(board, activeOnly, n)),
                    done || !valid ? Dim : !accepted ? Paper : Errands.Ready(g, q) ? Moss : Aqua));
            }
        }
        if (entries.Count == 0)
            entries.Add(new(activeOnly ? "受注中の依頼なし" : "募集中の依頼なし",
                "集落の広場の「?」で [Shift+J] を押すか、住民の隣で [T] を押すと依頼を受けられる。\n\n依頼の更新は毎節 1 日と 16 日。期限を過ぎた依頼は受注中でも消える。", null, Dim));
        if (board == null && Local is { IsTown: true } town) entries.Add(BoardGuide(town));
        string heading = activeOnly ? "受注中の依頼    /    全集落" : $"依頼掲示板    /    {board!.Name}";
        string footer = board == null ? "[V] 街の案内から掲示板へ" : "[Tab] 掲示板 / 受注中";
        Open(heading + "    /    毎節 1 日・16 日更新", entries, null, selected, footer,
            board == null ? null : () => ErrandList(board, !activeOnly));
    }

    void ErrandActions(Actor client, List<Row> menu)
    {
        if (Justice.Refuses(g, client)) return;
        var q = g.Errands.Find(e => e.ClientId == client.Id && e.State is ErrandState.Posted or ErrandState.Accepted);
        if (q == null || !Errands.Valid(g, q) || Justice.Wanted(g, q.TownId)) return;
        string action = q.State == ErrandState.Posted ? "依頼を聞く" : Errands.Ready(g, q) ? "依頼を報告する" : "依頼を確認する";
        menu.Add(new(action + "    " + q.GoalText(g), ErrandText(q), () => ErrandOptions(q, () => Meet(client)), Gold));
    }

    void ErrandOptions(Errand q, Action cancel)
    {
        string details = ErrandText(q);
        List<Row> options = [];
        bool valid = Errands.Valid(g, q);
        var client = Errands.Client(g, q);
        if (q.State == ErrandState.Posted && valid)
            options.Add(new("依頼を受ける", details + "\n\n期限を過ぎると受注中の依頼も失効する。", () => Act(() => Errands.Accept(g, q)), Moss));
        if (valid && q.State == ErrandState.Accepted && Errands.Ready(g, q) && client != null && Errands.CanSpeak(g, client))
        {
            string report = q.Kind == ErrandKind.Bounty ? "討伐を報告する" : $"{q.GoalText(g)} ×{q.Count} を渡す";
            options.Add(new(report, details, () => Act(() => Errands.Deliver(g, q)), Moss));
        }
        if (valid && client != null)
        {
            string hint = "\n\n目印は現在地に付く。移動した依頼人は [Shift+J] で確認。隣で [T] を押して報告しよう。";
            if (!q.Slain && q.X != 0 && q.Y != 0)
            {
                string label = q.Kind switch { ErrandKind.Herb => "自生地", ErrandKind.Meat => "猟場", _ => "根城" };
                options.Add(new(label + "に目印を付ける", details + "\n\n掲示時の目撃地点。生物は移動し、植物は気温で姿を消すことがある。",
                    () => Mark(q.X, q.Y, label + "・" + q.GoalText(g)), Aqua));
            }
            if (!Perception.Hidden(g, client)) options.Add(new("依頼人に目印を付ける", details + hint, () => Mark(client.X, client.Y, client.DisplayName(g)), Gold));
        }
        if (q.State == ErrandState.Accepted)
        {
            void Withdraw()
            {
                q.State = ErrandState.Withdrawn;
                g.Log($"{q.GoalText(g)}の依頼を取り下げた。");
                CloseMenu();
            }
            options.Add(new(valid ? "依頼を辞退する" : "中止した依頼を片付ける",
                valid ? "辞退すると同じ依頼は受け直せない。" : "依頼人が不在か、標的が他の者に倒された。報酬は得られない。",
                () => Confirm("依頼を取り下げる", "この依頼は受注一覧から消える。品物は残る。", Withdraw,
                    () => ErrandOptions(q, cancel)), Coral));
        }
        Open($"{ErrandType(q.Kind)}の依頼    /    {q.GoalText(g)}", options, cancel);
    }
}
