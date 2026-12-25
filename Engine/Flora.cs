using System.Xml.Linq;

namespace Resanagia;

public enum Essence
{
    Heal, Mana, Antidote, Light, Ward, Food, Poison, Paralysis,
    Pain, Fire, Frost, Shock, Mutation, Sleep, Ignite, Blast,
    Drowsy, Air, Repair, Map, Rescue, Shelter, Scorch, BurnPaper,
    Acid, Choke, Soak, Taint, Frostbite, Conduct, Shatter, Stun,
    SlowPoison, Dizzy, HolyBurn, Cut, Drain, Quake, Vampire, DragonBreath,
    Identify, Charge, Douse, Pillar, Spill, Nova, Briar, Rime,
    Miasma, Mine, Spring, Refuge, Glitter, Blink, Exchange, Shove,
    Reel, Vortex, Scatter, Rally, Escape, StairCall, Ambush, Chain,
    Cinder, Steam, Thunder, Solar, Lunar, Avalanche, Caltrops, Aftershock,
    Lure, Ripen, Blight, SeedRain, WildGift, Thaw, StillAir, WashAway,
    Feast, Famine, FloodLungs, Foresight, DispelTraps, Magnet, Alarm, Silence,
    Confuse, Veil, Echo, MirrorPool, Offering, ShatterGear, InstantHeal, InstantDeath,
    DeathClock, EraseSpecies, BreakCurse, Staunch, PurgeStone, DeepScar, LifeDrain, ShareWounds,
    VitalSurge, LastBreath, ManaBurn, ManaSiphon, BloodPrice, Dispel, ToxicBloom, Petrify,
    Vertigo, Lacerate, Knockout, SnuffLight, Disarm, MendGear, InvertAffix, StripRune,
    Appraise, BlankPage, Dilute, SealBag, ScatterPack, RechargeWand, DrainWand, Fletching,
    SpoilFood, HoneBlade, TemperArmor, Salvage, NullPoison, Awaken, Haste, Wither,
    Fever, StillBlood, TrainTalent, Amnesia, Growth, Reforge, ManaShield,
    Infrared, Telepathy, Invisibility, SensoryShock, Survey, Dowsing,
    TreasureHunt, TrapSense, Heritage, Trail, Anchor, Tripwire,
    Snare, FaminePact, Deadeye, EvasionDance, BorrowedTime, ManaDebt,
    Sanctuary, Nightmare, Reprieve, BurningWill, Crystallize, Molt,
    Panic, TransmutePain, MindOverBody, Catalysis, Shiver, Afterglow,
    Execution, Mercy, Shackle, MirrorStrike, CoinShot, DreamFeast,
    NullStrike, PackStrike, WallPin, FrostShock, Rescribe, SpellTrade,
    Unbind, Temper, Featherweight, BrittleWand, CollectTithe, DryRation,
    Germinate, Distill, TreasureTax, Kindling, Fumigate, Pollinate,
    Mildew, FallFruit, Prolong, Inversion, Discharge, Deflection, Regrow,
}
public enum Spread { Seed, Runner, Wind, Spore, Animal, Water, Burst }

// A world's strains are saved with their properties. Editing the XML only
// changes the founder varieties of newly created worlds.
public sealed partial record Plant(string Id, string Name, string Type, Biome[] Biomes,
    int MinTemp, int MaxTemp, int Days, int Yield, Essence Effect, int Power,
    int Touch, int Spores, bool Detox, bool Fixed, Spread Spread = Spread.Seed, int Vigor = 3, int Range = 2);

public partial class Game
{
    public List<Plant> Plants = [];
}

public partial class Item
{
    public string PlantId = "";
}

internal static partial class Flora
{
    static readonly List<Plant> founders = [];
    internal static Plant? Founder(string id) => founders.Find(p => p.Id == id);
    static int wildCount;

    static readonly string[] types = ["作物", "薬草", "キノコ"];

    public static void Load() => Load(XmlData.Root("Plants.xml", "Plants"));

    internal static void Load(XElement root)
    {
        root.Only("generated");
        int count = root.Number("generated", 1, 1000);
        List<Plant> definitions = [];
        HashSet<string> ids = [], names = [];
        foreach (var e in root.Elements())
        {
            if (e.Name != "Plant" || e.HasElements) throw e.Error("固定種は Plant で定義してください。");
            e.Only("id", "name", "type", "biomes", "minTemp", "maxTemp", "days", "yield",
                "effect", "power", "touch", "spores", "detox", "spread", "vigor", "range");
            string id = e.Required("id"), name = e.Required("name"), type = e.Required("type");
            if (id.StartsWith("wild-") || id.Any(char.IsWhiteSpace) || !ids.Add(id) || !names.Add(name))
                throw e.Error("名前と ID は重複できません。ID に空白や接頭辞 wild- は使えません。");
            if (!types.Contains(type)) throw e.Error("type は作物、薬草、キノコから指定してください。");
            var biomes = new List<Biome>();
            foreach (string key in e.Required("biomes").Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries))
            {
                if (!BiomeData.TryParse(key, out var b) ||
                    b == Biome.Ocean || biomes.Contains(b)) throw e.Error($"生育地「{key}」は不正または重複しています。");
                biomes.Add(b);
            }
            int min = e.Number("minTemp", -60, 90), max = e.Number("maxTemp", min, 90);
            int touch = e.Attribute("touch") == null ? 0 : e.Number("touch", 0, 40);
            int spores = e.Attribute("spores") == null ? 0 : e.Number("spores", 0, 99);
            var effect = e.Choice<Essence>("effect");
            bool detox = e.Flag("detox");
            if (spores > 0 && type != "キノコ") throw e.Error("胞子を設定できるのはキノコです。");
            if (detox && effect != Essence.Poison) throw e.Error("加熱解毒は毒を持つ食材にだけ設定できます。");
            var spread = e.Choice<Spread>("spread");
            int range = e.Number("range", 1, spread == Spread.Runner ? 1 : 32);
            if (spores > 0 && spread != Spread.Spore) throw e.Error("有毒な胞子を放つ種類には Spore を指定してください。");
            definitions.Add(new(id, name, type, biomes.ToArray(), min, max, e.Number("days", 1, 120), e.Number("yield", 1, 10),
                effect, e.Number("power", 1, 12), touch, spores, detox, true, spread, e.Number("vigor", 1, 10), range));
        }
        foreach (var (id, type) in new[] { ("wheat", "作物"), ("healleaf", "薬草"), ("puffcap", "キノコ") })
            if (!definitions.Any(p => p.Id == id && p.Type == type && p.Biomes.Contains(Biome.Grass) && p.MinTemp <= 18 &&
                p.MaxTemp >= 18 && p.Touch == 0 && p.Spores == 0 && p.Effect == (id == "healleaf" ? Essence.Heal : Essence.Food)))
                throw root.Error($"初期の草原で安全に採れる{type}「{id}」が必要です。");
        founders.Clear();
        founders.AddRange(definitions);
        wildCount = count;
    }

    // Keep the name pool independent of the other generators and of system locale.
    static readonly string[] roots =
    [
        "薄明", "黄昏", "落星", "緋", "琥珀", "蒼", "月影", "竜骨", "胡蝶", "霧", "迷い", "夜明け", "金糸",
        "霞", "漆黒", "紅玉", "真珠", "霜", "風鳴り", "鈴", "小鬼", "翡翠", "雪灯り", "銀", "雨音", "夜露",
        "山猫", "鬼灯", "白夜", "白羽", "蛇", "春待ち", "狐火", "針", "青磁", "水鏡", "蛍", "常闇", "砂", "花嫁"
    ];
    static readonly string[][] endings =
    [
        ["豆", "麦", "茄子", "瓜", "菜", "芋", "黍", "蓮根", "葡萄", "葱", "蕪", "米"],
        ["草", "百合", "香", "苔", "菊", "蘭", "桔梗", "薄荷", "葉", "薊", "蔓", "葛"],
        ["茸", "ヒラタケ", "ヒトヨタケ", "シメジ", "ツチグリ", "サルノコシカケ", "カラカサタケ", "ホコリタケ", "キクラゲ", "イグチ", "タマゴタケ", "アミガサタケ"]
    ];

    // Matching the native climate keeps rare mountain and volcanic strains
    // obtainable. Hot specialists cannot appear in a mild lowland.
    static (int Min, int Max) Climate(Biome biome)
    {
        var def = BiomeData.Of(biome);
        return (def.PlantMin, def.PlantMax);
    }

    static (Spread Mode, int Vigor, int Range) Strategy(Random random, int type, Biome home, bool toxicSpores)
    {
        // Riverbanks favour drifting stems, fungi favour spores. Underground
        // spread wins close competition but cannot leap over an empty strip.
        var mode = random.Next(100) switch
        {
            _ when toxicSpores => Spread.Spore,
            < 60 when type == 2 => Spread.Spore,
            < 14 when home == Biome.Grass || BiomeData.Of(home).Wet => Spread.Water,
            < 27 => Spread.Runner,
            < 50 => Spread.Wind,
            < 67 => Spread.Animal,
            < 83 => Spread.Burst,
            _ => type == 2 ? Spread.Runner : Spread.Seed
        };
        var (vigor, distance) = mode switch
        {
            Spread.Runner => (random.Next(7, 11), 1),
            Spread.Wind => (random.Next(1, 5), random.Next(8, 25)),
            Spread.Spore => (random.Next(3, 8), random.Next(3, 9)),
            Spread.Animal => (random.Next(2, 6), random.Next(5, 14)),
            Spread.Water => (random.Next(4, 9), random.Next(5, 10)),
            Spread.Burst => (random.Next(3, 7), random.Next(3, 6)),
            _ => (random.Next(2, 6), random.Next(1, 3))
        };
        return (mode, vigor, distance);
    }

    public static void Generate(Game g)
    {
        var rng = new Random(unchecked(g.Seed * 28537 + 4129));
        var ecology = new Random(unchecked(g.Seed * 6481 + 2063));
        g.Plants.Clear();
        g.Plants.AddRange(founders.Select(p => p with { Biomes = [.. p.Biomes] }));
        var names = founders.Select(f => f.Name).ToHashSet();

        var biomes = BiomeData.All.Select(row => row.Key).Where(b => b != Biome.Ocean).ToArray();
        rng.Shuffle(biomes);
        bool Preferred(Essence id) => SharedEffects.Of(id).Pool == 100 || SharedEffects.Admitted(id, rng.Next(100));
        // Shuffled decks avoid exhausting the name pool or retrying forever.
        var decks = endings.Select(suffixes =>
        {
            var deck = roots.SelectMany(root => suffixes.Select(s => root + s)).ToArray();
            rng.Shuffle(deck);
            return new Queue<string>(deck);
        }).ToArray();
        for (int index = 0; index < wildCount; index++)
        {
            int type = index % types.Length;
            string proposed = decks[type].Dequeue();
            string name = proposed;
            for (int n = 2; !names.Add(name); n++) name = $"{proposed}〈{n}〉";
            var home = biomes[(index / 3 + type * 3) % biomes.Length];
            var (min, max) = Climate(home);
            var effect = type switch
            {
                0 when rng.Next(3) != 0 && Preferred(Essence.Food) => Essence.Food,
                1 when rng.Next(3) == 0 => SharedEffects.Draw(rng, SharedEffects.Pool.Take((int)Essence.Food)) ?? SharedEffects.Pick(rng, SharedEffects.RawPlants),
                2 when rng.Next(3) == 0 && Preferred(Essence.Poison) => Essence.Poison,
                _ => SharedEffects.Pick(rng, SharedEffects.RawPlants)
            };
            bool detox = effect == Essence.Poison && rng.Next(3) < (type == 2 ? 2 : 1);
            int touch = rng.Next(100) < (type == 0 ? 4 : 16) ? rng.Next(2, 9) : 0;
            int spores = type == 2 && rng.Next(8) == 0 ? rng.Next(22, 37) : 0;
            var spread = Strategy(ecology, type, home, spores > 0);
            g.Plants.Add(new("wild-" + index, name, types[type], [home], min + rng.Next(6), max - rng.Next(6),
                rng.Next(1, 7), rng.Next(1, 4), effect, rng.Next(2, 13), touch, spores, detox, false,
                spread.Mode, spread.Vigor, spread.Range));
        }
        Exposure.Assign(g);
    }

    public static string Habit(Plant plant)
    {
        string method = plant.Spread switch
        {
            Spread.Seed => "落ち種",
            Spread.Runner => plant.Type == "キノコ" ? "菌糸で侵食" : "地下茎で侵食",
            Spread.Wind => plant.Type == "キノコ" ? "風に舞う胞子" : "綿毛",
            Spread.Spore => "胞子",
            Spread.Animal => "動物が運ぶ",
            Spread.Water => "水流",
            Spread.Burst => plant.Type == "キノコ" ? "弾ける傘" : "弾けるさや",
            _ => throw new ArgumentOutOfRangeException()
        };
        return $"{method}    拡散 {plant.Range} 歩    競争力 {plant.Vigor}/10";
    }

    public static string Describe(Plant plant)
    {
        string range = string.Join("・", plant.Biomes.Select(b => BiomeData.Of(b).Name));
        string text = $"{plant.Type}    {(plant.Fixed ? "固定種" : "世界固有種")}\n自生地    {range}\n" +
            $"適温    {plant.MinTemp} ～ {plant.MaxTemp} ℃\n成熟    {plant.Days} 日    収穫  {plant.Yield} 個\n" +
            $"{Habit(plant)}\n食べたとき    {Amount(plant.Effect, plant.Power)}";
        if (plant.Detox) text += "\n加熱で無毒になる。";
        else if (plant.Effect == Essence.Poison) text += "\n加熱しても毒が半分残る。";
        if (plant.Reactions.Any(r => r is { Method: Delivery.分泌液, When: Trigger.体内 }))
            text += "\n生食時は分泌液も体内に入る。";
        return text + Exposure.Describe(plant);
    }

    public static Item Seed(Game g, Plant plant, bool preview = false)
    {
        string name = plant.Name + (plant.Type == "キノコ" ? "の種菌" : "の種");
        return new()
        {
            Id = preview ? 0 : g.Id(),
            BaseId = "seed-" + plant.Id,
            PlantId = plant.Id,
            Kind = Kind.Seed,
            Name = name,
            Appearance = name,
            Identified = true,
            MaterialId = "grain",
            Material = MaterialDefinitions.All["grain"].Name,
            Weight = 15,
            Price = 1 + plant.Days / 2 + plant.Power / 4,
            Power = 1,
            Effect = Describe(plant)
        };
    }

    public static Item Harvest(Game g, Plant plant, bool preview = false)
    {
        // Crops, medicinal leaves and mushrooms can all replace a vegetable
        // in existing dishes. Eating and brewing use the exact same species.
        var values = new int[Stats.All.Length];
        int satiety = plant.Type switch
        {
            "作物" => 22,
            "キノコ" => 13,
            _ => 7
        };
        var stat = plant.Effect switch
        {
            Essence.Heal or Essence.Ward => Stat.耐久,
            Essence.Mana or Essence.Mutation or Essence.Light => Stat.魔力,
            Essence.Antidote or Essence.Poison => Stat.知力,
            Essence.Paralysis or Essence.Shock => Stat.器用,
            Essence.Sleep or Essence.Frost => Stat.魅力,
            _ => Stat.筋力
        };
        values[(int)stat] = plant.Power + 3;
        if (plant.Effect == Essence.Food) satiety += plant.Power;
        int toxin = plant.Effect == Essence.Poison ? plant.Power : 0;
        PlantDose[]? doses = plant.Effect is Essence.Poison or Essence.Food ? null :
            [new(plant.Effect, plant.Power, SharedEffects.Seed(g, "food:" + plant.Id))];
        return new()
        {
            Id = preview ? 0 : g.Id(),
            BaseId = "plant-" + plant.Id,
            PlantId = plant.Id,
            Kind = Kind.Food,
            Name = plant.Name,
            Appearance = plant.Name,
            Identified = true,
            MaterialId = "raw",
            Material = MaterialDefinitions.All["raw"].Name,
            Weight = plant.Type == "作物" ? 200 : 60,
            Price = 2 + plant.Power / 3,
            Power = satiety,
            Serving = new("野菜", plant.Name, true, false, toxin, values, doses, plant.Detox)
        };
    }
}
