namespace Resanagia;

public partial class Actor
{
    public bool Territorial, Marine, Flies, WingFlight;
    public int Exposure, Cooldown, Alert;
    public string[]? Anatomy;
}

public partial class Game
{
    // Surface wildlife is placed once when a region is approached.
    public HashSet<long> WildlifeRegions = [];
    public bool WildWorld;
}

public static partial class Sim
{
    internal static CreatureDefinition[][] Wildlife => CreatureDefinitions.Wildlife;
    internal static CreatureDefinition[] Enemies => CreatureDefinitions.Enemies;
    public static string BodyPart(Actor a, int slot) =>
        (a.Anatomy ?? CreatureDefinitions.TownRaces[0].Type.Body.Names)[slot];

    public static bool CanFly(Actor a) => (a.Flies || a.WingFlight) && AnatomyRules.Wings(a);

    internal static Actor Create(Game g, CreatureDefinition s, int x, int y, int site = 0, int z = 0,
        BossBirth? boss = null, int packBaseLevel = 0, Actor? kindred = null, Parentage? parents = null, int born = -1)
    {
        int vital = s.Hp == s.MaxHp ? s.Hp : g.Roll(s.Hp, s.MaxHp + 1);
        Actor a = new()
        {
            Id = g.Id(),
            Role = s.Role,
            Parents = parents, BornOn = born, AgedOn = Math.Max(0, born), Age = parents == null ? "" : "0",
            Name = s.Title,
            Description = s.Description,
            Color = s.Color,
            X = x,
            HomeX = x,
            Y = y,
            HomeY = y,
            Z = z,
            HomeZ = z,
            SiteId = site,
            IsPackLeader = packBaseLevel > 0,
            Hostile = s.Role != Role.Animal,
            Hunger = g.Roll(64, 101)
        };
        s.Apply(a, vital);
        if ((s.Named || a.IsPackLeader) && boss == null)
            a.Name = UniqueName(ModApi.RandomFor(g, "Core.Named", a.Id, site),
                name => g.Actors.Any(t => t.Name == name) || g.BossBirths.Any(b => b.Name == name));
        Speeds.Assign(g, a);
        Family.Wild(g, a, s);
        if (s.Role == Role.Animal)
            a.Description = (s.Diet == Diet.Carnivore ? "肉食" : "草食") + (s.Territorial ? "・縄張りを守る" : "");
        if (kindred != null) InheritBeastType(a, kindred);
        else if (s.Role is Role.Beast or Role.Giant or Role.Demon)
        {
            var front = g.Pick(CreatureDefinitions.Front);
            var rear = g.Pick(CreatureDefinitions.Rear);
            var mutation = CreatureDefinitions.Mutations;
            a.Wits = WorldGen.Sample(g.Seed ^ 0x51C3, a.Id, (int)a.Role) % 2 == 0 ? Intellect.人間並み : Intellect.高い;
            if (WorldGen.Sample(g.Seed ^ 38701, a.Id, (int)a.Role) % 100 < mutation.NoVitalityChance)
                a.HasVitality = false;
            var anatomy = a.Anatomy!;
            anatomy[2] = "左" + front.Name;
            anatomy[3] = "右" + front.Name;
            anatomy[4] = "左" + rear.Name;
            anatomy[5] = "右" + rear.Name;
            a.WingFlight = front.Wings;
            if (front.Wings) { a.Parts![2] = BodySlot.LeftWing; a.Parts[3] = BodySlot.RightWing; }
            for (int i = 0; i < anatomy.Length; i++)
                a.Hp[i] = a.MaxHp[i] = Math.Max(1, (a.MaxHp[i] - (a.HpAdjustments?[i] ?? 0)) * (i < 6 ? g.Roll(mutation.MinPercent, mutation.MaxPercent + 1) :
                    mutation.MinPercent + (int)(WorldGen.Sample(g.Seed, a.Id, i) % (uint)(mutation.MaxPercent - mutation.MinPercent + 1))) / 100);
            a.HpAdjustments = null;
            a.Resist = g.Pick(mutation.Wards);
            // Vary resistance strengths without perturbing the procedural anatomy sequence.
            var random = new Random(unchecked(g.Seed * 65537 + a.Id));
            a.Innate[a.Resist] = random.Next(4, 15);
            var weak = ElementData.Names.Where(e => e != a.Resist).ToArray();
            a.Innate[weak[random.Next(weak.Length)]] = -random.Next(2, 11);
            // A world may also lack consciousness across a whole morphology,
            // independent of the separate per-individual roll above.
            int form = g.Roll(mutation.Forms.Length);
            if (WorldGen.Sample(g.Seed ^ 20917, form, (int)a.Role) % 100 < mutation.NoVitalityFormChance)
                a.HasVitality = false;
            a.Description = $"{mutation.Forms[form]}{g.Pick(mutation.Hides)}。一対の{front.Name}と{rear.Name}。";
            a.Attack = g.Roll(s.Attack, s.MaxAttack + 1) + front.Bonus;
            a.Defense += rear.Bonus;
            int count = g.Roll(mutation.MinSkills, mutation.MaxSkills + 1);
            bool usesPool = mutation.Skills.Any(s => SharedEffects.Skill(s, out _));
            while (a.Skills.Count < count)
            {
                // XML may mix named attacks and shared effects. Rebuild the
                // table for each free slot, excluding already learned skills.
                string skill = usesPool ? SharedEffects.PickSkill(random, mutation.Skills, a.Skills) : g.Pick(mutation.Skills);
                if (!a.Skills.Contains(skill)) a.Skills.Add(skill);
            }
            // Keep the 2–3 move limit and leave the anatomy RNG untouched.
            if (a.Skills.Count > s.Abilities.Length && random.Next(100) < 55 && SharedEffects.Draw(random, SharedEffects.Pool, EffectSource.Skill) is { } effect &&
                !a.Skills.Contains($"効能・{SharedEffects.Key(effect)}"))
            {
                a.Skills[^1] = $"効能・{SharedEffects.Key(effect)}";
            }
            // Use the existing wildlife roll for beasts and a separate seed for giants
            // so the new rhythm does not change later encounters in the same world.
            if (s.Cycle == null)
                a.Cycle = (ActivityCycle)(s.Role == Role.Beast ? g.Roll(3) :
                    (int)(WorldGen.Sample(g.Seed ^ 0x4B27, a.Id, (int)a.Role) % 3));
            if (s.Role == Role.Beast)
            {
                a.Territorial = g.Roll(2) == 0;
                a.Diet = g.Roll(2) == 0 ? Diet.Herbivore : Diet.Carnivore;
                a.Hostile = false;
            }
            AttackMethods.Generate(g, a, front.Method, rear.Method, mutation.FormMethods.ElementAtOrDefault(form));
        }
        foreach (string skill in a.Skills)
            if (SharedEffects.Skill(skill, out var trait))
                Sim.Payload(g, trait, SharedEffects.Seed(g, skill, a.Id));
        if (s.InitialStats.Length == 0) Stats.Wild(a);
        if (kindred == null) Passives.Roll(g, a);
        boss?.Apply(a);
        ItemLevels.Spawn(g, a, a.Role is Role.Giant or Role.Demon || a.Role == Role.Monster && s.Body.Armed, s, packBaseLevel);
        if (g.WildWorld) Tactics.Supply(g, a);
        g.AddInhabitant(a);
        return a;
    }

    internal static string UniqueName(Random rng, Func<string, bool> taken)
    {
        const string syllables = "アウエオカキクケコサシスセソタチツテトナニヌネノフミムメモヤユヨラリルレロワガギグゼゾダデドバビブ";
        string name;
        do
        {
            int n = rng.Next(3, 6);
            name = "";
            for (int i = 0; i < n; i++) name += syllables[rng.Next(syllables.Length)];
        }
        while (taken(name));
        return name;
    }

    static bool Habitat(Tile t) =>
        t.Walkable && !t.Up && !t.Down && t.SiteId == 0 &&
        (t.Biome == Biome.Ocean ? t.Terrain == Terrain.Sea && t.Aquatic :
            t.Terrain is not (Terrain.Road or Terrain.Bridge or Terrain.Water or Terrain.Lava or Terrain.Stairs));

    static Actor WildCreature(Game g, int x, int y, int i, int species)
    {
        var a = Create(g, species < 0 ? CreatureDefinitions.Special[Role.Beast] : Wildlife[i][species], x, y);
        a.Marine = i == (int)Biome.Ocean;
        return a;
    }

    public static void Spawn(Game g)
    {
        var used = g.Actors.Where(a => a.Alive && a.Z == 0).Select(a => (a.X, a.Y)).ToHashSet();
        // One founder per species plus each biome's legendary beast. Seed
        // neighboring prey and predators together, without scanning the world.
        int[] count = new int[Wildlife.Length];
        for (int sample = 0, finished = 0; sample < 20_000 && finished < Wildlife.Length; sample++)
        {
            int cx = g.Roll(Game.W), cy = g.Roll(Game.H);
            int i = (int)WorldGen.Natural(g, cx, cy).Biome;
            if (count[i] > Wildlife[i].Length) continue;
            for (int attempt = 0; attempt < 40; attempt++)
            {
                int x = cx + g.Roll(-4, 5), y = cy + g.Roll(-4, 5);
                if (!g.Inside(x, y) || used.Contains((x, y))) continue;
                Tile t = g.At(x, y);
                if ((int)t.Biome != i || !Habitat(t)) continue;
                used.Add((x, y));
                int species = count[i]++;
                WildCreature(g, x, y, i, species == Wildlife[i].Length ? -1 : species);
                if (count[i] > Wildlife[i].Length) { finished++; break; }
            }
        }
        SpawnLandmarks(g, g.Sites.Where(s => !s.IsTown));
        BossBirth.PlaceAll(g);
        EstablishBeasts(g);
        if (!g.WildWorld)
            foreach (var actor in g.Actors) Tactics.Supply(g, actor);
        g.WildWorld = true;
    }

    static void VisitHabitat(Game g)
    {
        Actor p = g.Player;
        if (!g.WildWorld || p.Z != 0) return;
        const int size = 40;
        uint original = g.State;
        for (int row = p.Y / size - 1; row <= p.Y / size + 1; row++)
            for (int col = p.X / size - 1; col <= p.X / size + 1; col++)
            {
                int sx = col * size, sy = row * size;
                if (!g.Inside(sx, sy) || !g.WildlifeRegions.Add(Game.Index(sx, sy, 0))) continue;
                g.State = unchecked((uint)g.Seed ^ (uint)col * 73856093u ^ (uint)row * 19349663u) | 1u;
                int remaining = g.Roll(3, 7);
                bool paired = false;
                for (int j = 0; j < 32 && remaining > 0; j++)
                {
                    int x = sx + g.Roll(size), y = sy + g.Roll(size);
                    if (!g.Inside(x, y) || p.Distance(x, y) <= 10) continue;
                    var t = g.At(x, y);
                    if (!Habitat(t) || g.Occupant(x, y) != null) continue;
                    int i = (int)t.Biome;
                    int species = g.Roll(Wildlife[i].Length);
                    var first = WildCreature(g, x, y, i, species);
                    remaining--;
                    // Include one pair in a newly explored region, within its existing head count.
                    if (paired || remaining == 0 || Wildlife[i][species] is not { FixedSex: null, Ecology.SeedPairs: true }) continue;
                    foreach (var (dx, dy) in new[] { (1,0), (0,1), (-1,0), (0,-1) })
                    {
                        int nx = x + dx, ny = y + dy;
                        if (nx < sx || nx >= sx + size || ny < sy || ny >= sy + size || p.Distance(nx, ny) <= 10) continue;
                        var cell = g.At(nx, ny);
                        if (cell.Biome != t.Biome || !Habitat(cell) || g.Occupant(nx, ny) != null) continue;
                        var mate = WildCreature(g, nx, ny, i, species);
                        mate.Sex = first.Sex == Sex.Male ? Sex.Female : Sex.Male;
                        paired = true;
                        remaining--;
                        break;
                    }
                }
            }
        g.State = original;
    }

    public static void SpawnLandmark(Game g, Site site) => SpawnLandmarks(g, [site]);

    internal static void SpawnLandmarks(Game g, IEnumerable<Site> sites)
    {
        var occupied = g.Actors.Where(a => a.Alive).Select(a => (a.X, a.Y, a.Z)).ToHashSet();
        occupied.Add((g.Player.X, g.Player.Y, g.Player.Z));
        int cave = g.Actors.Count(a => a.Role is Role.Demon or Role.Giant);
        var random = new Random(unchecked(g.Seed * 17341 + g.Actors.Count));
        var decks = CreatureDefinitions.Tiers.Select(_ => new Queue<CreatureDefinition>()).ToArray();
        foreach (var site in sites)
        {
            if (site.IsTown || site.Kind == SiteKind.Tower && site.Wizard) continue;
            bool lair = site.Kind == SiteKind.Lair;
            bool small = site.Kind is SiteKind.Dungeon or SiteKind.Tower && StructureCatalog.Definition(site.Type).Small;
            bool unique = !site.IsFlasia && site.ClanId == "" && site.Mountainside == MountainDen.None && site.Kind == SiteKind.Dungeon &&
                StructureCatalog.Definition(site.Type).Layout == Layout.Cave && cave < SpawnRules.CaveGuardians;
            for (int z = site.MinZ; z <= site.MaxZ; z++)
            {
                if (lair && z != site.EndZ || z == 0 && site.EndZ != 0 && site.Mountainside != MountainDen.Goblin) continue;
                if (site.Mountainside is MountainDen.Goblin or MountainDen.Bandit)
                {
                    DenGuards(g, site, z, occupied);
                    continue;
                }
                var cells = g.Cells(site, z).ToArray();
                var stairs = cells.Where(c => c.Tile.Up || c.Tile.Down).ToArray();
                var choices = cells.Where(c => c.Tile.Walkable && !c.Tile.Up && !c.Tile.Down &&
                    c.Tile.Terrain is not (Terrain.Lava or Terrain.Door or Terrain.Stairs)
                    && !occupied.Contains((c.X, c.Y, z))).ToArray();
                if (choices.Length == 0) continue;
                // Give arrivals a landing zone. If a very small level is crowded,
                // keep the most distant remaining cell for its guardian.
                int Clearance((int X, int Y, Tile Tile) c) => stairs.Length == 0 ? 3 :
                    stairs.Min(s => Math.Max(Math.Abs(s.X - c.X), Math.Abs(s.Y - c.Y)));
                // A central stair in a 7x7 room leaves only two tiles to its inside wall.
                var safe = choices.Where(c => Clearance(c) >= (small ? 2 : 3) &&
                    (!small || c.Tile.Trap == null && !c.Tile.Aquatic && c.Tile.Terrain != Terrain.Water) &&
                    !g.At(c.X, c.Y, z + 1).Open).ToArray();
                if (small && safe.Length == 0) continue;
                int tier = Math.Clamp(site.Difficulty + Math.Max(0, Math.Abs(z) - 1) / SpawnRules.FloorsPerTier, 1, 5);
                if (site.ClanId != "")
                {
                    var group = Strongholds.Group(g, site, tier, z);
                    bool Suitable(Tile t) => !t.Aquatic && t.Trap == null && t.Terrain is not (Terrain.Water or Terrain.Oasis);
                    var room = safe.Where(c => Suitable(c.Tile)).ToArray();
                    if (room.Length < group.Length)
                        room = choices.Where(c => Clearance(c) >= 2 && Suitable(c.Tile) && !g.At(c.X, c.Y, z + 1).Open).ToArray();
                    if (room.Length == 0) continue;
                    var center = g.Pick(room);
                    int index = 0;
                    foreach (var cell in room.OrderByDescending(c => Clear(g, center.X, center.Y, c.X, c.Y, z))
                        .ThenBy(c => Math.Max(Math.Abs(c.X - center.X), Math.Abs(c.Y - center.Y))))
                    {
                        if (!occupied.Add((cell.X, cell.Y, z))) continue;
                        // A stronghold has one chief on its last floor, even if
                        // the pack spans many floors or includes stronger species.
                        int pack = index == 0 && z == site.EndZ ? group.Max(s => s.BaseLevel) : 0;
                        Create(g, group[index], cell.X, cell.Y, site.Id, z, packBaseLevel: pack);
                        if (++index == group.Length) break;
                    }
                    continue;
                }
                var (x, y, _) = safe.Length == 0 ? choices.MaxBy(Clearance) : g.Pick(safe);
                occupied.Add((x, y, z));
                if (site.IsFlasia && site.EndZ == z)
                {
                    var pool = CreatureDefinitions.Tiers[tier - 1];
                    var free = pool.Where(c => !SpawnRules.Managed.Contains(c)).ToArray();
                    var guardian = Create(g, g.Pick(free.Length == 0 ? pool : free), x, y, site.Id, z);
                    site.FlasiaGuardianId = guardian.Id;
                }
                else if (lair) Create(g, CreatureDefinitions.Special[Role.Boss], x, y, site.Id, z);
                else if (unique && z == site.EndZ)
                {
                    bool giant = cave++ % 2 == 1;
                    Create(g, CreatureDefinitions.Special[giant ? Role.Giant : Role.Demon], x, y, site.Id, z);
                }
                else
                {
                    // Enter near the site's base danger and increase the
                    // challenge every four floors in either direction.
                    var (rule, context, count) = SpawnRules.Pick(g, site, x, y, z, tier);
                    if (rule != null)
                    {
                        // A rule can request several monsters but only have room
                        // for one. Assign the leader after reserving real cells.
                        List<(int X, int Y)> positions = [(x, y)];
                        if (count > 1)
                        {
                            foreach (var cell in safe.OrderBy(c => Math.Max(Math.Abs(c.X - x), Math.Abs(c.Y - y))))
                            {
                                if (positions.Count >= count) break;
                                if (!Clear(g, x, y, cell.X, cell.Y, z) || !occupied.Add((cell.X, cell.Y, z))) continue;
                                positions.Add((cell.X, cell.Y));
                            }
                        }
                        var group = positions.Select((cell, index) => Create(g, rule.Type, cell.X, cell.Y, site.Id, z,
                            packBaseLevel: positions.Count > 1 && index == 0 ? rule.Type.BaseLevel : 0)).ToList();
                        if (rule.Handler is { } handler && ModHooks.Enabled(handler))
                        {
                            try { handler.Placed(g, context, group.AsReadOnly()); }
                            catch (Exception ex) { ModHooks.Failed(g, handler, ex); }
                        }
                        continue;
                    }
                    var deck = decks[tier - 1];
                    if (deck.Count == 0)
                    {
                        var kinds = CreatureDefinitions.Tiers[tier - 1].ToArray();
                        random.Shuffle(kinds);
                        foreach (var kind in kinds) if (!SpawnRules.Managed.Contains(kind)) deck.Enqueue(kind);
                        if (deck.Count == 0) continue;
                    }
                    Create(g, deck.Dequeue(), x, y, site.Id, z);
                }
            }
        }
    }
}
