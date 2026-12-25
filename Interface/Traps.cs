using static Resanagia.Ink;

namespace Resanagia;

internal sealed partial class Adventure
{
    static string SearchHint => $"見通せる周囲{Traps.Radius}マスと手持ちの容器を１行動で探す。探知と器用が高いほど罠や隠し扉を発見しやすい。";

    static string TrapInfo(Trap trap) =>
        $"【発見済み】{trap.Name}\n{trap.Description}\n\n[c] 足元・隣接マス・手持ちの罠を解除";

    void DisarmMenu()
    {
        var targets = Traps.Nearby(g).OrderBy(t => P.Distance(t.X, t.Y)).ToArray();
        if (targets.Length == 0)
        {
            CloseMenu();
            g.Log("解除できる罠がない。[s] で探知し、発見した罠の隣まで近づこう。");
            return;
        }
        Open($"罠の解除    /    探知 Lv {Talents.Level(P, Talent.探知)}    器用 {Stats.Value(P, Stat.器用)}",
            targets.Select(t =>
            {
                bool carried = t.Box != null && P.Bag.Contains(t.Box);
                string place = carried ? "手持ち" : P.Distance(t.X, t.Y) == 0 ? "足元" : Bearing(t.X, t.Y);
                string source = t.Box?.Label ?? "床";
                string details = $"{place}の{source}\n\n{t.Trap.Name}    {t.Trap.Description}\n\n" +
                    $"解除成功率   {Traps.Chance(g, t.Trap)}%\n失敗すると、あなたに罠が発動する。";
                return new Row($"{Column(place, 12)}{t.Trap.Name}    {source}", details,
                    () => Act(() => Traps.Disarm(g, t)), t.Box == null ? Coral : Gold);
            }), null, 0, "[Enter] 解除を試みる    [Esc] 戻る");
    }
}
