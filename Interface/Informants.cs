using static Resanagia.Ink;
namespace Resanagia;

internal sealed partial class Adventure
{
    const string JournalTabs = "[Tab] 追跡中 / 不要な情報 / 生活の知恵 / 生物";
    static string JobName(Actor a) => a.Informant && a.Facility == Facility.Tavern ? "情報屋" : Roles[(int)a.Role];

    void Notes()
    {
        var notes = P.FieldNotes.AsEnumerable().Reverse().Select(n => new Row(n.Title, n.Text, null, Moss)).ToList();
        if (notes.Count == 0) notes.Add(new("まだ記録はない", "酒場の入口で [T] → 情報屋 → 生活の知恵。"));
        Open("情報一覧    /    生活の知恵", notes, null, 0, JournalTabs, () =>
        {
            if (TabStep < 0) Journal(true); else CreatureBook();
        });
    }

    IEnumerable<Actor> Sightings()
    {
        CreatureLore.ObserveVisible(g);
        return g.Actors.Where(a => g.CreatureRecords.ContainsKey(a.Id))
            .OrderByDescending(a => a.Alive && Sim.CanSee(g, a))
            .ThenByDescending(a => g.CreatureRecords[a.Id].Number);
    }

    string SightingName(Actor a) => $"第{g.CreatureRecords[a.Id].Number}号  {a.DisplayName(g)}" + (a.Alive ? "" : "（死亡）");

    void CreatureBook(Actor? focus = null)
    {
        var seen = Sightings().ToList();
        var entries = seen.Select(a => new Row($"[{CreatureLore.Label(g, a)}]  {SightingName(a)}",
            Profile(a) + $"\n\n初見    {g.CreatureRecords[a.Id].FirstSight}", null,
            !a.Alive ? Dim : CreatureLore.Certain(g, a) ? Aqua : a.Hostile ? Coral : Paper)).ToList();
        if (entries.Count == 0) entries.Add(new("記録はまだない",
            "視界に入った生物を一体ずつ記録する。\n交戦すると知識が深まり、次の旅人にも伝わる。"));
        Open("情報一覧    /    生物", entries, null, focus == null ? 0 : seen.IndexOf(focus), JournalTabs, () =>
        {
            if (TabStep < 0) Notes(); else Journal();
        });
    }

    void CreatureOffers(Actor broker, int selected = 0)
    {
        int limit = CreatureLore.Limit(broker);
        var options = Sightings().Where(a => !Perception.Hidden(g, a) && !CreatureLore.Certain(g, a)).OrderBy(a => a.Level > limit);
        var offers = options.Select((a, index) =>
        {
            bool available = a.Level <= limit;
            int price = CreatureLore.Price(a);
            string cost = !available ? "調査不可" : $"{price} G";
            string info = !available ? $"この情報屋が調べられる上限は Lv {limit}。" :
                $"【{CreatureLore.Label(g, a)} → 確信的】    {price} G\n手持ち    {P.Gold} G";
            string detail = info + $"\n初見    {g.CreatureRecords[a.Id].FirstSight}\n\n{Profile(a)}";
            void Buy()
            {
                bool bought = false;
                Act(() => bought = Society.BuyCreatureLore(g, broker, a));
                if (bought && page == Page.Play) CreatureBook(a);
            }
            void Ask() => Confirm("生物の調査を依頼", $"{SightingName(a)}\n{info}\n\n{broker.Name}に調査を依頼しますか？",
                Buy, () => CreatureOffers(broker, index));
            bool payable = available && P.Gold >= price;
            if (available && !payable) detail = "ゴールドが足りない。\n" + detail;
            return new Row($"{cost}   {SightingName(a)}", detail, payable ? Ask : null, payable ? Gold : Dim);
        }).ToList();
        if (offers.Count == 0) offers.Add(new("未調査の相手はいない",
            "一度でも視界に入った生物を調べられる。\n確信的な情報は [J] の生物タブで確認できる。"));
        Open($"生物の調査    /    Lv {limit} まで    /    手持ち {P.Gold} G", offers, () => Meet(broker), selected);
    }

    void InformantActions(Actor a, List<Row> menu)
    {
        if (!a.Informant || a.Facility != Facility.Tavern) return;
        string balance = $"\n\n手持ち    {P.Gold} G\n[J] 情報一覧で読み返せる。";
        void Offer(Intelligence type, string name, string text, int color) =>
            menu.Add(new($"{name}    {Society.Fee(type)} G", text + balance + "\n新しい情報がなければ無料。",
                () => Act(() => Society.BuyInformation(g, a, type)), color));

        Offer(Intelligence.Hearsay, "旅人の噂", "まだ知らない話をひとつ買う。曖昧な手掛かりから、大まかな方角が分かる。", Gold);
        Offer(Intelligence.Investigation, "裏を取った情報", "未解決の話をひとつ調査。通常は確実な位置が分かり、裏付けが少なくても明確な情報を得られる。", Aqua);
        Offer(Intelligence.Lesson, "生活の知恵", "植物の生態、料理、製薬、魔法書と巻物の製法のうち、ひとつを学べる。\n製法は [Shift+F] ですぐに使える。", Moss);
        menu.Add(new("生物の調査を依頼", "一度でも視界に入った個体の知識を確信的にする。\n" +
            $"対象の Lv × 5 G で、情報屋の Lv を 10 上回る相手まで。今回は Lv {CreatureLore.Limit(a)} まで調査可能。" +
            balance, () => CreatureOffers(a), Aqua));
        menu.Add(new("情報屋に鑑定を依頼    5 G", $"支払いの済んだ、未鑑定の所持品を調べる。\n\n手持ち    {P.Gold} G", () =>
            Open("情報屋の鑑定    /    1 点 5 G", Appraisable().Select(i =>
                new Row((P.Bag.Contains(i) ? "" : "装  ") + i.Label, ItemText(i), () => Act(() => Society.Appraise(g, a, i)))), () => Meet(a)), Gold));
    }
}
