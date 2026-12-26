using System.Numerics;

namespace Resanagia;

internal static partial class Family
{
    static bool Eligible(Actor a) => a.Alive && !a.Hostile && !a.Detained && a.BandId == 0 && a.CaravanId == 0 &&
        a.Role is Role.Resident or Role.Merchant or Role.Guard or Role.Recruit or Role.Player &&
        Races.ContainsKey(RaceId(a)) && Ecology.Of(a)?.Household == true && a.Sex != Sex.Unknown && OfAge(a);

    internal static bool SonOrDaughter(Actor parent, Actor child) =>
        child.Parents is { } line && (line.Mother == parent.Id || line.Father == parent.Id);

    internal static Actor? Member(Game g, int id) => id <= 0 ? null :
        g.Player.Id == id ? g.Player : g.Actors.Find(a => a.Id == id);

    internal static bool Related(Game g, Actor a, Actor b)
    {
        if (a.Parents == null && b.Parents == null) return false;
        HashSet<int> Ancestors(Actor person)
        {
            var ids = new HashSet<int>();
            var queue = new Queue<int>();
            queue.Enqueue(person.Id);
            while (queue.TryDequeue(out int id))
            {
                if (!ids.Add(id) || Member(g, id)?.Parents is not { } line) continue;
                queue.Enqueue(line.Mother);
                if (line.Father > 0) queue.Enqueue(line.Father);
            }
            return ids;
        }
        return Ancestors(a).Overlaps(Ancestors(b));
    }

    internal static bool Candidate(Game g, Actor a, Actor b) => a != b && Eligible(a) && Eligible(b) &&
        a.SpouseId == 0 && b.SpouseId == 0 && a.Expected == null && b.Expected == null && !Related(g, a, b);

    static void SetBond(Game g, Actor a, Actor b, int strength)
    {
        int prior = Bond(a, b);
        (a.Bonds ??= [])[b.Id] = strength;
        (b.Bonds ??= [])[a.Id] = strength;
        if (ModHooks.Active && prior != strength) ModHooks.BondChanged(g, a, b, prior, strength);
    }

    static void Wedding(Game g, Actor a, Actor b, int year)
    {
        a.SpouseId = b.Id; a.SpouseName = b.Name;
        b.SpouseId = a.Id; b.SpouseName = a.Name;
        a.MarriageYear = b.MarriageYear = year;
        string text = $"{a.DisplayName(g)}と{b.DisplayName(g)}が結婚し、家族になった。";
        g.History.Add(new(year, text, b.SiteId));
        if (ModHooks.Active) ModHooks.Married(g, a, b, year);
        if (a == g.Player) g.Log(text);
    }

    public static bool Marry(Game g, Actor a)
    {
        var p = g.Player;
        if (!Candidate(g, p, a) || a.Affinity < Marriage || a.Distance(p) > 1 || a.Sleep > 0 ||
            Sim.Immobilized(a) || Sim.Immobilized(p))
        {
            g.Log(Loc.T("Log.Households.Marry.01"));
            return false;
        }
        SetBond(g, p, a, a.Affinity);
        Wedding(g, p, a, g.Year);
        return true;
    }

    static bool Ready(Actor a, Actor b) => a.SpouseId == b.Id && b.SpouseId == a.Id &&
        a.Sex != b.Sex && Eligible(a) && Eligible(b) &&
        !Sim.Immobilized(a) && !Sim.Immobilized(b) && a.Expected == null && b.Expected == null;

    public static Actor? Partner(Game g) =>
        Member(g, g.Player.SpouseId) is { } a && a.Distance(g.Player) <= 2 && Ready(g.Player, a) &&
        a.Affinity >= Marriage && a.Sleep <= 0 && Sim.CanSee(g, a) ? a : null;

    static string FullName(Game g, Random rng, string clan)
    {
        var used = g.Actors.Select(a => a.Name).ToHashSet();
        used.Add(g.Player.Name);
        string name = Name(rng) + "・" + clan;
        if (!used.Contains(name)) return name;
        for (int number = 2; ; number++)
            if (!used.Contains(name + number)) return name + number;
    }

    // Preserve the store's physical stock, counter, next delivery and magical
    // specialities while the previous proprietor travels with their spouse.
    static bool Handover(Game g, Actor owner)
    {
        if (owner.Shop is not { } shelf) return true;
        if (g.Player.Bag.Any(i => i.ShopId == owner.Id))
        {
            g.Log(Loc.T("Log.Households.Handover.01"));
            return false;
        }
        if (FreeFloor(g, g.Player, 2) is not { } cell ||
            owner.Distance(owner.HomeX, owner.HomeY, owner.HomeZ) > 1)
        {
            g.Log(Loc.T("Log.Households.Handover.02"));
            return false;
        }
        var rng = RandomFor(g, owner.Id, Today(g));
        var job = CreatureDefinitions.Jobs[Role.Merchant];
        var clerk = new Actor
        {
            Id = g.Id(),
            Name = FullName(g, rng, Name(rng)),
            SiteId = owner.SiteId,
            Role = Role.Merchant,
            Facility = owner.Facility,
            Shop = shelf,
            X = owner.X,
            Y = owner.Y,
            Z = owner.Z,
            HomeX = owner.HomeX,
            HomeY = owner.HomeY,
            HomeZ = owner.HomeZ,
            Description = "榛色の瞳、小麦色の肌、栗色の髪。",
            Background = $"{owner.Name}から店を引き継いだ。",
            Knowledge = owner.Knowledge,
            SpellRanks = new(owner.SpellRanks),
            Schools = owner.Schools == null ? null : new(owner.Schools),
            Skills = [.. owner.Skills],
            Color = job.Colors[rng.Next(job.Colors.Length)]
        };
        var races = CreatureDefinitions.Residents;
        var race = Society.ResidentType(g.Site(clerk.SiteId), races[rng.Next(races.Length)]);
        race.Apply(clerk);
        clerk.Attack = rng.Next(job.Attack, job.MaxAttack + 1);
        clerk.Defense = job.Defense;
        Person(g, clerk);
        Speeds.Assign(g, clerk);
        ItemLevels.Spawn(g, clerk, true, race);
        g.AddInhabitant(clerk);
        g.At(shelf.X, shelf.Y, shelf.Z).ShelfId = clerk.Id;
        Doors.TransferShop(g, owner, clerk.Id);
        foreach (var item in Markets.Stock(g, owner)) item.ShopId = clerk.Id;
        Workstations.TransferShop(g, owner.Id, clerk.Id);
        owner.Shop = null;
        (owner.X, owner.Y) = cell;
        g.History.Add(new(g.Year, $"{clerk.Name}が{owner.Name}から店を引き継いだ。", owner.SiteId));
        return true;
    }

    public static bool TravelTogether(Game g, Actor spouse)
    {
        Actor p = g.Player;
        if (p.SpouseId != spouse.Id || spouse.SpouseId != p.Id || !Eligible(p) || !Eligible(spouse) ||
            p.Distance(spouse) > 1 || Sim.Immobilized(spouse) || spouse.Sleep > 0)
        {
            g.Log(Loc.T("Log.Households.TravelTogether.01"));
            return false;
        }
        if (!spouse.Companion)
        {
            if (!Handover(g, spouse)) return false;
            spouse.Companion = true;
            spouse.SiteId = 0;
            spouse.Facility = Facility.None;
            spouse.Role = Role.Resident;
            g.Log(Loc.T("Log.Households.TravelTogether.02", spouse.DisplayName(g)));
        }
        else
        {
            var tile = g.At(spouse.X, spouse.Y, spouse.Z);
            if (spouse.Z != 0 || g.Site(tile.SiteId) is not { IsTown: true } town ||
                tile.ShelfId != 0 || tile.Terrain == Terrain.Door)
            {
                g.Log(Loc.T("Log.Households.TravelTogether.03"));
                return false;
            }
            spouse.Companion = false;
            spouse.Role = Role.Resident;
            spouse.SiteId = town.Id;
            spouse.Facility = Facility.Home;
            spouse.HomeX = spouse.X; spouse.HomeY = spouse.Y; spouse.HomeZ = spouse.Z;
            g.Log(Loc.T("Log.Households.TravelTogether.04", spouse.DisplayName(g), town.Name));
        }
        return true;
    }

    static void Expect(Game g, Actor a, Actor b, int date)
    {
        var mother = a.Sex == Sex.Female ? a : b;
        var father = mother == a ? b : a;
        mother.Expected = Combine(mother, father, RandomFor(g, mother.Id, date));
        mother.DeliveryDay = date + Stages(mother).Gestation;
        mother.PregnantDays = 0;
        string text = $"{mother.DisplayName(g)}が{father.DisplayName(g)}との子を身ごもった。";
        g.History.Add(new(date / 120, text, mother.SiteId));
        if (a == g.Player) g.Log(text + Loc.T("Log.Households.Expect.01", Stages(mother).Gestation));
    }

    public static bool Together(Game g, Actor spouse)
    {
        if (spouse != Partner(g)) return false;
        Expect(g, g.Player, spouse, Today(g));
        return true;
    }

    public static void OnDeath(Game g, Actor victim)
    {
        if (Member(g, victim.SpouseId) is { } partner && partner.SpouseId == victim.Id)
        {
            partner.SpouseId = 0;
            partner.SpouseName = "";
            if (partner == g.Player) g.Log(Loc.T("Log.Households.OnDeath.01", victim.DisplayName(g)));
        }
        victim.SpouseId = 0;
        victim.SpouseName = "";
        victim.Expected = victim.Litter = null;
        victim.LitterDue = 0;
        victim.DeliveryDay = victim.PregnantDays = 0;
    }

    // Keep the retiring parent in the player slot until a successor is
    // chosen. A save on the heir screen must contain only one copy of each.
    public static void ChangeTraveler(Game g, Actor next)
    {
        var former = g.Player;
        g.Player = next;
        // An heir's belongings become available together when control changes.
        foreach (var item in Society.Equipped(next).Concat(next.Bag))
            next.RecordAcquisition(item);
        if (!g.Retired) return;
        g.Retired = false;
        former.Role = Role.Resident;
        former.Glyph = CreatureDefinitions.Find(former.Species)?.Glyph ?? '@';
        former.Color = CreatureDefinitions.Jobs[Role.Resident].Colors[0];
        former.Companion = former.Hostile = false;
        former.Pursuit = null;
        former.Sleep = former.Alert = 0;
        former.Rest = Actor.MaxRest;
        Personality.Assign(g, former);
        if (former.Lifespan == 0) SetLifespan(g, former);
        former.Affinity = Personality.FirstContact(former, 0);

        var spouse = Member(g, former.SpouseId);
        var towns = g.Sites.Where(s => s.IsTown).OrderByDescending(s => s.Id == spouse?.SiteId)
            .ThenBy(s => former.Distance(s.X, s.Y));
        foreach (var town in towns)
        {
            var cell = g.Cells(town, 0).Where(c => c.Tile is { Walkable: true, Facility: Facility.Home or Facility.None,
                    Terrain: Terrain.Floor or Terrain.Ground or Terrain.Grass or Terrain.Road,
                    ShelfId: 0, BoardId: 0, Trap: null })
                .OrderByDescending(c => c.Tile.Facility == Facility.Home)
                .FirstOrDefault(c => next.Distance(c.X, c.Y, 0) != 0 && g.Occupant(c.X, c.Y) == null);
            if (cell.Tile == null) continue;
            (former.X, former.Y, former.Z) = (cell.X, cell.Y, 0);
            former.SiteId = town.Id;
            former.Facility = Facility.Home;
            former.Boat = false;
            g.History.Add(new(g.Year, Loc.T("Retire.Settled", former.Name, town.Name), town.Id));
            break;
        }
        if (former.Distance(next) == 0 && FreeFloor(g, former, 12) is { } spare)
            (former.X, former.Y) = spare;
        (former.HomeX, former.HomeY, former.HomeZ) = (former.X, former.Y, former.Z);
        g.AddInhabitant(former);
    }

    static (int X, int Y)? FreeFloor(Game g, Actor origin, int range)
    {
        for (int radius = 1; radius <= range; radius++)
            for (int dx = -radius; dx <= radius; dx++)
                for (int dy = -radius; dy <= radius; dy++)
                {
                    if (Math.Max(Math.Abs(dx), Math.Abs(dy)) != radius) continue;
                    int x = origin.X + dx, y = origin.Y + dy, z = origin.Z;
                    if (!g.Inside(x, y, z) || g.Player.Distance(x, y, z) == 0 || g.Occupant(x, y, z) != null) continue;
                    var tile = g.At(x, y, z);
                    if (tile.Walkable && tile.ShelfId == 0 && !tile.Aquatic && !tile.Up && !tile.Down &&
                        tile.Terrain is not (Terrain.Lava or Terrain.Door) && (origin != g.Player || Sim.CanSee(g, x, y)))
                        return (x, y);
                }
        return null;
    }

    internal static Actor ResidentChild(Game g, Actor mother, Parentage line, int x, int y, int z, int site, int date, bool mine)
    {
        var rng = RandomFor(g, mother.Id, date);
        string name = FullName(g, rng, mother.Name.Split('・')[^1]);
        var baby = new Actor
        {
            Id = g.Id(),
            Name = name,
            Role = Role.Resident,
            Color = Ink.Aqua,
            X = x, Y = y, Z = z,
            HomeX = x, HomeY = y, HomeZ = z, SiteId = site,
            Facility = Facility.Home,
            Companion = mine && g.Player.Alive && !g.AwaitingHeir,
            Age = "0",
            BornOn = date,
            AgedOn = date,
            Affinity = mine ? 95 : 10,
            Sex = rng.Next(2) == 0 ? Sex.Male : Sex.Female,
            Background = $"{date / 120}年、{mother.Name}と{line.FatherName}の間に生まれた。"
        };
        Inherit(g, baby, line);
        g.AddInhabitant(baby);
        return baby;
    }

    static void Deliver(Game g, Actor mother, int date)
    {
        if (mother.Expected is not { } line || FreeFloor(g, mother, 12) is not { } cell) return;
        Actor? father = Member(g, line.Father);
        bool mine = mother == g.Player || father == g.Player;
        var baby = ResidentChild(g, mother, line, cell.X, cell.Y, mother.Z, mother.SiteId, date, mine);
        mother.Expected = null;
        mother.DeliveryDay = mother.PregnantDays = 0;
        mother.ChildCount++;
        SetBond(g, mother, baby, 100);
        if (father != null) { father.ChildCount++; SetBond(g, father, baby, 100); }
        string text = $"{mother.DisplayName(g)}と{(Perception.Hidden(g, line.Father) ? "何か" : line.FatherName)}の子、{baby.DisplayName(g)}が誕生した。";
        g.History.Add(new(date / 120, text, mother.SiteId));
        if (ModHooks.Active) ModHooks.Born(g, baby, mother, father, date / 120);
        if (mine) g.Log(text + Loc.T("Log.Households.Deliver.01"));
    }

    static void Grow(Game g, Actor a, int date)
    {
        if (a.AgedOn >= date || a.AgedOn == 0) return;
        if (a.BornOn >= 0)
        {
            int days = date - a.BornOn;
            var stages = Stages(a);
            int first = stages.Infancy, second = stages.Youth;
            int years = days switch
            {
                _ when days < first => 0,
                _ when days < second => 1 + (days - first) * (stages.AdultAge - 1) / (second - first),
                _ => stages.AdultAge + (days - second) / 120
            };
            a.Age = years.ToString();
            a.AgedOn = date;
            if ((days == first || days == second) && (a.Role == Role.Resident || a.Companion))
            {
                string text = days == second ? Loc.T("Race.Maturity", a.DisplayName(g), years)
                    : Loc.T("Race.Infant", a.DisplayName(g));
                if (SonOrDaughter(g.Player, a) || a.Companion) g.Log(text);
                if (days == second && a.Role == Role.Resident) g.History.Add(new(date / 120, text, a.SiteId));
            }
        }
        else if (date - a.AgedOn >= 120 && BigInteger.TryParse(a.Age, out var age))
        {
            int add = (date - a.AgedOn) / 120;
            a.Age = (age + add).ToString();
            a.AgedOn += add * 120;
        }
        if (a == g.Player || a.Lifespan == 0 || Years(a) < a.Lifespan) return;
        a.Dead = true;
        g.History.Add(new(date / 120, $"{a.Name}が{a.Age}歳で天寿を全うした。", a.SiteId));
        Society.OnDeath(g, a);
    }

    public static void Day(Game g)
    {
        int now = Today(g);
        if (g.FamilyDay == 0) { g.FamilyDay = now; return; }
        if (g.FamilyDay >= now) return;
        bool skipped = now - g.FamilyDay > 1;
        // In succession the political clock advances by whole years. The family
        // calendar still processes childbirth and birthdays on their actual day.
        var people = g.Actors.Where(a => a.Alive && a.AgedOn != 0).ToList();
        if (g.Player.Alive && g.Player.AgedOn != 0) people.Add(g.Player);
        var population = new EcologyPopulation(g);
        while (g.FamilyDay < now)
        {
            int date = ++g.FamilyDay;
            foreach (var a in people)
            {
                if (!a.Alive) continue;
                Grow(g, a, date);
                if (a.Alive && a.Expected != null)
                {
                    a.PregnantDays = date - (a.DeliveryDay - Stages(a).Gestation);
                    if (date >= a.DeliveryDay) Deliver(g, a, date);
                }
            }
            if (date % 30 == 0) VillageLife(g, date);
            Ecology.Day(g, date, population);
            if (skipped && date < now && g.Actors.Count != 0)
            {
                // Newborns must age even if the whole year was skipped.
                for (int i = g.Actors.Count - 1; i >= 0 && g.Actors[i].BornOn == date; i--)
                    people.Add(g.Actors[i]);
            }
        }
        if (skipped) g.History = g.History.OrderBy(h => h.Year).ToList();
    }
}
