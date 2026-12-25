using static Resanagia.Ink;

namespace Resanagia;

internal sealed partial class Adventure
{
    void PrisonMenu()
    {
        var people = g.Actors.Where(a => a.Alive && !Perception.Hidden(g, a) && (a.Detained || a.Distance(P) <= 1 && Detention.Eligible(a) && !a.Companion))
            .OrderByDescending(a => a.Detained).ThenBy(a => a.Distance(P));
        var rows = people.Select(a =>
        {
            bool near = a.Distance(P) <= 1;
            string state = a.Detained ? Detention.Label(a) : Detention.Vulnerable(a) ? "拘束可" : "自由";
            string location = a.Z == P.Z ? Bearing(a.X, a.Y) : Game.LevelName(a.Z);
            return new Row($"[{state}]  {a.Name}  {location}", Profile(a) +
                (near ? "\n\n[Enter] 処遇を選択" : $"\n\n{Whereabouts(a)}    隣接時に操作可能"),
                near ? () => { if (a.Detained) CaptiveMenu(a); else Meet(a); }
            : null, a.Unrest >= 70 ? Coral : Paper);
        }).ToList();
        rows.Add(new("拘束と収容について", "隣接した成人の人型 NPC を麻痺・意識不明の間に拘束できる。街での襲撃には衛兵が反応する。\n\n[I] で檻を置くか、壁と扉の小部屋に連行し、[P → 捕虜と待遇] で収容。階を移ったり連行相手を置き去りにしたりすると逃げ出す。\n\n面会は１時間おき。意志が尽きると奴隷として同行させられる。待遇を放置すると反乱を起こす。", null, Dim));
        Open("捕虜と待遇", rows);
    }

    void CaptureOptions(Actor a, List<Row> menu)
    {
        if (!Detention.Eligible(a) || a.Companion) return;
        if (Detention.Vulnerable(a))
            menu.Add(new("拘束して連行する", "拘束した相手の処遇は [P → 捕虜と待遇] から選べる。", () =>
                Act(() => Detention.Capture(g, a)), Gold));
        else if (a.HasVitality)
        {
            bool known = CreatureLore.Certain(g, a);
            string chance = known ? $"{Detention.SubdueChance(g, a)}%" : "不明";
            string wake = known ? $"{a.WakeHp}以上" : "最大値の半分以上";
            menu.Add(new("気絶を試みる", $"制圧 Lv {Talents.Level(P, Talent.制圧)}    成功率 {chance}\n\n部位を傷つけずに全体HPを0にする。{wake}に戻るまで意識不明。失敗しても相手や衛兵が敵対する。", () =>
                Confirm("気絶を試みる", "相手や街の衛兵が敵対します。", () => Act(() => Detention.Subdue(g, a))), Coral));
        }
    }

    void CaptiveMenu(Actor a)
    {
        var rows = new List<Row>();
        string status = Profile(a);
        if (a.CustodyState == Custody.Escort)
        {
            foreach (var cage in Detention.Cages(g))
                rows.Add(new("檻に入れる    " + Bearing(cage.X, cage.Y), status, () =>
                    Act(() => Detention.Confine(g, a, cage)), Gold));
            rows.Add(new("独房に収容する", "壁と扉で囲んだ小部屋の中に相手がいる必要がある。檻なら市場で購入し、床に置いてから使う。", () =>
                Act(() => Detention.Confine(g, a))));
        }
        if (a.CustodyState is Custody.Cage or Custody.Cell)
        {
            string timing = g.Turn < a.NextAudience ? $"次の面会まで {(a.NextAudience - g.Turn) * 5} 分" : "今は面会できる。";
            if (a.Unconscious) rows.Add(new("意識不明", status + "\n全体HPが半分以上に戻るまで面会できない。", null, Dim));
            else if (a.Will > 0)
            {
                rows.Add(new("話し合う", status + "\n\n" + timing + "\n意志 −15、反乱度 −3", () => Act(() => Detention.Speak(g, a, false)), Aqua));
                rows.Add(new("拷問する", status + "\n\n" + timing + "\n意志 −35、反乱度 ＋19", () =>
                    Confirm("拷問する", "反乱の危険が高まります。", () => Act(() => Detention.Speak(g, a, true))), Coral));
            }
            else rows.Add(new("奴隷として同行させる", status + "\n\n自由を奪ったまま同行させる。反乱度が 100 になると敵対する。",
                () => Act(() => Detention.Enslave(g, a)), Gold));
        }
        string care = status + $"\n\n待遇改善の残り {Math.Max(0, a.CaredUntil - g.Turn) * 5} 分\n3 時間ごとに反乱度を更新。空腹、負傷で悪化。";
        rows.Add(new("食事を与える", care + "\n食料 1 個、反乱度 −12", () => Act(() => Detention.Care(g, a, false))));
        rows.Add(new("待遇を改善する    5 G", care + "\n12 時間の待遇改善、反乱度 −20", () => Act(() => Detention.Care(g, a, true))));
        rows.Add(new("解放する", "拘束を解き、自由にする。", () => Act(() => Detention.Release(g, a)), Aqua));
        Open(a.Name + "    /    " + Detention.Label(a), rows, PrisonMenu);
    }
}
