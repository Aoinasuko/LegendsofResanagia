namespace Resanagia;

public partial class Actor
{
    // A stronger edition of a learned spell upgrades the existing skill.
    public Dictionary<string, int> SpellRanks = [];
}

public partial class Item
{
    // Copies retain the birthplace of their design, even when the original
    // settlement is gone or they are later sold in another country.
    public string WorkshopName = "", WorkshopStory = "";

    internal Item MakeCopy(Game game, bool known)
    {
        var copy = MakeCopy(game.Id(), known);
        if (ItemDefinitions.Behavior(copy) is { } handler && ModHooks.Enabled(handler))
        {
            try { handler.OnCopied(game, copy, Id); }
            catch (Exception ex) { ModHooks.Failed(game, handler, ex); }
        }
        return copy;
    }

    internal Item MakeCopy(int id, bool known)
    {
        if (Rarity == Rarity.Unique) throw new InvalidOperationException("唯一品は複製できません。");
        Item copy = (Item)MemberwiseClone();
        if (ModData != null) copy.ModData = new(ModData, StringComparer.Ordinal);
        copy.Contents = [];
        if (Entries != null) copy.Entries = [.. Entries];
        copy.Id = id;
        copy.Acquirer = 0;
        copy.Acquisition = 0;
        copy.ReadCount = 0;
        copy.Egg = null;
        copy.Identified = known;
        return copy;
    }
}

public static partial class Society
{
    internal const int WorkshopCount = 40;
    static string[] Motifs => Vocabulary.Get("SocietyCatalog.Motifs");
    static string[] Materia => Vocabulary.Get("SocietyCatalog.Materia");
    static string[] Pigments => Vocabulary.Get("SocietyCatalog.Pigments");
    static string[] Craft => Vocabulary.Get("SocietyCatalog.Craft");
    static Item DesignUnique(Game g, string baseId, int year) =>
        Design(g, ItemDefinitions.All[baseId], Rarity.Unique, year);

    static Item Design(Game g, ItemDef def, Rarity rarity, int year, MaterialDef? material = null, string? school = null)
    {
        int rank = (int)rarity;
        string pigment = g.Pick(Pigments), ingredient = g.Pick(Materia);
        string motif = g.Pick(Motifs), accent = g.Pick(Motifs);
        while (motif == accent) accent = g.Pick(Motifs);
        material ??= g.Pick(def.Materials);
        Item i = def.Create(g, material);
        i.Year = year;
        i.Rarity = rarity;
        int multiplier = new[] { 14, 29, 59, 120, 240, 420 }[rank] + g.Roll(6);
        i.Name = ItemNames.Named(g, i, Loc.Label(def.Name));
        switch (def.Kind)
        {
            case Kind.Weapon:
            case Kind.Armor:
                bool weapon = def.Kind == Kind.Weapon;
                bool unique = rarity == Rarity.Unique;
                int style = g.Roll(3);
                i.Name = unique ? ItemNames.Unique(g, i, def.FullName(material, 2))
                    : ItemNames.Named(g, i, def.FullName(material, style));
                i.Appearance = Loc.T("Gen.Gear.Look", pigment, Loc.Label(def.Name));
                i.Recipe = Loc.T("Gen.Gear.Recipe", ingredient, g.Pick(Craft), Loc.Label(material.Name));
                int quality = unique ? g.Roll(-3, weapon ? 14 : 9) : rank * (weapon ? 2 : 1) + g.Roll(2);
                i.Power = GearPower(def, material, quality);
                Gear.Enchant(g, i);
                break;
            case Kind.Potion:
                i.Appearance = Loc.T("Gen.Potion.Look", pigment);
                i.Recipe = Loc.T("Gen.Potion.Recipe", ingredient, Loc.Label(g.Pick(ItemDefinitions.Tributes).Name), g.Roll(2, 10));
                i.Power += rank * 4 + g.Roll(5);
                break;
            case Kind.Scroll:
            case Kind.Book:
                string medium = Loc.T("Items.Formula." + def.Kind);
                i.Appearance = Loc.T("Gen.Gear.Look", pigment, medium);
                i.Recipe = Loc.T("Gen.Scroll.Recipe", ingredient, accent);
                i.Power += rank * 2 + g.Roll(2);
                break;
        }
        if (school != null) Discipline.Imprint(g, i, school);
        i.Price = EffectPrices.Base(i.Kind, i.Effect, i.Formula, i.Power, def.Price) * multiplier / 14;
        return i;
    }

    internal static int GearPower(ItemDef def, MaterialDef material, int quality) =>
        Math.Max(1, def.Power + quality + def.Modifier(material));

    // Catalog templates have their own IDs and never circulate as physical objects.
    // Eight workshops per century. Their recipes outlive the towns that devised them.
    static void Workshops(Game g)
    {
        var years = g.History.Where(e => e.Year > 0 && e.Year < g.Year).Select(e => e.Year).Distinct().Order().ToArray();
        var titles = new HashSet<string>();
        var patterns = ItemDefinitions.All.Values.Where(d => d.Effect != "白紙" && !Arrows.Oil(d.Effect) && FixedFormulas.Circulates(d.Effect)).GroupBy(d => d.Kind).ToDictionary(group => group.Key, group => group.ToArray());
        // Start each equipment cycle in a different order, without skipping rarer shapes.
        var remaining = new Dictionary<Kind, List<ItemDef>> { [Kind.Weapon] = [], [Kind.Armor] = [] };
        int periods = Math.Max(WorkshopCount, new[] { Kind.Book, Kind.Scroll, Kind.Potion }.Max(k => patterns[k].Length));
        for (int period = 0; period < periods; ++period)
        {
            int year = years.Length == 0 ? 1 : years[(int)((long)period * years.Length / periods)];
            var towns = g.Sites.Where(s => (s.IsTown || s.Kind == SiteKind.Ruin) && s.Founded <= year && s.Founded > 0 &&
                (s.Ruined == 0 || s.Ruined > year)).ToArray();
            string school = towns.Length > 0 ? g.Pick(towns).Name : Loc.T("Gen.School", g.Pick(Motifs));
            string person = GivenName(g);
            List<Item> works = [];
            foreach (Kind type in new[] { Kind.Weapon, Kind.Armor, Kind.Book, Kind.Scroll, Kind.Potion })
            {
                // Spread legendary discoveries across history, never duplicate a title.
                int choice = g.Roll(100);
                Rarity rarity = period < 5 ? Rarity.Common : period == 5 ? Rarity.Uncommon : (period + (int)type * 7) % 31 == 0 ? Rarity.Legendary
                    : choice < 48 ? Rarity.Common : choice < 78 ? Rarity.Uncommon
                    : choice < 94 ? Rarity.Rare : Rarity.Epic;
                ItemDef def;
                if (remaining.TryGetValue(type, out var cycle))
                {
                    if (cycle.Count == 0) cycle.AddRange(patterns[type]);
                    var candidates = cycle;
                    if (period is 0 or 5)
                    {
                        var starters = cycle.Where(d => Gear.Starter(d.Id)).ToList();
                        if (starters.Count > 0) candidates = starters;
                    }
                    def = g.Pick(candidates);
                    cycle.Remove(def);
                }
                else def = patterns[type][period % patterns[type].Length];
                Item i = Design(g, def, rarity, year, school: school);
                if (!titles.Add(i.Name))
                {
                    i.Name = Loc.T("Gen.Maker", person, i.Name);
                    if (!titles.Add(i.Name)) i.Name += Loc.T("Gen.Workshop", period + 1);
                }
                works.Add(i);
                g.Catalog.Add(i);
            }
            var best = works.MaxBy(i => i.Rarity)!;
            string story = FaithOrigins.Append(g, best, Loc.T("Gen.Design", school, person, best.Label));
            foreach (var item in works)
            {
                item.WorkshopName = school;
                item.WorkshopStory = story;
            }
            g.History.Add(new(year, story));
        }
    }

    static Item Copy(Game g, Kind kind, int tier = 0, bool known = true, string? effect = null, bool basic = false)
    {
        var pool = g.Catalog.Where(i => i.Kind == kind && (effect == null || i.Effect == effect));
        if (basic) pool = pool.Where(i => Gear.Starter(i.BaseId));
        var options = pool.Where(i => (int)i.Rarity == tier).ToArray();
        if (options.Length == 0) options = pool.OrderBy(i => Math.Abs((int)i.Rarity - tier)).Take(1).ToArray();
        var item = g.Pick(options).MakeCopy(g, known);
        Gear.Enchant(g, item);
        return item;
    }

    static Item TradeGood(Game g) => ItemDefinitions.Supply(g, g.Pick(ItemDefinitions.Tributes).Id);


    static void Put(Game g, Item i, int x, int y, int z)
    {
        if (i is { Kind: Kind.Gold, Id: 0 }) ItemDefinitions.Materialize(g, i);
        i.X = x;
        i.Y = y;
        i.Z = z;
        g.Ground.Add(i);
    }

    static bool Dry(Tile tile) => tile.Walkable && tile.Terrain is not (Terrain.Lava or Terrain.Water);

    // Leave stairs, holes and the space directly beneath a vertical drop clear.
    static List<(int X, int Y)> Spaces(Game g, Site site, int z)
    {
        var spaces = new List<(int X, int Y)>();
        if (z == 0 && site.Kind == SiteKind.Ruin) return [(site.X, site.Y)];
        foreach (var (x, y, t) in g.Cells(site, z))
        {
            if (Dry(t) && !t.Up && !t.Down && !g.At(x, y, z + 1).Open &&
                g.Player.Distance(x, y, z) != 0) spaces.Add((x, y));
        }
        return spaces;
    }

    static void Cache(Game g, Item item, Site site, int z)
    {
        int level = ItemLevels.Floor(site.Difficulty + Math.Max(0, Math.Abs(z) - 1));
        ItemLevels.Apply(item, site.BoundLevel(level + (int)item.Rarity * 4));
        if (z < 0 && item.Kind == Kind.Container) WorldGen.ArmTreasure(g, site, item, z);
        foreach (var child in item.Contents) ItemLevels.Apply(child, site.BoundLevel(level + (int)child.Rarity * 4));
        var cells = Spaces(g, site, z);
        int offset = g.Roll(cells.Count);
        for (int n = 0; n < cells.Count; ++n)
        {
            var (x, y) = cells[(offset + n) % cells.Count];
            if (g.Occupant(x, y, z) != null) continue;
            if (g.Ground.Any(i => i.X == x && i.Y == y && i.Z == z)) continue;
            Put(g, item, x, y, z);
            return;
        }
        // A tiny occupied vault may only have a single floor square left.
        var spot = cells.First(c => g.Occupant(c.X, c.Y, z) == null);
        Put(g, item, spot.X, spot.Y, z);
    }

    // A motionless resident must not block the only passage to another stair.
    static Actor Inhabitant(Game g, Site site, int z, Role role, Facility room)
    {
        var cells = Spaces(g, site, z);
        int offset = g.Roll(cells.Count);
        for (int n = 0; n < cells.Count; ++n)
        {
            var pos = cells[(offset + n) % cells.Count];
            if (g.Occupant(pos.X, pos.Y, z) != null ||
                g.Ground.Any(i => i.X == pos.X && i.Y == pos.Y && i.Z == z)) continue;
            if (WorldGen.CanBlock(g, site, pos.X, pos.Y, z))
                return Person(g, site, pos.X, pos.Y, role, room, z);
        }
        throw new InvalidOperationException($"{site.Name}の{Game.LevelName(z)}には通路を塞がずに立てる床がない。");
    }

    public static void PopulateLandmark(Game g, Site site)
    {
        if (site.IsTown || g.Catalog.Count == 0 || site.Kind == SiteKind.Lair) return;
        if (site.Kind == SiteKind.Ruin)
        {
            Markets.ScatterRemnants(g, site);
            return;
        }
        int end = site.EndZ;
        if (site.Kind == SiteKind.Tower && site.Wizard)
        {
            var wizard = Inhabitant(g, site, end, Role.Merchant, Facility.Magic);
            wizard.Knowledge = 3;
            wizard.Background = Loc.T("Gen.Wizard");
            wizard.Bag.Add(Copy(g, Kind.Book, (int)Rarity.Legendary));
            if (g.MarketsReady) Markets.Open(g, wizard);
            int arrival = Math.Max(site.Founded, g.Year - g.Roll(1, 10));
            g.History.Add(new(arrival, Loc.T("Gen.Dragon", wizard.Name, site.Name, Game.LevelName(end)), site.Id));
        }
        else if (!site.IsFlasia && end < 0 && (!g.Actors.Any(a => a.Role == Role.Captive) || g.Roll(7) == 0))
            Inhabitant(g, site, g.Roll(end, 0), Role.Captive, Facility.None);

        if (end == 0)
        {
            foreach (var item in Treasure(g, new(LootSource.Floor, site, 0, site.Difficulty, 1, null, null)))
                Cache(g, item, site, 0);
            return;
        }
        for (int depth = 1; depth <= Math.Abs(end); depth++)
        {
            int z = depth * Math.Sign(end);
            bool boxed = LootData.ChestEvery > 0 && (site.Id + depth + (long)g.Seed) % LootData.ChestEvery == 0;
            var drops = Treasure(g, new(boxed ? LootSource.Chest : LootSource.Floor, site, z,
                site.Difficulty + depth - 1, 1, null, null));
            if (boxed && drops.Count > 0)
            {
                var chest = ItemDefinitions.Supply(g, LootData.Chest);
                foreach (var item in drops)
                    if (item.Kind != Kind.Container && chest.Contents.Count < chest.Power) chest.Contents.Add(item);
                    else Cache(g, item, site, z);
                if (chest.Contents.Count < chest.Power) chest.Contents.Add(ItemDefinitions.Supply(g, LootData.Provision));
                Wands.Treasure(g, chest);
                Cache(g, chest, site, z);
            }
            else foreach (var item in drops) Cache(g, item, site, z);
            if (LootData.Chance(g, LootData.TradeEvery)) Cache(g, TradeGood(g), site, z);
        }
    }

    public static void Generate(Game g) => Generate(g, postRequests: true);

    internal static void Generate(Game g, bool postRequests)
    {
        Workshops(g);
        Technology.Generate(g);
        Cooking.Generate(g);
        List<Site> ruins = [];
        foreach (Site site in g.Sites)
        {
            if (site.IsTown) { PopulateTown(g, site); continue; }
            if (site.Kind == SiteKind.Lair) continue;
            if (site.EndZ != 0) ruins.Add(site);
            PopulateLandmark(g, site);
        }
        // Every legendary recipe has a surviving exemplar, including on worlds
        // where all the random drops happen to be lower grades.
        foreach (var pattern in g.Catalog.Where(i => i.Rarity == Rarity.Legendary && ruins.Count > 0))
        {
            var site = g.Pick(ruins);
            var item = pattern.MakeCopy(g, g.Roll(4) == 0);
            Gear.Enchant(g, item);
            Cache(g, item, site, site.EndZ);
        }
        Markets.Generate(g);
        Family.Generate(g);
        Roads.Generate(g);
        Guilds.Generate(g);
        foreach (var town in g.Sites.Where(s => s.IsTown)) SeatInformant(g, town);
        if (postRequests) Errands.Refresh(g);
        g.History = g.History.OrderBy(e => e.Year).ToList();
    }

    public static void StartingKit(Game g) => StartingKit(g, StartingKits.Select(g, g.Player.Species, g.Player.Background));
}
