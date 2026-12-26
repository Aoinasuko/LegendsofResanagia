namespace Resanagia;

// Historical rulers live in the national archive. Unlike a settlement resident
// they do not occupy a tile or carry items.
public sealed record Ruler(string Name, string Race, int Born, int Death, int Accession);

public partial class Nation
{
    public Ruler? Sovereign, Successor;
    public string Consort = "";
    public int WeddingYear, NextBirth, Reigns;
}

internal static partial class Family
{
    static string[] First => Vocabulary.Get("Lineage.First");
    static string[] Last => Vocabulary.Get("Lineage.Last");
    static string Name(Random r) => First[r.Next(First.Length)] + Last[r.Next(Last.Length)];

    public static string Crown(Nation n)
    {
        if (n.Sovereign is not { } king) return "";
        string label = Loc.T(n.Ruined == 0 ? "Gen.Ruler" : "Gen.ExRuler");
        string text = Loc.T("Gen.Crown", label, n.Reigns, king.Name, Loc.Label(king.Race), king.Accession);
        if (n.Consort != "") text += Loc.T("Gen.Consort", n.Consort);
        if (n.Successor != null) text += Loc.T("Gen.Heir", n.Successor.Name, n.Successor.Born);
        return text;
    }

    static void Dynasty(Game g, Nation n, int year)
    {
        if (year < n.Founded || n.Ruined != 0 && n.Ruined <= year) return;
        var rng = RandomFor(g, n.Id, year);
        int Lifetime(Race r) => r.Life + rng.Next(-r.Spread, r.Spread + 1);
        if (n.Sovereign == null || year >= n.Sovereign.Death)
        {
            string reason;
            var former = n.Sovereign;
            if (former != null && n.Successor is { } heir && heir.Death > year && DynastyRules.Inherit(g, n, heir, year))
            {
                n.Sovereign = heir with { Accession = year };
                reason = HistoryStories.Compose(g, year, "Crown", n.Name, former!.Name, heir.Name);
            }
            else
            {
                var people = CreatureDefinitions.Residents;
                string race = people[rng.Next(people.Length)].Type.Name;
                int born = year - rng.Next(20, Math.Min(42, Races[race].Life));
                n.Sovereign = new(Name(rng), race, born, Math.Max(year + 1, born + Lifetime(Races[race])), year);
                reason = former == null ? HistoryStories.Compose(g, year, "Founder", n.Name, n.Sovereign.Name) :
                    HistoryStories.Compose(g, year, "Council", n.Name, n.Sovereign.Name);
            }
            n.Reigns++;
            n.WeddingYear = Math.Max(year + 1, n.Sovereign.Born + 18) + rng.Next(5);
            n.Consort = "";
            n.Successor = null;
            g.History.Add(new(year, reason));
            if (ModHooks.Active) ModHooks.Crowned(g, n, former, n.Sovereign);
        }
        var sovereign = n.Sovereign;
        if (year == n.WeddingYear)
        {
            do n.Consort = Name(rng); while (n.Consort == sovereign.Name);
            n.NextBirth = year + rng.Next(1, 4);
            g.History.Add(new(year, HistoryStories.Compose(g, year, "Wedding", n.Name, sovereign.Name, n.Consort)));
        }
        if (n.Successor is { } lost && lost.Death <= year)
        {
            g.History.Add(new(year, HistoryStories.Compose(g, year, "Loss", n.Name, lost.Name)));
            n.Successor = null;
            n.NextBirth = year + rng.Next(1, 4);
        }
        if (n.Consort != "" && n.NextBirth == year && n.Successor == null)
        {
            string name;
            do name = Name(rng); while (name == sovereign.Name || name == n.Consort);
            n.Successor = new(name, sovereign.Race, year, year + Lifetime(Races[sovereign.Race]), 0);
            g.History.Add(new(year, HistoryStories.Compose(g, year, "Heir", n.Name, sovereign.Name, n.Consort, name)));
        }
    }

    static IEnumerable<IGrouping<int, Actor>> Locals(Game g) => g.Actors
        .Where(a => a.SiteId != 0 && !a.Companion && Eligible(a) && g.Site(a.SiteId)?.IsTown == true)
        .GroupBy(a => a.SiteId);

    static int Bond(Actor a, Actor b) => a.Bonds?.GetValueOrDefault(b.Id) ?? 0;
    static IEnumerable<(Actor A, Actor B)> Pairs(Actor[] people)
    {
        for (int i = 0; i < people.Length; i++)
            for (int j = i + 1; j < people.Length; j++)
                yield return (people[i], people[j]);
    }

    // Reconstruct one household in each long-established town using people
    // who actually live there. The pair must both have been adults at marriage.
    static void FoundingHousehold(Game g, IGrouping<int, Actor> residents)
    {
        var town = g.Site(residents.Key)!;
        var rng = RandomFor(g, town.Id);
        var people = residents.ToArray();
        foreach (var (a, b) in Pairs(people))
            SetBond(g, a, b, Personality.FirstImpression(a, b, rng.Next(-15, 80)));
        var pairs = Pairs(people).Where(t => t.A.Sex != t.B.Sex && t.A.Role != Role.Recruit && t.B.Role != Role.Recruit);
        foreach (var (a, b) in pairs.OrderByDescending(p => Bond(p.A, p.B)))
        {
            int first = Math.Max(town.Founded, g.Year - Math.Min(Years(a), Years(b)) + 18);
            if (first >= g.Year - 1) continue;
            int friendship = Math.Min(100, Bond(a, b) + (g.Year - first) * 2);
            if (friendship < Marriage) continue;
            int wedding = rng.Next(first, Math.Min(first + 5, g.Year));
            SetBond(g, a, b, friendship);
            Wedding(g, a, b, wedding);
            var mother = a.Sex == Sex.Female ? a : b;
            var father = mother == a ? b : a;
            var line = Combine(mother, father, rng);
            var stages = Races[line.Primary].Timing;
            int BirthDate(Actor c) => (g.Year - Years(c) + stages.AdultAge) * 120 - stages.Youth;
            var child = people.FirstOrDefault(c => c != a && c != b && c.Role == Role.Resident &&
                c.Facility == Facility.Home && Years(c) >= stages.AdultAge && BirthDate(c) / 120 > wedding);
            if (child == null) return;
            Inherit(g, child, line);
            child.BornOn = BirthDate(child);
            int birth = child.BornOn / 120;
            a.ChildCount++; b.ChildCount++;
            SetBond(g, a, child, 100); SetBond(g, b, child, 100);
            g.History.Add(new(birth, HistoryStories.Compose(g, birth, "Birth", town.Name, a.Name, b.Name, child.Name), town.Id));
            if (ModHooks.Active) ModHooks.Born(g, child, mother, father, birth);
            return;
        }
    }

    static void VillageLife(Game g, int date)
    {
        foreach (var residents in Locals(g))
        {
            if (g.Site(residents.Key)!.Founded > date / 120) continue;
            var rng = RandomFor(g, residents.Key, date);
            // Every adult can make friends, regardless of marital status.
            // Keep parent/child and spouse bonds separate from village gossip.
            var people = residents.Where(a => a.AgedOn <= date).ToArray();
            foreach (var (a, b) in Pairs(people))
            {
                if (a.SpouseId == b.Id || SonOrDaughter(a, b) || SonOrDaughter(b, a)) continue;
                int previous = Bond(a, b);
                int proposed = Personality.Friendship(a, b, previous + rng.Next(-4, 14));
                SetBond(g, a, b, DynastyRules.Friendship(g, a, b, previous, proposed));
            }
            var free = people.Where(a => a.SpouseId == 0 && a.Affinity < Marriage).ToArray();
            foreach (var (a, b) in Pairs(free).Where(t => Bond(t.A, t.B) >= Marriage)
                .OrderByDescending(t => Bond(t.A, t.B)))
            {
                if (a.Sex == b.Sex || !Candidate(g, a, b)) continue;
                Wedding(g, a, b, date / 120);
                break;
            }
            if (residents.Count() >= DynastyRules.MaxResidents) continue;
            foreach (var wife in residents.Where(a => a.Sex == Sex.Female && a.SpouseId > 0 && a.ChildCount < DynastyRules.MaxChildren))
            {
                var mate = Member(g, wife.SpouseId);
                if (mate == null || mate == g.Player || mate.SiteId != wife.SiteId || !Ready(wife, mate) ||
                    Bond(wife, mate) < Marriage || rng.Next(DynastyRules.BirthOneIn) != 0) continue;
                Expect(g, wife, mate, date);
                break;
            }
        }
    }

    public static void Generate(Game g)
    {
        foreach (var n in g.Nations)
            for (int y = n.Founded; y < g.Year; y++) Dynasty(g, n, y);
        foreach (var residents in Locals(g)) FoundingHousehold(g, residents);
        g.FamilyDay = Today(g);
    }

    public static void Year(Game g)
    {
        Day(g);
        foreach (var n in g.Nations) Dynasty(g, n, g.Year);
    }
}
