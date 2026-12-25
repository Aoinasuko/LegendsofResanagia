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
    static readonly string[] First = ["シル", "ソ", "ルカ", "エ", "クラ", "ナ", "ア", "ティ", "レ", "リリ", "ノ", "サ", "セラ", "ディ", "フィ", "ゼ"];
    static readonly string[] Last = ["ラ", "ル", "ミア", "ルド", "ザ", "リ", "リア", "ン", "ネ", "ロス", "ヴィ", "ナ", "ト", "シア", "ス", "リオ"];
    static string Name(Random r) => First[r.Next(First.Length)] + Last[r.Next(Last.Length)];

    public static string Crown(Nation n)
    {
        if (n.Sovereign is not { } king) return "";
        string label = n.Ruined == 0 ? "君主" : "最後の君主";
        string text = $"\n{label}  第{n.Reigns}代 {king.Name}（{king.Race}）\n{king.Accession}年に即位";
        if (n.Consort != "") text += $"   配偶者 {n.Consort}";
        if (n.Successor != null) text += $"\n跡継ぎ  {n.Successor.Name}（{n.Successor.Born}年生）";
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
            if (n.Successor is { } heir && heir.Death > year)
            {
                n.Sovereign = heir with { Accession = year };
                reason = $"先代{former!.Name}の子、{heir.Name}が王位を継承した";
            }
            else
            {
                var people = CreatureDefinitions.Residents;
                string race = people[rng.Next(people.Length)].Type.Name;
                int born = year - rng.Next(20, Math.Min(42, Races[race].Life));
                n.Sovereign = new(Name(rng), race, born, Math.Max(year + 1, born + Lifetime(Races[race])), year);
                reason = former == null ? $"{n.Sovereign.Name}が初代の君主となった" :
                    $"跡継ぎを失ったため、評議会が{n.Sovereign.Name}を君主に選んだ";
            }
            n.Reigns++;
            n.WeddingYear = Math.Max(year + 1, n.Sovereign.Born + 18) + rng.Next(5);
            n.Consort = "";
            n.Successor = null;
            g.History.Add(new(year, $"{n.Name}では{reason}。"));
        }
        var sovereign = n.Sovereign;
        if (year == n.WeddingYear)
        {
            do n.Consort = Name(rng); while (n.Consort == sovereign.Name);
            n.NextBirth = year + rng.Next(1, 4);
            g.History.Add(new(year, $"{n.Name}の君主{sovereign.Name}と{n.Consort}が婚姻を結んだ。"));
        }
        if (n.Successor is { } lost && lost.Death <= year)
        {
            g.History.Add(new(year, $"{n.Name}の跡継ぎ{lost.Name}が先立ち、継承者の席が空いた。"));
            n.Successor = null;
            n.NextBirth = year + rng.Next(1, 4);
        }
        if (n.Consort != "" && n.NextBirth == year && n.Successor == null)
        {
            string name;
            do name = Name(rng); while (name == sovereign.Name || name == n.Consort);
            n.Successor = new(name, sovereign.Race, year, year + Lifetime(Races[sovereign.Race]), 0);
            g.History.Add(new(year, $"{n.Name}の{sovereign.Name}と{n.Consort}の間に、跡継ぎ{name}が生まれた。"));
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
            SetBond(a, b, Personality.FirstImpression(a, b, rng.Next(-15, 80)));
        var pairs = Pairs(people).Where(t => t.A.Sex != t.B.Sex && t.A.Role != Role.Recruit && t.B.Role != Role.Recruit);
        foreach (var (a, b) in pairs.OrderByDescending(p => Bond(p.A, p.B)))
        {
            int first = Math.Max(town.Founded, g.Year - Math.Min(Years(a), Years(b)) + 18);
            if (first >= g.Year - 1) continue;
            int friendship = Math.Min(100, Bond(a, b) + (g.Year - first) * 2);
            if (friendship < Marriage) continue;
            int wedding = rng.Next(first, Math.Min(first + 5, g.Year));
            SetBond(a, b, friendship);
            Wedding(g, a, b, wedding);
            var child = people.FirstOrDefault(c => c != a && c != b && c.Role == Role.Resident &&
                c.Facility == Facility.Home && g.Year - Years(c) + 12 > wedding);
            if (child == null) return;
            int birth = g.Year - Years(child) + 12;
            var mother = a.Sex == Sex.Female ? a : b;
            var father = mother == a ? b : a;
            Inherit(g, child, Combine(mother, father, rng));
            child.BornOn = birth * 120;
            a.ChildCount++; b.ChildCount++;
            SetBond(a, child, 100); SetBond(b, child, 100);
            g.History.Add(new(birth, $"{town.Name}で{a.Name}と{b.Name}の子、{child.Name}が誕生した。", town.Id));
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
                SetBond(a, b, Personality.Friendship(a, b, previous + rng.Next(-4, 14)));
            }
            var free = people.Where(a => a.SpouseId == 0 && a.Affinity < Marriage).ToArray();
            foreach (var (a, b) in Pairs(free).Where(t => Bond(t.A, t.B) >= Marriage)
                .OrderByDescending(t => Bond(t.A, t.B)))
            {
                if (a.Sex == b.Sex || !Candidate(g, a, b)) continue;
                Wedding(g, a, b, date / 120);
                break;
            }
            if (residents.Count() >= 22) continue;
            foreach (var wife in residents.Where(a => a.Sex == Sex.Female && a.SpouseId > 0 && a.ChildCount < 2))
            {
                var mate = Member(g, wife.SpouseId);
                if (mate == null || mate == g.Player || mate.SiteId != wife.SiteId || !Ready(wife, mate) ||
                    Bond(wife, mate) < Marriage || rng.Next(6) != 0) continue;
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
