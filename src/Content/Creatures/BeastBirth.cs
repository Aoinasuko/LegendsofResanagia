namespace Resanagia;

public static partial class Sim
{
    // A founding population shares its body plan and innate moves, never its
    // injuries, possessions, learned spells, individual name or experience.
    static void InheritBeastType(Actor a, Actor founder)
    {
        a.Anatomy = [.. founder.Anatomy!];
        a.Parts = [.. founder.Parts!];
        a.WingFlight = founder.WingFlight;
        a.Marine = founder.Marine;
        a.Wits = founder.Wits;
        a.Diet = founder.Diet;
        a.Territorial = founder.Territorial;
        a.Cycle = founder.Cycle;
        a.Description = founder.Description;
        a.Resist = founder.Resist;
        a.Innate = new(founder.Innate);
        a.Passives = new(founder.Passives);
        a.HasVitality = founder.HasVitality;
        a.Attack = founder.Attack;
        a.Defense = founder.Defense;
        a.Hostile = false;
        a.NaturalAttacks = [.. founder.NaturalAttacks!];
        a.Skills = founder.Skills.Where(id => founder.Schools?.ContainsKey(id) != true).ToList();
        for (int i = 0; i < a.Hp.Length; i++)
            a.MaxHp[i] = a.Hp[i] = founder.MaxHp[i] - (founder.HpAdjustments?[i] ?? 0);
        a.HpAdjustments = null;
    }

    static BeastLifestyle RollLifestyle(Random random, bool sea)
    {
        var weights = SpawnRules.BeastWeights;
        int total = weights.Sum() - (sea ? weights[(int)BeastLifestyle.Raider] : 0);
        if (total == 0) return BeastLifestyle.Nest;
        int roll = random.Next(total);
        foreach (var style in Enum.GetValues<BeastLifestyle>())
            if ((!sea || style != BeastLifestyle.Raider) && (roll -= weights[(int)style]) < 0) return style;
        throw new InvalidOperationException();
    }

    internal static void EstablishBeasts(Game g, List<Site>? wave = null)
    {
        uint before = g.State;
        var occupied = g.Actors.Prepend(g.Player).Where(a => a.Alive).Select(a => (a.X, a.Y, a.Z)).ToHashSet();
        var type = CreatureDefinitions.Special[Role.Beast];
        try
        {
            if (wave == null)
            {
                foreach (var a in g.Actors.Where(a => a.Role == Role.Beast && a.BeastSpeciesId == 0 && !a.Companion && a.Alive).ToArray())
                {
                    var rng = ModApi.RandomFor(g, "Core.Beast.Origin", a.Id, 0);
                    var style = RollLifestyle(rng, a.Marine);
                    Populate(a, null, style, rng);
                }
                return;
            }
            foreach (var site in wave)
            {
                var rng = ModApi.RandomFor(g, "Core.Beast.Flasia", site.Id, g.FlasiaCycle);
                if (rng.Next(100) >= SpawnRules.FlasiaBeastChance) continue;
                var style = RollLifestyle(rng, false);
                int z = style == BeastLifestyle.Nest ? site.EndZ : 0;
                (int X, int Y)? spot = null;
                if (style == BeastLifestyle.Nest)
                {
                    var cells = g.Cells(site, z).Where(c => c.Tile.Walkable && !c.Tile.Up && !c.Tile.Down &&
                        !c.Tile.Open && c.Tile.Trap == null && c.Tile.Terrain == Terrain.Floor &&
                        !occupied.Contains((c.X,c.Y,z))).ToArray();
                    if (cells.Length == 0) continue;
                    var cell = cells[rng.Next(cells.Length)];
                    spot = (cell.X, cell.Y);
                }
                else
                {
                    for (int trial = 0; trial < 80; trial++)
                    {
                        int x = site.X + rng.Next(-site.RadiusX - 7, site.RadiusX + 8);
                        int y = site.Y + rng.Next(-site.RadiusY - 7, site.RadiusY + 8);
                        if (Math.Abs(x-site.X) <= site.RadiusX && Math.Abs(y-site.Y) <= site.RadiusY ||
                            !Safe(x, y, false)) continue;
                        spot = (x, y);
                        break;
                    }
                }
                if (spot is not { } pos) continue;
                g.State = (uint)rng.Next() | 1u;
                var founder = Create(g, type, pos.X, pos.Y, site.Id, z);
                occupied.Add((pos.X, pos.Y, z));
                Populate(founder, site, style, rng);
            }
        }
        finally { g.State = before; }

        bool Safe(int x, int y, bool sea) => g.Inside(x, y) && !occupied.Contains((x,y,0)) &&
            g.At(x,y) is { Open: false, Trap: null } t && Habitat(t) && (t.Biome == Biome.Ocean) == sea;

        void Populate(Actor founder, Site? site, BeastLifestyle style, Random rng)
        {
            g.State = (uint)rng.Next() | 1u;
            var members = new List<Actor> { founder };
            if (style == BeastLifestyle.Herd)
            {
                int size = rng.Next(SpawnRules.HerdMin, SpawnRules.HerdMax + 1);
                var cells = new List<(int X, int Y)> { (founder.X, founder.Y) };
                // Flood out through adjacent, traversable tiles so all members begin together.
                for (int n = 0; n < cells.Count && cells.Count < size; n++)
                {
                    var (x,y) = cells[n];
                    int start = rng.Next(4);
                    for (int k = 0; k < 4 && cells.Count < size; k++)
                    {
                        var next = ((k + start) % 4) switch
                        {
                            0 => (x+1,y), 1 => (x-1,y), 2 => (x,y+1), _ => (x,y-1)
                        };
                        if (cells.Contains(next) || !Safe(next.Item1, next.Item2, founder.Marine) ||
                            Math.Abs(g.At(x,y).Height - g.At(next.Item1,next.Item2).Height) > 1) continue;
                        cells.Add(next);
                    }
                }
                if (cells.Count < SpawnRules.HerdMin) style = BeastLifestyle.Nomad;
                else foreach (var (x,y) in cells.Skip(1))
                {
                    members.Add(Create(g, type, x, y, site?.Id ?? 0, kindred: founder));
                    occupied.Add((x,y,0));
                }
            }
            string name = UniqueName(rng, value => g.BeastSpecies.Any(b => b.Name == value) ||
                members.Any(a => a.Name == value));
            int year = site != null ? g.Year : rng.Next(1, Math.Max(2, g.Year));
            string origin = site?.Name ?? BiomeData.Of(g.At(founder.X, founder.Y).Biome).Name;
            var species = new BeastSpecies(founder.Id, name, year, site == null ? 0 : g.Day, origin,
                site != null, style, members.Count);
            g.BeastSpecies.Add(species);
            foreach (var a in members)
            {
                a.BeastSpeciesId = species.Id;
                a.BeastKind = species.Name;
                a.Lifestyle = species.Lifestyle;
                if (style == BeastLifestyle.Herd) a.BeastHerdId = species.Id;
                if (style != BeastLifestyle.Nest) a.SiteId = 0;
            }
            string note = Loc.T(site == null ? "Beast.First" : "Beast.Quake", origin, founder.SpeciesLabel);
            g.History.Add(new(year, note + Loc.T("Beast.History." + style, members.Count)));
        }
    }
}
