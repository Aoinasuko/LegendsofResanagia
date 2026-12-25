namespace Resanagia;

// A warning only concerns the individual who destroyed this town. The actor
// and town IDs outlive name changes, dynasties, and the player's next life.
public sealed record Testimony(int Hero, int Origin, int Witness);
public sealed record Courier(Testimony News, int Nation, int Destination, long Due, bool ToCourt);
public sealed class Flight
{
    public required Testimony News { get; init; }
    public int Destination;
}

public partial class Actor
{
    public Flight? Flight;
    public int Quarry;
}

public partial class Site
{
    public Testimony? Warning;
    public int HarvestWarnings;
}

public partial class Nation
{
    public Testimony? Warrant;
}

public partial class Game
{
    public List<Courier> Couriers = [];
    public List<int> Raids = [];
}

internal static class Justice
{
    internal static bool Citizen(Actor a) => !a.Companion && !a.Detained && a.CaravanId == 0 && a.BandId == 0 &&
        a.Role is Role.Resident or Role.Merchant or Role.Guard or Role.Recruit;

    public static void OnDeath(Game g, Actor victim, Actor? killer)
    {
        if (victim.SiteId == 0 || !Citizen(victim) || g.Site(victim.SiteId) is not { IsTown: true } town) return;
        if (!g.Raids.Contains(town.Id))
        {
            if (killer != g.Player && killer?.Companion != true || killer == victim) return;
            g.Raids.Add(town.Id);
            if (ModHooks.Active) ModHooks.Law(g, JusticeEvent.Raid, town);
            string report = $"{g.Player.Name}の一行が{town.Name}の{victim.DisplayName(g)}を殺害し、襲撃が始まった。";
            WorldGen.Record(g, "の襲撃", report, town.Id);
            g.Log(report);
            foreach (var a in g.Actors)
            {
                if (!a.Alive || a.SiteId != town.Id || !Citizen(a)) continue;
                a.Affinity = -100;
                if (a.Role != Role.Guard) continue;
                a.Hostile = true;
                a.Sleep = 0;
                a.Alert = JusticeRules.For(g, town).Alert;
                a.Pursuit = new(g.Player.Id, g.Player.X, g.Player.Y, g.Player.Z, g.Turn);
            }
            if (Defended(g, town.Id)) g.Log(Loc.T("Log.Justice.OnDeath.01", town.Name));
        }
        ResolveRaids(g);
    }

    static bool Defended(Game g, int id) => g.Actors.Any(a => a.SiteId == id && a.Role == Role.Guard &&
        a.Alive && Citizen(a) && !Sim.Immobilized(a));

    // The last guard can be taken out without a killing blow, e.g. by paralysis or capture.
    public static void ResolveRaids(Game g)
    {
        for (int i = g.Raids.Count - 1; i >= 0; i--)
        {
            int id = g.Raids[i];
            if (g.Site(id) is { IsTown: true } town && (Defended(g, id) || !WorldGen.Sack(g, town))) continue;
            g.Raids.RemoveAt(i);
        }
    }

    static Site? Refuge(Game g, Actor witness, int origin)
    {
        int nation = g.Site(origin)!.NationId;
        return g.Sites.Where(t => t.Id != origin && t.IsTown)
            .OrderByDescending(t => t.NationId == nation)
            .ThenBy(t => witness.Distance(t.X, t.Y)).FirstOrDefault();
    }

    public static void Flee(Game g, Site origin)
    {
        int count = 0;
        foreach (var a in g.Actors)
        {
            if (a.SiteId != origin.Id || !a.Alive || !Citizen(a)) continue;
            var town = Refuge(g, a, origin.Id);
            if (town == null) continue;
            var news = new Testimony(g.Player.Id, origin.Id, a.Id);
            a.Flight = new() { News = news, Destination = town.Id };
            if (ModHooks.Active) ModHooks.Law(g, JusticeEvent.WitnessFled, origin, news);
            a.SiteId = 0;
            a.Role = Role.Resident;
            a.Facility = Facility.None;
            a.Affinity = -100;
            a.Hostile = false;
            a.Sleep = 0;
            a.Pursuit = null;
            a.Background += $"{origin.Name}の襲撃を生き延びた。";
            count++;
        }
        if (count > 0) g.Log(Loc.T("Log.Justice.Flee.01", count));
    }

    public static Site? Destination(Game g, Actor a, Flight flight)
    {
        if (g.Site(flight.Destination) is { IsTown: true } town) return town;
        var next = Refuge(g, a, flight.News.Origin);
        if (next != null)
        {
            flight.Destination = next.Id;
        }
        return next;
    }

    static void Resettle(Actor a, Site town)
    {
        a.Flight = null;
        a.SiteId = town.Id;
        a.Facility = Facility.Home;
        (a.HomeX, a.HomeY, a.HomeZ) = (a.X, a.Y, a.Z);
        a.Pursuit = null;
        a.Hostile = false;
    }

    static Site? Court(Game g, int nation) => g.Sites.Where(s => s.IsTown && s.NationId == nation)
        .OrderByDescending(s => s.Kind == SiteKind.Town).ThenBy(s => s.Founded).ThenBy(s => s.Id).FirstOrDefault();

    public static void Arrived(Game g, Actor a, Site town)
    {
        if (a.Flight is not { } flight || !a.Alive || a.Detained || !town.IsTown ||
            town.Id != flight.Destination || a.Z != 0 || g.At(a.X, a.Y).SiteId != town.Id) return;
        Resettle(a, town);
        var news = flight.News;
        if (news.Hero != g.Player.Id || Wanted(g, town.Id)) return;
        town.Warning = news;
        if (ModHooks.Active) ModHooks.Law(g, JusticeEvent.Testified, town, news);
        string report = $"{a.DisplayName(g)}が{town.Name}に逃げ込み、{g.Player.Name}による{g.Site(news.Origin)!.Name}襲撃を証言した。";
        WorldGen.Record(g, "の訴え", report, town.Id);
        g.Log(report);
        Watch(g);
        var nation = g.Nations.Find(n => n.Id == town.NationId);
        if (nation == null || nation.Warrant?.Hero == news.Hero || Court(g, nation.Id) is not { } court) return;
        if (!g.Couriers.Any(c => c.ToCourt && c.Nation == nation.Id && c.News.Hero == news.Hero))
            g.Couriers.Add(new(news, nation.Id, court.Id, g.Turn + JusticeRules.Delay(g, town, court), true));
    }

    public static bool Wanted(Game g, int siteId) => siteId != 0 && g.Site(siteId) is { IsTown: true } town
        && (town.Warning?.Hero == g.Player.Id || g.Raids.Contains(siteId));

    public static bool Refuses(Game g, Actor a) => !a.Companion && (a.Flight != null ||
        Wanted(g, a.SiteId) || a.CaravanId != 0 && a.Z == 0 && Wanted(g, g.At(a.X, a.Y).SiteId));

    public static string Notice(Game g, Site town)
    {
        if (g.Raids.Contains(town.Id)) return Loc.T("Text.Justice.Notice.01");
        if (!Wanted(g, town.Id)) return "";
        var news = town.Warning!;
        string court = g.Nations.Any(n => n.Id == town.NationId && n.Warrant?.Hero == g.Player.Id)
            ? Loc.T("Text.Justice.Notice.02") : Loc.T("Text.Justice.Notice.03");
        return Loc.T("Text.Justice.Notice.04", g.Site(news.Origin)?.Name, court);
    }

    public static void Watch(Game g)
    {
        var p = g.Player;
        if (!p.Alive || p.Z != 0 || g.Site(g.At(p.X, p.Y).SiteId) is not { IsTown: true } town ||
            town.Warning?.Hero != p.Id) return;
        int responders = 0;
        foreach (var a in g.Actors)
        {
            if (!a.Alive || a.Detained || a.SiteId != town.Id || a.Companion ||
                a.Role is not (Role.Guard or Role.Recruit)) continue;
            if (!a.Hostile) responders++;
            a.Hostile = true; a.Affinity = -100; a.Sleep = 0; a.Alert = JusticeRules.For(g, town).Alert;
            a.Pursuit = new(p.Id, p.X, p.Y, p.Z, g.Turn);
        }
        if (responders > 0) g.Log(Loc.T("Log.Justice.Watch.01", town.Warning!.OriginName(g), town.Name));
    }

    static string OriginName(this Testimony news, Game g) => g.Site(news.Origin)!.Name;

    public static void Tick(Game g)
    {
        ResolveRaids(g);
        Watch(g);
        for (int i = g.Couriers.Count - 1; i >= 0; i--)
        {
            var c = g.Couriers[i];
            if (c.Due > g.Turn) continue;
            g.Couriers.RemoveAt(i);
            var nation = g.Nations.Find(n => n.Id == c.Nation);
            if (c.News.Hero != g.Player.Id || nation == null || nation.Ruined != 0) continue;
            if (!c.ToCourt)
            {
                if (g.Site(c.Destination) is { IsTown: true } s && s.NationId == nation.Id && !Wanted(g, s.Id))
                {
                    s.Warning = c.News;
                    if (ModHooks.Active) ModHooks.Law(g, JusticeEvent.Reported, s, c.News);
                    g.Log(Loc.T("Log.Justice.Tick.01", s.Name, g.Player.Name));
                    Watch(g);
                }
                continue;
            }
            if (nation.Warrant?.Hero == g.Player.Id || Court(g, nation.Id) is not { } court) continue;
            var law = JusticeRules.For(g, court);
            if (!law.Dispatch || law.Handler is { } h && !SocietyExtensions.Call(g, h,
                () => h.Dispatch(g, court, nation, c.News), true)) continue;
            // A newly founded country may still be waiting for its first ruler.
            if (nation.Sovereign == null || Society.SendExpedition(g, court, nation) == 0)
            {
                g.Couriers.Add(c with { Due = g.Turn + law.Delay });
                continue;
            }
            nation.Warrant = c.News;
            court.Warning = c.News;
            if (ModHooks.Active) ModHooks.Law(g, JusticeEvent.Warrant, court, c.News);
            if (law.Broadcast)
                foreach (var s in g.Sites.Where(s => s.IsTown && s.NationId == nation.Id && !Wanted(g, s.Id)))
                    g.Couriers.Add(new(c.News, nation.Id, s.Id, g.Turn + JusticeRules.Delay(g, court, s), false));
            string order = $"{nation.Name}の君主{nation.Sovereign.Name}が{c.News.OriginName(g)}の襲撃を受け、{court.Name}から{g.Player.Name}の討伐隊を出した。";
            WorldGen.Record(g, "討伐令", order, court.Id);
            g.Log(order);
            Watch(g);
        }
    }

    public static void Succession(Game g)
    {
        g.Raids.Clear();
        g.Couriers.Clear();
        foreach (var s in g.Sites)
        {
            var previous = s.Warning;
            s.Warning = null;
            s.HarvestWarnings = 0;
            if (ModHooks.Active && previous != null) ModHooks.Law(g, JusticeEvent.Pardon, s, previous);
        }
        foreach (var n in g.Nations) n.Warrant = null;
        foreach (var a in g.Actors)
        {
            if (a.Flight == null && a.Quarry == 0) continue;
            var town = a.Flight is { } flight ? Destination(g, a, flight) : null;
            a.Flight = null;
            a.Quarry = 0;
            if (!a.Alive || a.Detained || a.Companion) continue;
            a.Hostile = false;
            a.Pursuit = null;
            (a.HomeX, a.HomeY, a.HomeZ) = (a.X, a.Y, a.Z);
            if (town == null) continue;
            foreach (var cell in g.Cells(town, 0))
            {
                if (cell.Tile is not { Walkable: true, Facility: Facility.None, Terrain: not Terrain.Door } ||
                    g.Occupant(cell.X, cell.Y) != null) continue;
                (a.X, a.Y, a.Z) = (cell.X, cell.Y, 0);
                Resettle(a, town);
                break;
            }
        }
    }
}

public static partial class Society
{
    internal static void WitnessHarvest(Game g, Site site, int x, int y)
    {
        var p = g.Player;
        if (!site.IsTown || site.PlayerFounded || p.Z != 0 || site.HarvestWarnings >= 2) return;
        bool Local(Actor a) => a.SiteId == site.Id && a.Alive && Justice.Citizen(a);
        var witness = g.Actors.Find(a => Local(a) && Sim.SeesAction(g, a, p, x, y));
        if (witness == null) return;

        // Count a harvest once, even when several people saw it.
        if (++site.HarvestWarnings == 1)
        {
            g.Log(Loc.T("Harvest.Warning", witness.DisplayName(g), site.Name));
            return;
        }
        var sighting = new Sighting(p.Id, p.X, p.Y, p.Z, g.Turn);
        int alert = JusticeRules.For(g, site).Alert;
        foreach (var a in g.Actors)
        {
            if (!Local(a)) continue;
            a.Affinity = -100;
            a.Hostile = true;
            a.Alert = alert;
            if (a.Role == Role.Guard) a.Sleep = 0;
            a.Pursuit = sighting;
        }
        g.Log(Loc.T("Harvest.Hostile", site.Name));
    }

    internal static int SendExpedition(Game g, Site court, Nation nation)
    {
        int count = 0;
        var spots = g.Cells(court, 0).Where(c => c.Tile is
        {
            Walkable: true, Facility: Facility.None,
            Terrain: not (Terrain.Door or Terrain.Lava), Aquatic: false
        } && c.Tile.ShelfId == 0 &&
                g.Player.Distance(c.X, c.Y, 0) != 0 && g.Occupant(c.X, c.Y) == null)
            .OrderBy(c => Math.Abs(c.X - court.X) + Math.Abs(c.Y - court.Y)).Take(JusticeRules.For(g, court).Troops);
        foreach (var cell in spots)
        {
            var soldier = Person(g, court, cell.X, cell.Y, Role.Guard, Facility.None);
            soldier.Name = "討伐隊・" + soldier.Name;
            soldier.SiteId = 0;
            soldier.Quarry = g.Player.Id;
            soldier.Hostile = true;
            soldier.Affinity = -100;
            soldier.Background = $"{nation.Name}の君主の命で{g.Player.Name}を追っている。";
            soldier.Color = Ink.Coral;
            count++;
        }
        return count;
    }
}
