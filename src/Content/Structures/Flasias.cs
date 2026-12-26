using System.Text.Json.Serialization;

namespace Resanagia;

public partial class Game
{
    public int FlasiaRelicId;
    public int FlasiaCycle = -1;
    public int FlasiaWarningSite, FlasiaWarningStage;
    internal int FlasiaAlerts;
}

public partial class Tile
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool TowerRubble;
}

public partial class Item
{
    // Once taken, loot survives even if the traveller later drops it here.
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public int FlasiaCache;
}

internal static class Flasias
{
    internal const int Period = 15;
    internal static int NextDay(Game g) => (Markets.Date(g) / Period + 1) * Period;

    internal static void Begin(Game g)
    {
        g.FlasiaCycle = Markets.Date(g) / Period;
        g.FlasiaWarningSite = g.FlasiaWarningStage = 0;
        int start = g.Ground.Count;
        WorldGen.SpawnFlasias(g);
        for (int n = start; n < g.Ground.Count; n++)
        {
            var i = g.Ground[n];
            i.FlasiaCache = g.At(i.X, i.Y, i.Z).SiteId;
        }
    }

    internal static void Renew(Game g, bool silent = false)
    {
        // Lightweight simulations without a generated world have no seismic cycle.
        if (g.FlasiaCycle < 0 || g.FlasiaCycle == Markets.Date(g) / Period) return;
        var sites = g.Sites.Where(s => s.IsFlasia).ToArray();
        var ids = sites.Select(s => s.Id).ToHashSet();
        bool inside = ids.Contains(g.At(g.Player.X, g.Player.Y, g.Player.Z).SiteId);
        Errands.ExpireFlasias(g);
        g.Rumors.RemoveAll(r => ids.Contains(r.SiteId));
        g.VisitedSites.ExceptWith(ids);
        if (sites.Any(s => Math.Abs(s.X - g.MarkX) <= s.RadiusX && Math.Abs(s.Y - g.MarkY) <= s.RadiusY))
        {
            g.MarkX = g.MarkY = -1;
            g.MarkGuided = false;
            g.MarkName = "";
        }
        // Remove the destinations first. A landing must not rediscover them.
        g.Sites.RemoveAll(s => ids.Contains(s.Id));
        Stability.CollapseFlasias(g, sites, ids);
        Begin(g);
        if (!silent && (sites.Length > 0 || g.Sites.Any(s => s.IsFlasia)))
        {
            if (inside) g.FlasiaAlerts++;
            g.Log(Loc.T(inside ? "Flasia.Collapse" : "Flasia.Quake"), inside ? LogTone.Danger : LogTone.Notice);
        }
    }

    internal static void Warn(Game g)
    {
        if (g.FlasiaCycle < 0 || !g.Player.Alive) return;
        int days = NextDay(g) - Markets.Date(g);
        if (days != 1) return;
        var p = g.Player;
        int id = g.At(p.X, p.Y, p.Z).SiteId;
        // The most urgent warning also covers entering midway through a window.
        int stage = g.Minute >= 23 * 60 ? 3 : g.Minute >= 12 * 60 ? 2 : 1;
        if (id == 0 || id == g.FlasiaWarningSite && stage <= g.FlasiaWarningStage ||
            g.Site(id) is not { IsFlasia: true }) return;
        g.FlasiaWarningSite = id;
        g.FlasiaWarningStage = stage;
        g.FlasiaAlerts++;
        p.Sleep = 0;
        int left = 1440 - g.Minute;
        string remaining = left == 1440 ? Loc.T("Flasia.Day") :
            left % 60 == 0 ? Loc.T("Flasia.Hours", left / 60) : Loc.T("Flasia.Minutes", left);
        g.Log(Loc.T("Flasia.Warning", remaining), LogTone.Danger);
    }
}
