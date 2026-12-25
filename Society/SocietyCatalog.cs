namespace Resanagia;

public partial class Actor
{
    // A stronger edition of a learned spell upgrades the existing skill.
    public Dictionary<string, int> SpellRanks = [];
}

public partial class Item
{
    internal Item MakeCopy(int id, bool known)
    {
        if (Rarity == Rarity.Unique) throw new InvalidOperationException("唯一品は複製できません。");
        Item copy = (Item)MemberwiseClone();
        copy.Contents = [];
        copy.Id = id;
        copy.ReadCount = 0;
        copy.Identified = known;
        return copy;
    }
}

public static partial class Society
{
    internal const int WorkshopCount = 40;
    static readonly string[] Motifs =
        ["茨", "南風", "七星", "薄明", "白鷺", "夕凪", "真珠", "焔", "北辰", "追憶", "蒼天", "斑雪",
         "月影", "霜", "銀雨", "咎人", "灯火", "朱雀", "残響", "潮騒", "沈黙", "孤狼", "雲雀", "黄金樹"];
    static readonly string[] Materia = ["赤百合", "黒麦", "硫黄", "月晶石", "朽木", "水晶粉", "藍苔", "珊瑚砂", "緑青", "竜胆", "灰茸", "蜂蜜"];
    static readonly string[] Pigments = ["真紅", "桃色", "群青", "乳白色", "琥珀色", "緋色", "藍色", "金色", "銀色", "草色", "紫紺", "柿色"];
    static readonly string[] Craft = ["燻した", "磨いた", "重ねた", "編んだ", "焼いた", "刻んだ"];
    static Item DesignUnique(Game g, string baseId, int year) =>
        Design(g, ItemDefinitions.All[baseId], Rarity.Unique, year);

    static Item Design(Game g, ItemDef def, Rarity rarity, int year)
    {
        int rank = (int)rarity;
        string pigment = g.Pick(Pigments), ingredient = g.Pick(Materia);
        string motif = g.Pick(Motifs), accent = g.Pick(Motifs);
        while (motif == accent) accent = g.Pick(Motifs);
        var material = g.Pick(def.Materials);
        Item i = def.Create(g, material);
        i.Year = year;
        i.Rarity = rarity;
        i.Price = def.Price * (new[] { 14, 29, 59, 120, 240, 420 }[rank] + g.Roll(6)) / 14;
        i.Name = $"{motif}の{def.Name}";
        switch (def.Kind)
        {
            case Kind.Weapon:
            case Kind.Armor:
                bool weapon = def.Kind == Kind.Weapon;
                bool unique = rarity == Rarity.Unique;
                i.Name = (unique ? $"《{motif}と{accent}》" : $"{motif}・") + def.FullName(material, g.Roll(3));
                i.Appearance = $"{pigment}の{def.Name}";
                i.Recipe = $"{ingredient}で{g.Pick(Craft)}{material.Name}";
                int quality = unique ? g.Roll(-3, weapon ? 14 : 9) : rank * (weapon ? 2 : 1) + g.Roll(2);
                i.Power = GearPower(def, material, quality);
                Gear.Enchant(g, i);
                break;
            case Kind.Potion:
                i.Appearance = $"{pigment}の薬瓶";
                i.Recipe = $"{ingredient}と{g.Pick(ItemDefinitions.Tributes).Name}を{g.Roll(2, 10)}刻煮る";
                i.Power += rank * 4 + g.Roll(5);
                break;
            case Kind.Scroll:
            case Kind.Book:
                string medium = def.Kind == Kind.Book ? "魔法書" : "巻物";
                i.Appearance = $"{pigment}の{medium}";
                i.Recipe = $"{ingredient}の墨で{accent}の印を描く";
                i.Power += rank * 2 + g.Roll(2);
                break;
        }
        return i;
    }

    internal static int GearPower(ItemDef def, MaterialDef material, int quality) =>
        Math.Max(1, def.Power + quality + def.Modifier(material));

    // Catalog templates have their own IDs and never circulate as physical objects.
    // Eight workshops per century. Their recipes outlive the towns that devised them.
    static void Workshops(Game g)
    {
        var years = g.History.Where(e => e.Year < g.Year).Select(e => e.Year).Distinct().Order().ToArray();
        var titles = new HashSet<string>();
        var patterns = ItemDefinitions.All.Values.Where(d => !Arrows.Oil(d.Effect)).GroupBy(d => d.Kind).ToDictionary(group => group.Key, group => group.ToArray());
        // Start each equipment cycle in a different order, without skipping rarer shapes.
        var remaining = new Dictionary<Kind, List<ItemDef>> { [Kind.Weapon] = [], [Kind.Armor] = [] };
        for (int period = 0; period < WorkshopCount; ++period)
        {
            int year = years.Length == 0 ? 1 : years[period * years.Length / WorkshopCount];
            var towns = g.Sites.Where(s => (s.IsTown || s.Kind == SiteKind.Ruin) && s.Founded <= year && s.Founded > 0 &&
                (s.Ruined == 0 || s.Ruined > year)).ToArray();
            string school = towns.Length > 0 ? g.Pick(towns).Name : g.Pick(Motifs) + "峠";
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
                Item i = Design(g, def, rarity, year);
                Discipline.Imprint(g, i, school);
                if (!titles.Add(i.Name))
                {
                    i.Name = $"{person}式・{i.Name}";
                    if (!titles.Add(i.Name)) i.Name += $"（第{period + 1}工房）";
                }
                works.Add(i);
                g.Catalog.Add(i);
            }
            var best = works.MaxBy(i => i.Rarity)!;
            g.History.Add(new(year, $"{school}の{person}工房が「{best.Name}」など五つの製法を伝えた。"));
        }
        GenerateRelics(g);
    }

    static Item Copy(Game g, Kind kind, int tier = 0, bool known = true, string? effect = null, bool basic = false)
    {
        var pool = g.Catalog.Where(i => i.Kind == kind && (effect == null || i.Effect == effect));
        if (basic) pool = pool.Where(i => Gear.Starter(i.BaseId));
        var options = pool.Where(i => (int)i.Rarity == tier).ToArray();
        if (options.Length == 0) options = pool.OrderBy(i => Math.Abs((int)i.Rarity - tier)).Take(1).ToArray();
        var item = g.Pick(options).MakeCopy(g.Id(), known);
        Gear.Enchant(g, item);
        return item;
    }

    static Item TradeGood(Game g) => ItemDefinitions.Supply(g, g.Pick(ItemDefinitions.Tributes).Id);

    static Item Treasure(Game g, int danger, int level = 1)
    {
        int roll = g.Roll(100) + Math.Clamp(danger, 0, 6) * 4;
        int tier = roll < 60 ? 0 : roll < 85 ? 1 : roll < 104 ? 2 : roll < 116 ? 3 : 4;
        var item = Copy(g, (Kind)g.Roll(5), tier, g.Roll(4) == 0);
        ItemLevels.Apply(item, level);
        return item;
    }

    static void Put(Game g, Item i, int x, int y, int z)
    {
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
        int end = site.EndZ;
        if (site.Kind == SiteKind.Tower && site.Wizard)
        {
            var wizard = Inhabitant(g, site, end, Role.Merchant, Facility.Magic);
            wizard.Knowledge = 3;
            wizard.Background = "この塔で竜の行方を調べている。";
            wizard.Bag.Add(Copy(g, Kind.Book, (int)Rarity.Legendary));
            if (g.MarketsReady) Markets.Open(g, wizard);
            int arrival = Math.Max(site.Founded, g.Year - g.Roll(1, 10));
            g.History.Add(new(arrival, $"魔術師{wizard.Name}が{site.Name}の{Game.LevelName(end)}で竜の研究を始めた。", site.Id));
        }
        else if (end < 0 && (!g.Actors.Any(a => a.Role == Role.Captive) || g.Roll(7) == 0))
            Inhabitant(g, site, g.Roll(end, 0), Role.Captive, Facility.None);

        if (end == 0)
        {
            Cache(g, Treasure(g, site.Difficulty), site, 0);
            return;
        }
        for (int depth = 1; depth <= Math.Abs(end); depth++)
        {
            int z = depth * Math.Sign(end);
            var loot = Treasure(g, site.Difficulty + depth - 1);
            if ((site.Id + depth + (long)g.Seed) % 9 == 0)
            {
                var chest = ItemDefinitions.Supply(g, "chest");
                chest.Contents.Add(loot);
                if (chest.Power > 1) chest.Contents.Add(ItemDefinitions.Supply(g, "rations"));
                Wands.Treasure(g, chest);
                loot = chest;
            }
            Cache(g, loot, site, z);
            if (g.Roll(4) == 0) Cache(g, TradeGood(g), site, z);
        }
    }

    public static void Generate(Game g)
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
            var item = pattern.MakeCopy(g.Id(), g.Roll(4) == 0);
            Gear.Enchant(g, item);
            Cache(g, item, site, site.EndZ);
        }
        Markets.Generate(g);
        Family.Generate(g);
        Roads.Generate(g);
        Guilds.Generate(g);
        foreach (var town in g.Sites.Where(s => s.IsTown)) SeatInformant(g, town);
        Errands.Refresh(g);
        g.History = g.History.OrderBy(e => e.Year).ToList();
    }

    public static void StartingKit(Game g)
    {
        Actor p = g.Player;
        p.Gold = 80;
        p.Weapon = Copy(g, Kind.Weapon, basic: true);
        p.Armor = Copy(g, Kind.Armor, basic: true);
        Stats.Refresh(p, true);
        p.Bag.AddRange([ItemDefinitions.Supply(g, "torch"), ItemDefinitions.Supply(g, "torch"),
            Copy(g, Kind.Potion, effect: "治癒"), Copy(g, Kind.Book, effect: "鑑定")]);
        for (int j = 0; j < 6; j++) p.Bag.Add(ItemDefinitions.Supply(g, "rations"));
    }
}
