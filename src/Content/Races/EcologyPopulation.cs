namespace Resanagia;

public partial class Actor
{
    public Parentage? Litter;
    public int LitterDue;
}

// One index per daily update (also shared by the days skipped on succession).
// Eggs reference parents by id even after death or a move to another floor.
internal sealed class EcologyPopulation
{
    readonly Game game;
    readonly Dictionary<int, Actor> byId = [];
    readonly Dictionary<(int X, int Y, int Z), List<Actor>> regions = [];
    int registered;

    internal EcologyPopulation(Game g)
    {
        game = g;
        RegisterNewborns();
    }

    internal void RegisterNewborns()
    {
        while (registered < game.Actors.Count)
        {
            Actor a = game.Actors[registered++];
            byId.TryAdd(a.Id, a);
            if (!a.Alive) continue;
            var key = (a.X >> 4, a.Y >> 4, a.Z);
            if (!regions.TryGetValue(key, out var local)) regions[key] = local = [];
            local.Add(a);
        }
    }

    internal Actor? Find(int id) => id <= 0 ? null : byId.GetValueOrDefault(id);
    internal bool Occupied(int x, int y, int z) => game.Player.Distance(x, y, z) == 0 ||
        regions.TryGetValue((x >> 4, y >> 4, z), out var local) && local.Any(a => a.Alive && a.X == x && a.Y == y);

    IEnumerable<Actor> Nearby(int x, int y, int z, int range)
    {
        for (int i = (x - range) >> 4; i <= (x + range) >> 4; i++)
            for (int j = (y - range) >> 4; j <= (y + range) >> 4; j++)
                if (regions.TryGetValue((i, j, z), out var list))
                    foreach (var a in list)
                        if (a.Alive && a.Distance(x, y, z) <= range) yield return a;
    }

    internal bool Full(Actor mother, EcologyRule rule, bool includeExpected = false) =>
        Full(mother, rule, mother.X, mother.Y, mother.Z, includeExpected);
    internal bool Full(Actor mother, EcologyRule rule, int x, int y, int z, bool includeExpected = false)
    {
        int count = 0;
        string race = Family.RaceId(mother);
        foreach (var a in Nearby(x, y, z, rule.Range))
        {
            if (Family.RaceId(a) == race) count++;
            // Reserve a spot at conception. A birth replaces the pending child.
            if (includeExpected && a.Litter?.Primary == race) count++;
            if (count >= rule.PopulationLimit) return true;
        }
        return false;
    }

    internal Actor? Mate(Actor mother, EcologyRule rule)
    {
        bool Suitable(Actor a)
        {
            if (a.Sex != Sex.Male || !Family.Adult(a) || a.Detained || a.Companion || Sim.Immobilized(a)) return false;
            if (rule.Partners.Length == 0 ? Family.RaceId(a) != Family.RaceId(mother)
                : !rule.Partners.Contains(Family.RaceId(a))) return false;
            if (!rule.Courtship) return a.Role is Role.Monster or Role.Animal;
            return a.Role is Role.Resident or Role.Guard or Role.Merchant or Role.Recruit &&
                Family.OfAge(a) && Family.OfAge(mother) && !a.Hostile && a.SpouseId == 0 && a.BandId == 0 &&
                a.CaravanId == 0 && !Family.Related(game, mother, a);
        }
        return Nearby(mother.X, mother.Y, mother.Z, rule.Range).Where(Suitable).MinBy(a => a.Distance(mother));
    }

    internal Actor? Birth(Actor mother, Parentage family, int x, int y, int z, int today)
    {
        var father = Find(family.Father);
        var parent = father != null && family.Primary != Family.RaceId(mother) ? father : mother;
        if (Family.Definition(parent) is not { } type || !game.Inside(x, y, z) || Occupied(x, y, z)) return null;
        int site = game.At(x, y, z).SiteId;
        Actor baby;
        if (type.Role == Role.Player)
            baby = Family.ResidentChild(game, mother, family, x, y, z, site, today, false);
        else
        {
            // Fixed-sex variants (e.g. hen and rooster) share a lineage.
            if (father != null && father != mother && Family.RaceId(father) == type.Lineage &&
                type.FixedSex == Sex.Female && Family.Definition(father) is { FixedSex: Sex.Male } male &&
                ModApi.RandomFor(game, "Core.Sex", mother.Id, today).Next(2) == 0) type = male;
            baby = Sim.Create(game, type, x, y, site, z, parents: family, born: today);
            baby.Marine = parent.Marine;
            baby.Hostile = parent.Hostile && !parent.Companion;
        }
        mother.ChildCount++;
        if (father != null && father != mother) father.ChildCount++;
        RegisterNewborns();
        if (ModHooks.Active) ModHooks.Born(game, baby, mother, father, today / 120);
        return baby;
    }
}
