namespace Resanagia;

// EndsAt == 0 identifies a lethal fight. Keep both IDs on the settlement
// so an NPC's hostility towards the player never doubles as a private feud.
public sealed record TownFight(int First, int Second, long EndsAt)
{
    internal int Opponent(int id) => First == id ? Second : Second == id ? First : 0;
}

public partial class Site
{
    public TownFight? Dispute;
    public int MurdererId;
}

public partial class Actor
{
    public int TruceUntilDay;
}

public static partial class Sim
{
    static bool Local(Actor a, int siteId) =>
        a.Alive && a.SiteId == siteId && !a.Hostile && !a.Companion && !a.Detained &&
        a.Flight == null && a.BandId == 0 && a.CaravanId == 0 &&
        a.Role is Role.Resident or Role.Merchant or Role.Recruit or Role.Guard;

    static bool Officer(Actor a, Site town) =>
        a.Role == Role.Guard && a.Id != town.MurdererId && Local(a, town.Id);

    internal static void OnCitizenDeath(Game g, Actor dead, Actor? killer)
    {
        if (dead.SiteId == 0 || g.Site(dead.SiteId) is not { IsTown: true } town) return;
        if (town.MurdererId == dead.Id) town.MurdererId = 0;
        if (town.Dispute is not { } fight || fight.Opponent(dead.Id) == 0) return;
        town.Dispute = null;
        if (killer == null || fight.Opponent(dead.Id) != killer.Id || !Local(killer, town.Id)) return;

        town.MurdererId = killer.Id;
        int guards = 0;
        foreach (var guard in g.Actors)
        {
            if (!Officer(guard, town)) continue;
            guard.Sleep = 0;
            guard.Alert = 36;
            guards++;
        }
        if (guards == 0) town.MurdererId = 0;
        string news = $"{town.Name}で争いが起き、{killer.DisplayName(g)}が{dead.DisplayName(g)}を殺した。" +
            (guards == 0 ? "" : $"衛兵が{killer.DisplayName(g)}の鎮圧に向かった。");
        WorldGen.Record(g, "の決闘", news, town.Id);
        if (Witnessed(g, killer, dead)) g.Log(news);
    }

    sealed partial class Neighborhood
    {
        // Resolve timers even if neither participant has enough speed to act.
        void ReviewDispute(Site town)
        {
            if (town.Dispute is { } fight)
            {
                var a = Family.Member(g, fight.First);
                var b = Family.Member(g, fight.Second);
                if (a == null || b == null || !Local(a, town.Id) || !Local(b, town.Id) || a.Z != b.Z)
                    town.Dispute = null;
                else if (fight.EndsAt > 0 && (g.Turn >= fight.EndsAt || Immobilized(a) || Immobilized(b)))
                {
                    town.Dispute = null;
                    if (Witnessed(g, a, b)) g.Log(Loc.T("Log.TownFights.ReviewDispute.01", a.DisplayName(g), b.DisplayName(g)));
                }
            }
            if (town.MurdererId == 0) return;
            var wanted = Family.Member(g, town.MurdererId);
            if (wanted == null || !Local(wanted, town.Id) || !g.Actors.Exists(guard => Officer(guard, town)))
                town.MurdererId = 0;
            else if (Immobilized(wanted))
            {
                town.MurdererId = 0;
                if (Witnessed(g, null, wanted)) g.Log(Loc.T("Log.TownFights.ReviewDispute.02", town.Name, wanted.DisplayName(g)));
            }
        }

        bool CanBrawl(Actor a, Site town) => Local(a, town.Id) && a.Sleep == 0 && !OffDuty(a) &&
            !Immobilized(a) && Family.Adult(a) && a.TruceUntilDay <= Markets.Date(g);

        bool DisputeAction(Actor a)
        {
            if (a.SiteId == 0 || !towns.TryGetValue(a.SiteId, out var town)) return false;
            if (town.MurdererId != 0)
            {
                if (!Officer(a, town) || Family.Member(g, town.MurdererId) is not { } suspect ||
                    !Local(suspect, town.Id) || Perception.Hidden(a, suspect) || Immobilized(suspect)) return false;
                a.Sleep = 0;
                if (a.Distance(suspect) <= 1) Strike(g, a, suspect);
                else Approach(a, suspect.X, suspect.Y, suspect.Z);
                return true;
            }

            Actor? other;
            if (town.Dispute is { } fight)
            {
                other = Family.Member(g, fight.Opponent(a.Id));
                if (other == null || !Local(other, town.Id) || !Local(a, town.Id) ||
                    a.Z != other.Z || Perception.Hidden(a, other) || fight.EndsAt > 0 && Immobilized(other)) return false;
            }
            else
            {
                // Check a pair once per game hour, in ID order. Keep the usual
                // simulation random stream untouched when nobody has a rival.
                if ((g.Turn + a.Id) % Game.TurnsPerHour != 0 || a.Bonds == null || !CanBrawl(a, town)) return false;
                other = Nearest(a, 3, b => a.Id < b.Id &&
                    a.Bonds.GetValueOrDefault(b.Id) <= Personality.FeudThreshold && CanBrawl(b, town));
                if (other == null) return false;
                int grudge = Personality.FeudThreshold - a.Bonds[other.Id];
                if (g.Roll(100) >= 4 + grudge / 3) return false;
                bool lethal = g.Roll(100) < 5 + grudge;
                long ends = lethal ? 0 : g.Turn + a.Distance(other) + g.Roll(2, 5);
                town.Dispute = new(a.Id, other.Id, ends);
                a.TruceUntilDay = other.TruceUntilDay = Markets.Date(g) + 30;
                if (Witnessed(g, a, other))
                    g.Log(Loc.T("Log.TownFights.DisputeAction.01", a.DisplayName(g), other.DisplayName(g)) + (lethal ? Loc.T("Log.TownFights.DisputeAction.02") : Loc.T("Log.TownFights.DisputeAction.03")));
            }
            a.Sleep = 0;
            if (a.Distance(other) > 1) Approach(a, other.X, other.Y);
            else if (town.Dispute.EndsAt == 0) Strike(g, a, other);
            else Blow(g, a, other, null, false);
            return true;
        }
    }
}
