namespace Resanagia;

public sealed class Request_Flasia : Request_Behavior
{
    // Keep the regular board intact. Each site alerts one settlement, which
    // chooses a single contract from its nearest occupied distance band.
    internal static void Post(Game g)
    {
        // Founding a town at New Year can refresh boards before the quake.
        if (g.FlasiaCycle != Markets.Date(g) / Flasias.Period ||
            g.Errands.Any(q => q.Kind == ErrandKind.Flasia)) return;
        var sites = g.Sites.Where(s => s.IsFlasia && s.EndZ != 0 && s.FlasiaGuardianId != 0).ToArray();
        if (sites.Length == 0) return;
        int until = Flasias.NextDay(g);
        var taken = g.Errands.Select(q => q.ClientId).ToHashSet();
        var people = g.Actors.Where(a => !taken.Contains(a.Id) && Errands.Resident(a)).ToLookup(a => a.SiteId);
        var guards = g.Actors.Where(Guarding).Select(a => a.Id).ToHashSet();
        foreach (var rule in RequestRules.All.Values.Where(r => r.Handler is Request_Flasia))
        {
            var boards = g.Sites.Where(t => t.IsTown && (rule.Town == null || rule.Town == t.Kind) &&
                    ModApi.RandomFor(g, "Request." + rule.Id, t.Id, until).Next(100) < rule.Chance)
                .Select(t => (Town: t, Island: WorldGen.Landmass(g, t.X, t.Y),
                    Client: people[t.Id].FirstOrDefault(a => rule.Eligible(g, t, a))))
                .Where(b => b.Client != null && !g.Errands.Any(q => q.Kind == ErrandKind.Flasia && q.TownId == b.Town.Id)).ToArray();
            if (boards.Length == 0) continue;
            var alerts = sites.Where(s => guards.Contains(s.FlasiaGuardianId) &&
                    !g.Errands.Any(q => q.DestinationId == s.Id))
                .GroupBy(s =>
                {
                    int island = WorldGen.Landmass(g, s.X, s.Y);
                    return boards.MinBy(b => (b.Island != island,
                        Math.Max(Math.Abs(s.X - b.Town.X), Math.Abs(s.Y - b.Town.Y)), b.Town.Id));
                });
            foreach (var alert in alerts)
            {
                var town = alert.Key.Town;
                var client = alert.Key.Client!;
                var random = ModApi.RandomFor(g, "Offer." + rule.Id, town.Id, until);
                var nearby = ModApi.NearbyRequestTargets(town, alert);
                var site = nearby[random.Next(nearby.Length)];
                var q = rule.Create();
                q.TownId = town.Id;
                q.ClientId = client.Id;
                q.Kind = ErrandKind.Flasia;
                q.Until = until;
                q.TargetId = site.FlasiaGuardianId;
                q.Destination(site, site.EndZ);
                q.Goal = site.Name;
                q.Gold = Personality.Reward(client, q.Gold);
                g.Errands.Add(q);
                RequestRules.Changed(g, q, ErrandState.Posted);
            }
        }
    }

    static bool Guarding(Actor a) => a.Alive && a.Hostile && !a.Detained && !a.Companion;

    public override bool Valid(Game game, Errand q) =>
        game.Site(q.DestinationId) is { IsFlasia: true } site && site.EndZ == q.TargetZ &&
        site.FlasiaGuardianId == q.TargetId && (q.Slain || game.Actors.Exists(a => a.Id == q.TargetId && Guarding(a)));

    public override void Arrived(Game game, Errand q, Site? site, int z)
    {
        if (site == null || site.Id != q.DestinationId || z != q.TargetZ || q.Progress != 0) return;
        q.Progress = 1;
        game.Log(Loc.T("Request.Flasia.Arrived", site.Name, Game.LevelName(z)));
    }

    public override bool Ready(Game game, Errand q) => q.Progress > 0 && q.Slain;
}
