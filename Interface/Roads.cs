using static Resanagia.Ink;

namespace Resanagia;

internal sealed partial class Adventure
{
    void RoadActions(Actor a, List<Row> menu)
    {
        if (a.BandId != 0 && g.Camps.Find(c => c.Id == a.BandId) is { } camp)
            menu.Add(new("賊の素性を調べる", $"{camp.Name}    {camp.Year}年\n{camp.Origin}\n\n根城  {Bearing(camp.X, camp.Y)}\n\n" +
                "周りの賊を倒し、旗のそばで [Shift+B] を押すと根城を破壊できる。\n\n[Enter] 地図を見る", () => Atlas(camp.X, camp.Y, camp.Name + "の根城"), Coral));
        if (a.CaravanId == 0 || a.Hostile || g.Caravans.Find(c => c.Id == a.CaravanId) is not { } party) return;
        var way = g.Ways[party.Way];
        string goal = g.Site(party.Direction > 0 ? way.B : way.A)!.Name;
        string text = $"{way.Name}\n{goal}へ向かう隊商。これまでの入市は{party.Visits}回。\n\n";
        if (a.Id == party.MerchantId)
            menu.Add(new("行き先と道筋を聞く", text + "出発地と目的地を地図に記してもらう。行商人はしばらく足を止めてくれる。",
                () => Act(() => Roads.Discuss(g, a)), Gold));
        else
            menu.Add(new("隊商について", text + "取引や街のことは行商人に聞こう。", null, Dim));
    }

    bool CampMenu()
    {
        var c = g.Camps.Find(c => !c.Destroyed && P.Distance(c.X, c.Y, 0) <= 1);
        if (c == null) return false;
        int guards = g.Actors.Count(a => a.Alive && !a.Detained && a.BandId == c.Id && a.Distance(c.X, c.Y, 0) <= 12);
        string text = $"{c.Year}年   {c.Origin}\n\n周囲の賊  {guards}人    埋められた装備  {c.Spoils.Count}点\n\n" +
            "周囲の賊がいなくなれば旗と防壁を崩せる。根城を壊すと賊の補充が止まり、奪われた装備が旗の下から見つかる。";
        Open(c.Name + "の根城", [
            new("根城を破壊する", text, () => Confirm("根城を破壊する", text, () => Act(() => Roads.Destroy(g, c))), Coral),
            new("離れる", text, CloseMenu)
        ]);
        return true;
    }
}
