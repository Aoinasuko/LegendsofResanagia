namespace Resanagia;

internal static partial class Ecology
{
    static (int X, int Y)? Space(Game g, Actor a, EcologyPopulation population)
    {
        for (int r = 1; r <= 3; r++)
            for (int y = a.Y - r; y <= a.Y + r; y++)
                for (int x = a.X - r; x <= a.X + r; x++)
                {
                    if (a.Distance(x, y) != r || !g.Inside(x, y, a.Z) || population.Occupied(x, y, a.Z)) continue;
                    var t = g.At(x, y, a.Z);
                    if (t.Passable && !t.Up && !t.Down && t.Trap == null && t.ShelfId == 0 &&
                        (a.Marine ? t.Aquatic : Item_Expedition.Dry(t))) return (x, y);
                }
        return null;
    }

    // Establish breeding pairs in the original wildlife populations and give
    // courting species a chance to meet townsfolk outside the dungeon.
    internal static void Seed(Game g)
    {
        var population = new EcologyPopulation(g);
        foreach (var a in g.Actors.Where(a => a.Role == Role.Animal && a.Z == 0 && a.SiteId == 0 &&
            a.Alive && !a.IsBoss && a.Sex != Sex.Unknown).ToArray())
        {
            if (Family.Definition(a) is not { FixedSex: null, Ecology.SeedPairs: true } type ||
                Space(g, a, population) is not { } cell) continue;
            var b = Sim.Create(g, type, cell.X, cell.Y);
            b.Sex = a.Sex == Sex.Male ? Sex.Female : Sex.Male;
            b.Marine = a.Marine;
            population.RegisterNewborns();
        }
        foreach (var group in CreatureDefinitions.Monsters.Where(c => c.Ecology!.Courtship && !c.Juvenile)
            .GroupBy(c => c.Lineage))
        {
            var rng = ModApi.RandomFor(g, "Core.Courtship", group.First().BaseLevel, 0);
            var rule = group.First().Ecology!;
            var locals = g.Actors.Where(a => a.Role == Role.Resident && a.Sex == Sex.Male && a.SpouseId == 0 &&
                a.Alive && Family.OfAge(a) && rule.Partners.Contains(Family.RaceId(a))).DistinctBy(a => a.SiteId)
                .OrderBy(_ => rng.Next()).Take(3).ToList();
            foreach (Actor local in locals)
            {
                if (Space(g, local, population) is not { } spot) continue;
                var visitor = Sim.Create(g, group.ElementAt(rng.Next(group.Count())), spot.X, spot.Y, local.SiteId, local.Z);
                visitor.Hostile = false;
                population.RegisterNewborns();
            }
        }
    }

    internal static void Day(Game g, int today, EcologyPopulation population)
    {
        population.RegisterNewborns();
        for (int i = g.Actors.Count - 1; i >= 0; --i)
        {
            var a = g.Actors[i];
            if (a.Sex != Sex.Female || a.Role is not (Role.Animal or Role.Monster) || !a.Alive ||
                a.Detained || Of(a) is not { BreedChance: > 0 } rule || !Family.Adult(a)) continue;
            if (a.Litter is { } family)
            {
                if (today < a.LitterDue || population.Full(a, rule) || Space(g, a, population) is not { } cell) continue;
                if (population.Birth(a, family, cell.X, cell.Y, a.Z, today) is { } baby)
                {
                    a.Litter = null;
                    a.LitterDue = 0;
                    if (rule.Courtship)
                        g.History.Add(new(today / 120, Loc.T("Race.NymphBirth", Loc.Label(a.Species), family.FatherName,
                            Loc.Label(baby.Species)), a.SiteId));
                }
                continue;
            }
            if (a.Companion || Sim.Immobilized(a) ||
                WorldGen.Sample(g.Seed ^ 0x4da2, a.Id, today) % 100 >= rule.BreedChance ||
                population.Full(a, rule, includeExpected: true) || population.Mate(a, rule) is not { } father) continue;
            var rng = ModApi.RandomFor(g, "Core.Birth.Wild", a.Id, today);
            a.Litter = Family.Combine(a, father, rng);
            a.LitterDue = today + rng.Next(rule.PregnancyMin, rule.PregnancyMax + 1);
            if (rule.Courtship)
                g.History.Add(new(today / 120, Loc.T("Race.Courtship", Loc.Label(a.Species), father.Name), a.SiteId));
        }
        Eggs.Day(g, today, population);
    }
}
