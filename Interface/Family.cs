using static Resanagia.Ink;

namespace Resanagia;

internal sealed partial class Adventure
{
    void FamilyActions(Actor a, List<Row> menu)
    {
        if (a.Hostile || a.Detained || a.Role is not (Role.Merchant or Role.Recruit or Role.Resident or Role.Guard)) return;
        if (Family.Candidate(g, P, a))
        {
            bool willing = a.Affinity >= Family.Marriage;
            menu.Add(new("婚姻を申し込む", $"友好度  {a.Affinity} / {Family.Marriage}\n\n" +
                (willing ? "互いの意志を確かめ、生涯を共にする。婚姻は年代記に残る。" :
                "まだ親しくないようだ。噂を聞いたり、食べ物を贈ったりして信頼を築こう。"),
                willing ? () => Confirm($"{a.Name}と結婚する", "互いに結婚を望んでいる。誓いを交わしますか？",
                    () => Act(() => Family.Marry(g, a)), () => Meet(a)) : null, willing ? Gold : Dim));
        }
        if (P.SpouseId == a.Id)
        {
            string command = a.Companion ? "この街で暮らす" : "一緒に旅をする";
            string detail = a.Companion ? "街か村で一行を離れ、ここに落ち着く。再び旅に誘うこともできる。" :
                "伴侶が現在の職を離れ、仲間として同行する。" +
                (a.Shop != null ? "店は新しい店主に引き継がれる。" : "");
            menu.Add(new(command, detail, () => Confirm(command, detail,
                () => Act(() => Family.TravelTogether(g, a)), () => Meet(a)), Gold));
        }
        menu.Add(new("家族と交友関係", Personality.Summary(a) + Family.Profile(a, g) +
            "\n\n[Enter] ほかの住民との相性と親しさを見る。", () => Relations(a, () => Meet(a)), Aqua));
    }

    void RestOptions(bool inn)
    {
        if (Here.Aquatic || Family.Partner(g) is not { } spouse) { Rest(inn); return; }
        string cost = inn ? "\n宿泊には 5 G 必要です。食事付き。" : "\n野外では敵の接近に注意。";
        Open(inn ? "宿屋での休息" : "伴侶との休息", [
            new("いつも通りに眠る", "休む時間を選びます。" + cost, () => Rest(inn)),
            new("熱い一夜を過ごす", $"{spouse.Name}とふたりで過ごし、8 時間眠ります。\n\n" +
                $"{(P.Sex == Sex.Female ? P.Name : spouse.Name)}が妊娠し、45 日後に子供が生まれます。" + cost,
                () => Act(() =>
                {
                    if (inn && P.Gold < 5) { g.Log("宿代が足りない。"); return false; }
                    if (!Family.Together(g, spouse)) return false;
                    if (inn) { P.Gold -= 5; P.Hunger = 100; }
                    Sim.Sleep(g, 8);
                    return true;
                }, false), Gold)
        ]);
    }

    void FamilyBook() => Relations(P, Party);

    void Relations(Actor subject, Action cancel)
    {
        List<Row> entries = [new(subject.DisplayName(g), Profile(subject), null, Gold)];
        HashSet<int> shown = [subject.Id];
        void Relative(int id, string name, string label, int color = Aqua)
        {
            if (id <= 0 || !shown.Add(id)) return;
            Actor? other = Family.Member(g, id);
            if (other != null && Perception.Hidden(g, other)) { entries.Add(new("何か", Profile(other), null, Dim)); return; }
            bool alive = other?.Alive == true;
            string relation = subject.Bonds?.TryGetValue(id, out int score) == true ? $"    親しさ {score}" : "";
            string caption = $"{label}    {name}{relation}";
            string detail = alive ? $"\n\n{Whereabouts(other!)}" : "\n\n故人";
            string comparison = "";
            if (subject != P && other != null && other != P && subject.Traits.Count > 0 && other.Traits.Count > 0)
            {
                int fit = Personality.Compatibility(subject, other);
                bool feud = subject.Bonds?.GetValueOrDefault(id) <= Personality.FeudThreshold;
                string impression = feud ? "険悪" : fit >= 65 ? "気が合う" : fit <= 35 ? "気が合わない" : "ふつう";
                if (relation == "") relation = "    まだ交流がない";
                comparison = $"{subject.DisplayName(g)}との相性  {fit} / 100\n{impression}{relation}\n\n";
                caption = $"{Column(feud ? "険悪" : label, 8)}{Column(Grid.Cut(name, 26), 30)}相性 {fit,3}";
            }
            entries.Add(new(caption, other == null ? name + detail : comparison + Profile(other) + detail,
                alive ? () => Atlas(other!.X, other.Y, name) : null, alive ? color : Dim));
        }
        if (subject.Parents is { } line)
        {
            Relative(line.Mother, line.MotherName, "母");
            Relative(line.Father, line.FatherName, "父");
        }
        Relative(subject.SpouseId, subject.SpouseName, "伴侶");
        foreach (Actor child in g.Actors.Append(P).Where(a => Family.SonOrDaughter(subject, a)))
            Relative(child.Id, child.Name, "子");
        if (subject.Bonds != null)
            foreach (var bond in subject.Bonds.OrderByDescending(pair => pair.Value))
                if (Family.Member(g, bond.Key) is { } friend)
                    Relative(friend.Id, friend.Name, "知人", Paper);
        if (subject != P)
            foreach (var other in g.Actors.Where(a => a.Alive && !a.Hostile && !a.Detained &&
                (subject.Companion && a.Companion || subject.SiteId != 0 && a.SiteId == subject.SiteId) &&
                a.Role is Role.Resident or Role.Guard or Role.Merchant or Role.Recruit))
                Relative(other.Id, other.Name, subject.Companion ? "仲間" : "住民", Paper);
        string heading = subject == P ? "家系と婚姻" : "家族と交友関係";
        Open($"{heading}    /    {subject.DisplayName(g)}", entries, cancel, 0, "[Enter] 生存者の位置を地図で確認");
    }

    static string Inheritance(Actor child)
    {
        var equipment = Society.Equipped(child).Select(i => $"{Gear.SlotLabel(child, i)}   {i.Label}");
        var list = new List<string>();
        void Add(IEnumerable<Item> items, string indent)
        {
            foreach (var (item, count) in Inventory.Stacks(items))
            {
                list.Add(indent + item.Label + (count > 1 ? $" ×{count}" : ""));
                if (item.Contents.Count > 0) Add(item.Contents, indent + "    ");
            }
        }
        Add(child.Bag, "");
        var active = SkillDefinitions.All.Where(s => s.Practiced(child) || s.Level(child) > 1);
        var practice = active.Where(s => s.Kind == SkillKind.Weapon).Select(s => $"{s.Name}  Lv {s.Level(child)}");
        var talents = active.Where(s => s.Kind != SkillKind.Weapon &&
                (s.Kind != SkillKind.Spell || child.Skills.Contains(s.Id) || s.Practiced(child)))
            .Select(s => $"{s.Name}  Lv {s.Level(child)}");
        return "\n\n武器の熟練度\n" + string.Join("、", practice.DefaultIfEmpty("すべて Lv 1")) +
            "\n\n行動・呪文の熟練度\n" + string.Join("、", talents.DefaultIfEmpty("すべて Lv 1")) +
            "\n\n装備\n" + string.Join("\n", equipment.DefaultIfEmpty("なし")) +
            "\n\n持ち物\n" + string.Join("\n", list.DefaultIfEmpty("なし"));
    }

    void SelectHeir()
    {
        var children = g.Actors.Where(a => a.Alive && Family.SonOrDaughter(P, a)).ToArray();
        if (children.Length == 0) { Registration(true); return; }
        var rows = children.Select(child => new Row($"{child.DisplayName(g)}    {child.Age}歳",
            "この子の現在地、能力、傷、持ち物で旅を続ける。\n" +
            $"{Whereabouts(child)}    {child.Gold} G\n\n" + Profile(child) + Inheritance(child),
            () => Inherit(child), Gold)).ToList();
        rows.Add(new("新しい旅人を作る", "実子は引き続きこの世界で暮らす。別の人物を作成して旅を始める。",
            () => Registration(true), Paper));
        Open($"第{g.Generation}代    /    {P.Name}の遺志を継ぐ者    {g.Year}年", rows, ToTitle, 0, "[Esc] 保存してタイトルへ");
    }

    void Inherit(Actor heir)
    {
        if (!g.AwaitingHeir || !heir.Alive || !Family.SonOrDaughter(P, heir) || !g.Actors.Remove(heir)) return;
        string parent = P.Name;
        // Promote the living actor by identity. No starting kit or duplicate inventory.
        g.Player = heir;
        g.ChartSurroundings();
        heir.Role = Role.Player;
        heir.Glyph = '@'; heir.Color = Sun;
        heir.SiteId = 0; heir.Facility = Facility.None;
        heir.Companion = heir.Hostile = false;
        heir.Sleep = 0;
        foreach (var a in g.Actors)
            if (a.Bonds?.TryGetValue(heir.Id, out int score) == true) a.Affinity = score;
        g.AwaitingHeir = false;
        g.PendingTime = 0;
        succession = false;
        page = Page.Play;
        active = true;
        string text = $"{parent}の子、{heir.Name}が第{g.Generation}代の旅人として歩み出した。";
        g.History.Add(new(g.Year, text));
        g.Log(text);
        SaveAtExit();
    }
}
