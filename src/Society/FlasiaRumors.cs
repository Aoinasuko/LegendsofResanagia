namespace Resanagia;

public static partial class Society
{
    internal const int FlasiaRange = 1000;

    static int FlasiaMinutes(Game g) => (Flasias.NextDay(g) - Markets.Date(g)) * 1440 - g.Minute;

    internal static string FlasiaDeadline(Game g)
    {
        int minutes = FlasiaMinutes(g);
        return Loc.T("FlasiaLead.Time", minutes / 1440, minutes / 60 % 24, minutes % 60);
    }

    internal static IEnumerable<Site> FlasiaLeads(Game g, Actor broker)
    {
        // The turn spent buying the lead must not consume its remaining lifetime.
        if (g.Site(broker.SiteId)?.IsTown != true) return [];
        int ticks = (int)Math.Floor(g.PendingTime + (double)Difficulty.Time(g) / Sim.Speed(g.Player) + 1e-9);
        if (FlasiaMinutes(g) <= ticks * Game.MinutesPerTurn) return [];
        var known = g.KnownSites().Select(s => s.Id).ToHashSet();
        return g.Sites.Where(s => s.IsFlasia && broker.Distance(s.X, s.Y) <= FlasiaRange && !known.Contains(s.Id))
            .OrderBy(s => broker.Distance(s.X, s.Y)).ThenBy(s => s.Id);
    }

    internal static bool BuyFlasiaLead(Game g, Actor broker, Site site)
    {
        int fee = SocialServices.Flasia;
        if (!Broker(g, broker, fee) || !FlasiaLeads(g, broker).Contains(site)) return false;
        var lead = new Rumor
        {
            LocationAnchorId = broker.SiteId, SiteId = site.Id, Name = site.Name, X = site.X, Y = site.Y,
            Level = 3, Sources = [broker.Id]
        };
        g.Rumors.Add(lead);
        g.Player.Gold -= fee;
        broker.Gold += fee;
        g.Log(RumorText(g, lead));
        if (ModHooks.Active) ModHooks.Information(g, broker, "Flasia", fee);
        return true;
    }
}
