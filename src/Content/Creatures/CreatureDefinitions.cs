using System.Globalization;
using System.Xml.Linq;

namespace Resanagia;

internal enum SexRule { ランダム, 男性, 女性, 不明 }

internal sealed record CreatureDefinition(string Name, char Glyph, BodyDefinition Body, int Hp, int Attack,
    int Defense, Role Role, int Color)
{
    public int[] InitialStats = [], NpcStats = [], StatOffsets = [];
    public string? EcologyId;
    public bool Juvenile, PureOnly;
    public EcologyRule? Ecology;
    public int? HalfChance;
    public Dictionary<string,int> SpawnHalf = [];
    public int BaseLevel = 1, HistorySpells, HistoryArts;
    public Dictionary<string, int> Proficiencies = [];
    public AttackMethod[]? Moves;
    public string[] Abilities = [];
    public string[] Passives = [];
    public string Lineage = Name;
    public int Tier = 1;
    public SexRule SexRule;
    public Sex? FixedSex => SexRule switch
    {
        SexRule.男性 => Sex.Male,
        SexRule.女性 => Sex.Female,
        SexRule.不明 => Sex.Unknown,
        _ => null
    };
    public int MaxHp = Hp, MaxAttack = Attack, Mp = 20, MinTemp = -100, MaxTemp = 150;
    public bool Territorial, Flies, ColdBlooded, Archer;
    // A missing cycle on a procedurally built beast or giant is rolled per individual.
    public ActivityCycle? Cycle;
    public string ArrowAttack = "";
    public string Attacks = Body.Attacks;
    public bool HasVitality = true;
    public Intellect Wits;
    public Diet Diet;
    public string Title = Name, Description = "", Skill = "", Resist = "";
    public bool Boss, Named;
    public string BossName = "";
    public Dictionary<string, int> Affinities = [];

    public void Apply(Actor a, int? vital = null)
    {
        a.Species = Name;
        a.RaceId = Lineage;
        a.AttackSet = Attacks;
        a.NaturalAttacks = null;
        a.Passives = new(Passives);
        if (FixedSex is { } sex) a.Sex = sex;
        a.Wits = Wits;
        a.HasVitality = HasVitality;
        a.VitalLoss = 0;
        a.Unconscious = false;
        a.Glyph = a.Role == Role.Player ? '@' : Glyph;
        Body.Build(a, vital ?? Hp, Flies);
        a.Mp = a.MaxMp = Mp;
        if (InitialStats.Length != 0) Stats.Initialize(a, InitialStats);
        a.Attack = Attack;
        a.Defense = Defense;
        a.MinTemp = MinTemp;
        a.MaxTemp = MaxTemp;
        a.Diet = Diet;
        a.Territorial = Territorial;
        if (Cycle is { } cycle) a.Cycle = cycle;
        a.Flies = Flies;
        a.ColdBlooded = ColdBlooded;
        a.Resist = Resist;
        a.Innate = new(Affinities);
        a.Wounds.Clear();
        if (Skill.Length > 0) a.Skills.Add(Skill);
        a.Skills.AddRange(Abilities);
    }
}

internal static class CreatureDefinitions
{
    internal sealed record People(CreatureDefinition Type, int Weight, int GoldBonus, bool LongEars, string Gift);
    internal sealed record Job(int Attack, int MaxAttack, int Defense, int[] Colors,
        int BaseLevel, int[] Stats, Dictionary<string, int> Proficiencies, int HistorySpells, int HistoryArts, Dictionary<string,int> SpawnHalf, int? HalfChance, bool PureOnly);
    internal sealed record Limb(string Name, int Bonus, string Method, bool Wings = false);
    internal sealed record Mutation(int MinPercent, int MaxPercent, int MinSkills, int MaxSkills,
        string[] Forms, string[] Hides, string[] Wards, string[] Skills, int NoVitalityChance, int NoVitalityFormChance,
        string[] FormMethods);

    public static People[] Playable { get; internal set; } = [];
    public static People[] TownRaces { get; private set; } = [];
    internal static IEnumerable<CreatureDefinition> All => TownRaces.Select(p => p.Type)
        .Concat(Monsters).Concat(Wildlife.SelectMany(row => row)).Concat(Special.Values).Distinct();
    public static People[] Residents { get; private set; } = [];
    public static Dictionary<Role, Job> Jobs { get; private set; } = [];
    public static CreatureDefinition[][] Wildlife { get; private set; } = [];
    public static CreatureDefinition[] Monsters { get; private set; } = [];
    public static CreatureDefinition[][] Tiers { get; private set; } = [];
    static Dictionary<string, CreatureDefinition> entries = [];
    internal static CreatureDefinition? Find(string name) => entries.GetValueOrDefault(name);
    internal static string RaceOf(string name) => Find(name)?.Lineage ?? name;
    public static CreatureDefinition[] Enemies { get; private set; } = [];
    public static Dictionary<Role, CreatureDefinition> Special { get; private set; } = [];
    public static Limb[] Front { get; private set; } = [];
    public static Limb[] Rear { get; private set; } = [];
    public static Mutation Mutations { get; private set; } = null!;

    static string[] Words(XElement e, string name)
    {
        var words = e.Required(name).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        if (words.Distinct().Count() != words.Length) throw e.Error($"{name} の候補が重複しています。");
        return words;
    }

    static int[] ReadStats(XElement e)
    {
        if (e.Attribute("stats") == null) return [];
        var values = e.Required("stats").Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        if (values.Length != Stats.All.Length) throw e.Error("stats は六大能力を空白区切りで指定してください。");
        return values.Select(s => int.TryParse(s, out int n) && n is >= 1 and <= 99
            ? n : throw e.Error("stats の各能力は 1 ～ 99 を指定してください。")).ToArray();
    }

    // Skill definitions depend on the playable races, which are loaded after creatures.
    static readonly List<(XElement Source, Dictionary<string, int> Ranks)> pending = [];
    static Dictionary<string, int> ReadSkills(XElement e)
    {
        Dictionary<string, int> ranks = [];
        if (e.Attribute("proficiencies") != null) pending.Add((e, ranks));
        return ranks;
    }

    internal static void ResolveSkills()
    {
        var skills = SkillDefinitions.All.ToLookup(s => s.Id);
        foreach (var (e, ranks) in pending)
            foreach (var value in Words(e, "proficiencies"))
            {
                int colon = value.LastIndexOf(':');
                if (colon < 1 || !int.TryParse(value.AsSpan(colon + 1), out int level) || level is < 1 or > 99)
                    throw e.Error($"技能「{value}」は ID:初期値（1 ～ 99）で指定してください。");
                string key = value[..colon];
                if (!SkillDefinitions.Has(key) && skills[key].Count() == 1) key = skills[key].Single().Key;
                if (!SkillDefinitions.Has(key) || !ranks.TryAdd(key, level))
                    throw e.Error($"技能「{value}」は未定義か重複しています。同名の技能は種別:ID:初期値で指定してください。");
            }
        pending.Clear();
    }

    static int Color(XElement e, string rgb) =>
        rgb.Length == 6 && int.TryParse(rgb, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out int n)
            ? n : throw e.Error($"色 {rgb} は 6 桁の 16 進数にしてください。");

    static string VerifySkill(XElement e, string skill) => skill switch
    {
        "吸血" or "治癒の歌" or "地響き" => skill,
        _ when EnemySkills.Custom(skill) || SharedEffects.Skill(skill, out _) => skill,
        _ when ElementData.Attacks.ContainsKey(skill) => skill,
        _ => throw e.Error($"未定義の技「{skill}」です。")
    };

    static string VerifyResist(XElement e, string value) => value switch
    {
        "氷雪" => "氷結",
        _ when ElementData.Names.Contains(value) => value,
        _ => throw e.Error($"未定義の耐性「{value}」です。")
    };

    static Mutation ReadMutation(XElement e)
    {
        e.Only("minPercent", "maxPercent", "minSkills", "maxSkills", "forms", "hides", "wards", "skills", "noVitalityChance", "noVitalityFormChance", "formMethods");
        var forms = Words(e, "forms");
        var methods = e.Attribute("formMethods") == null ? [] :
            e.Required("formMethods").Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        if (methods.Length > 0 && methods.Length != forms.Length)
            throw e.Error("formMethods の技は forms と同じ順で一つずつ指定してください。");
        foreach (string id in methods) AttackMethods.CheckMethod(e, id);
        var skills = Words(e, "skills").Select(s => VerifySkill(e, s)).Where(SharedEffects.SkillAllowed).Distinct().ToArray();
        if (skills.Length == 0) throw e.Error("sources 適用後の生物技能候補がありません。");
        var wards = Words(e, "wards").Select(s => VerifyResist(e, s)).ToArray();
        int min = e.Number("minPercent", 1, 500), minSkills = e.Number("minSkills", 1, skills.Length);
        return new(min, e.Number("maxPercent", min, 500), minSkills, e.Number("maxSkills", minSkills, skills.Length),
            forms, Words(e, "hides"), wards, skills,
            e.Number("noVitalityChance", 0, 100), e.Number("noVitalityFormChance", 0, 100), methods);
    }

    static Dictionary<string, BodyDefinition> LoadBodies(XElement root)
    {
        root.Only();
        Dictionary<string, BodyDefinition> bodies = [];
        List<Limb> front = [], rear = [];
        foreach (var e in root.Elements())
        {
            if (e.Name == "Body")
            {
                var id = e.Required("id");
                if (!bodies.TryAdd(id, BodyDefinition.Read(e))) throw e.Error($"体型 {id} が重複しています。");
            }
            else if (e.Name == "Front" && !e.HasElements)
            {
                e.Only("name", "attack", "wings", "method");
                bool wings = e.Flag("wings");
                front.Add(new(e.Required("name"), e.Number("attack", 0, 99), AttackMethods.LimbMethod(e, wings), wings));
            }
            else if (e.Name == "Rear" && !e.HasElements)
            {
                e.Only("name", "defense", "method");
                rear.Add(new(e.Required("name"), e.Number("defense", 0, 99), AttackMethods.LimbMethod(e)));
            }
            else throw e.Error("Body、Front、Rear のいずれかを指定してください。");
        }
        if (front.Count == 0 || rear.Count == 0) throw root.Error("固有個体の前肢・後肢が必要です。");
        Front = front.ToArray();
        Rear = rear.ToArray();
        return bodies;
    }

    public static void Load()
    {
        pending.Clear();
        PartRules.Load();
        var bodies = LoadBodies(XmlData.Root("Bodies.xml", "Bodies"));
        var root = XmlData.Root("Creatures.xml", "Creatures");
        root.Only();
        HashSet<(Role, string)> names = [];
        CreatureDefinition Read(XElement e, Role role, int color = 0)
        {
            string[] extra = role switch
            {
                Role.Player => ["diet", "weight", "goldBonus", "longEars", "gift"],
                Role.Animal => ["diet", "territorial", "title", "boss", "bossName"],
                Role.Monster => ["color", "skill", "resist", "tier", "archer", "arrowAttack", "title", "boss", "bossName"],
                Role.Boss => ["color", "skill", "resist", "title", "description"],
                _ => ["color", "role", "maxHp", "maxAttack", "named", "title"]
            };
            e.Only(["name", "glyph", "body", "hp", "attack", "defense", "mp", "minTemp", "maxTemp", "flies", "affinity", "vitality", "wits", "sex", "cycle", "passives", "stats", "coldBlooded", "attacks", "baseLevel", "proficiencies", "historySpells", "historyArts",
                "lineage", "statOffsets", "halfChance", "spawnHalf", "ecology", "juvenile", "pureOnly", .. extra]);
            string name = e.Required("name"), id = e.Required("body");
            if (!names.Add((role, name))) throw e.Error($"{role} の種族「{name}」が重複しています。");
            if (!bodies.TryGetValue(id, out var body)) throw e.Error($"未定義の体型「{id}」です。");
            if (e.Attribute("color") != null) color = Color(e, e.Required("color"));
            else if (role is not (Role.Player or Role.Animal)) throw e.Error("color を指定してください。");
            var type = new CreatureDefinition(name, e.Glyph(), body, e.Number("hp", 1, 999),
                e.Number("attack", 0, 999), e.Number("defense", 0, 999), role, color)
            {
                EcologyId = e.Attribute("ecology") == null ? null : e.Required("ecology"),
                Juvenile = e.Flag("juvenile"),
                PureOnly = e.Flag("pureOnly"),
                SpawnHalf = Family.ReadHybrids(e),
                HalfChance = Family.Chance(e),
                StatOffsets = Family.Offsets(e),
                BaseLevel = e.IntOr("baseLevel", 1, 1, 200),
                Proficiencies = ReadSkills(e),
                HistorySpells = e.IntOr("historySpells", 0, 0, 100),
                HistoryArts = e.IntOr("historyArts", 0, 0, 100),
                Wits = e.Attribute("wits") != null ? e.Choice<Intellect>("wits") :
                    role == Role.Animal ? Intellect.無し : Intellect.人間並み,
                HasVitality = e.Attribute("vitality") == null || e.Flag("vitality"),
                Attacks = AttackMethods.SetId(e, body.Attacks),
                Flies = e.Flag("flies"),
                ColdBlooded = e.Flag("coldBlooded"),
                Archer = e.Flag("archer"),
                Named = e.Flag("named"),
                Boss = e.Flag("boss"),
                Cycle = e.Attribute("cycle") != null ? e.Choice<ActivityCycle>("cycle") : role switch
                {
                    Role.Beast or Role.Giant => null,
                    Role.Demon => ActivityCycle.Tireless,
                    _ => ActivityCycle.Diurnal
                },
                Territorial = e.Flag("territorial")
            };
            if (role == Role.Demon && type.Cycle != ActivityCycle.Tireless)
                throw e.Error("悪魔の cycle は Tireless 固定です。", "cycle");
            if (type.Archer && !body.Armed) throw e.Error("archer には武器を持てる体型が必要です。");
            if (e.Attribute("arrowAttack") != null)
            {
                type.ArrowAttack = e.Required("arrowAttack");
                if (!type.Archer || !ElementData.Attacks.ContainsKey(type.ArrowAttack) &&
                    !SharedEffects.Skill(type.ArrowAttack, out _))
                    throw e.Error("arrowAttack には archer と矢に塗布できる技が必要です。");
            }
            if (e.Attribute("sex") != null) type.SexRule = e.Choice<SexRule>("sex");
            if (e.Attribute("passives") != null) type.Passives = Passives.Read(e);
            if (e.Attribute("tier") != null) type.Tier = e.Number("tier", 1, 5);
            if (e.Attribute("lineage") != null) type.Lineage = e.Required("lineage");
            if (type.StatOffsets.Length > 0 && e.Attribute("stats") != null)
                throw e.Error("stats と statOffsets は併記できません。");
            if (role == Role.Player) type.NpcStats = ReadStats(e);
            else type.InitialStats = ReadStats(e);
            if (e.Attribute("mp") != null) type.Mp = e.Number("mp", 0, 999);
            if (e.Attribute("minTemp") != null) type.MinTemp = e.Number("minTemp", -200, 200);
            if (e.Attribute("maxTemp") != null) type.MaxTemp = e.Number("maxTemp", -200, 200);
            if (type.MinTemp > type.MaxTemp) throw e.Error("適温の下限が上限を超えています。");
            if (role is Role.Player or Role.Animal) type.Diet = e.Choice<Diet>("diet");
            if (role == Role.Animal && type.Diet is not (Diet.Herbivore or Diet.Carnivore))
                throw e.Error("動物の diet は Herbivore または Carnivore にしてください。");
            if (e.Attribute("skill") != null) type.Skill = VerifySkill(e, e.Required("skill"));
            List<AttackMethod> moves = [];
            List<string> abilities = [];
            foreach (var child in e.Elements())
            {
                if (child.HasElements) throw child.Error("子要素は指定できません。");
                if (child.Name == "Attack")
                {
                    var move = AttackMethods.ReadAttack(child);
                    if (moves.Any(m => m.Id == move.Id && m.RequiredPart == move.RequiredPart))
                        throw child.Error($"攻撃手段「{move.Id}」の部位が重複しています。");
                    moves.Add(move);
                }
                else if (child.Name == "Ability")
                {
                    child.Only("id");
                    string skill = VerifySkill(child, child.Required("id"));
                    if (skill == type.Skill || abilities.Contains(skill)) throw child.Error($"技「{skill}」が重複しています。");
                    abilities.Add(skill);
                }
                else throw child.Error("Attack または Ability を指定してください。");
            }
            if (moves.Count != 0) type.Moves = moves.ToArray();
            type.Abilities = abilities.ToArray();
            if (e.Attribute("resist") != null)
            {
                type.Resist = e.Required("resist");
                type.Affinities[VerifyResist(e, type.Resist)] = 13;
            }
            if (e.Attribute("affinity") != null)
                foreach (string value in Words(e, "affinity"))
                {
                    string[] fields = value.Split(':');
                    if (fields.Length != 2 || !int.TryParse(fields[1], out int rank) || rank is < -20 or > 20 ||
                        !type.Affinities.TryAdd(VerifyResist(e, fields[0]), rank))
                        throw e.Error($"耐性「{value}」は属性:段階（-20 ～ +20）で一度だけ指定してください。");
                }
            if (role == Role.Boss || e.Attribute("title") != null) type.Title = e.Required("title");
            if (type.Named && e.Attribute("title") != null)
                throw e.Error("固有名は title と named のどちらかで指定してください。");
            if (e.Attribute("bossName") != null)
            {
                if (!type.Boss) throw e.Error("bossName には boss=\"true\" が必要です。");
                type.BossName = e.Required("bossName");
                if (type.BossName == type.Title || type.BossName == name)
                    throw e.Error("bossName は通常個体と異なる固有名にしてください。");
            }
            if (role == Role.Boss) type.Description = e.Required("description");
            if (role is Role.Beast or Role.Demon or Role.Giant)
            {
                type.MaxHp = e.Number("maxHp", type.Hp, 999);
                type.MaxAttack = e.Number("maxAttack", type.Attack, 999);
            }
            return type;
        }

        List<People> people = [];
        List<CreatureDefinition> monsters = [];
        Dictionary<Role, CreatureDefinition> special = [];
        Dictionary<Role, Job> jobs = [];
        Role[] townsfolk = [Role.Resident, Role.Merchant, Role.Recruit, Role.Captive, Role.Guard];
        CreatureDefinition[][] wildlife = new CreatureDefinition[BiomeData.All.Length][];
        Mutation? mutation = null;
        foreach (var e in root.Elements())
        {
            if ((e.Name == "Job" || e.Name == "Mutation") && e.HasElements) throw e.Error("子要素は指定できません。");
            switch (e.Name.ToString())
            {
                case "People":
                    people.Add(new(Read(e, Role.Player), e.Number("weight", 1, 100),
                        e.Number("goldBonus", 0, 9999), e.Flag("longEars"), e.Required("gift")));
                    break;
                case "Job":
                    e.Only("role", "attack", "maxAttack", "defense", "colors", "baseLevel", "stats",
                        "proficiencies", "historySpells", "historyArts", "spawnHalf", "halfChance", "pureOnly");
                    var role = e.Choice<Role>("role");
                    int attack = e.Number("attack", 0, 999);
                    if (!townsfolk.Contains(role) || !jobs.TryAdd(role, new(attack, e.Number("maxAttack", attack, 999),
                        e.Number("defense", 0, 999), Words(e, "colors").Select(rgb => Color(e, rgb)).ToArray(),
                        e.IntOr("baseLevel", 1, 1, 200), ReadStats(e), ReadSkills(e),
                        e.IntOr("historySpells", 0, 0, 100), e.IntOr("historyArts", 0, 0, 100), Family.ReadHybrids(e), Family.Chance(e), e.Flag("pureOnly"))))
                        throw e.Error($"不正または重複した職業 {role} です。");
                    break;
                case "Wildlife":
                    e.Only("biome", "color");
                    int biome = (int)BiomeData.Parse(e.Required("biome")), color = Color(e, e.Required("color"));
                    if (wildlife[biome] != null || !e.HasElements) throw e.Error("同じ生息域の重複、または動物がいません。");
                    wildlife[biome] = e.Elements().Select(animal => animal.Name == "Animal"
                        ? Read(animal, Role.Animal, color) : throw animal.Error("Animal を指定してください。")).ToArray();
                    break;
                case "Monster":
                    monsters.Add(Read(e, Role.Monster));
                    break;
                case "Unique":
                case "Boss":
                    Role kind = e.Name == "Boss" ? Role.Boss : e.Choice<Role>("role");
                    if (e.Name == "Unique" && kind is not (Role.Beast or Role.Demon or Role.Giant) ||
                        !special.TryAdd(kind, Read(e, kind))) throw e.Error($"不正または重複した固有種 {kind} です。");
                    break;
                case "Mutation":
                    if (mutation != null) throw e.Error("Mutation が重複しています。");
                    mutation = ReadMutation(e);
                    break;
                default: throw e.Error("未定義の生物要素です。");
            }
        }
        if (people.Count < 2 || jobs.Count != townsfolk.Length) throw root.Error("選択できる種族が二つ以上と住民の各職業が必要です。");
        foreach (var def in BiomeData.All)
            if (def.Wildlife != null && wildlife[(int)def.Key] == null)
                wildlife[(int)def.Key] = wildlife[(int)BiomeData.Parse(def.Wildlife)] ??
                    throw root.Error($"動物相の参照先 {def.Wildlife} に Wildlife が必要です。");
        if (wildlife.Any(row => row == null)) throw root.Error("すべての生息域に Wildlife を定義してください。");
        if (monsters.Count == 0 || special.Count != 4 || mutation == null)
            throw root.Error("通常敵・幻獣・悪魔・巨人・竜の主と Mutation が必要です。");
        TownRaces = Playable = people.ToArray();
        Residents = people.SelectMany(r => Enumerable.Repeat(r, r.Weight)).ToArray();
        Jobs = jobs;
        Wildlife = wildlife;
        Monsters = monsters.ToArray();
        var fixedNames = new HashSet<string> { special[Role.Boss].Title };
        foreach (var def in monsters.Concat(wildlife.SelectMany(row => row)).Distinct())
            if (def.BossName.Length > 0 && !fixedNames.Add(def.BossName))
                throw root.Error($"ボスの固有名「{def.BossName}」が重複しています。");
        Enemies = [.. monsters, .. special.Values.Where(t => t.Role != Role.Boss)];
        // Every entry remains eligible in its own tier. Custom, smaller catalogs
        // borrow the closest non-empty tier for any gap.
        Tiers = Enumerable.Range(1, 5).Select(t =>
        {
            int gap = Monsters.Min(m => Math.Abs(m.Tier - t));
            return Monsters.Where(m => Math.Abs(m.Tier - t) == gap).ToArray();
        }).ToArray();
        entries = people.Select(p => p.Type).Concat(Monsters).Concat(wildlife.SelectMany(row => row))
            .Concat(special.Values).DistinctBy(c => c.Name).ToDictionary(c => c.Name);
        Special = special;
        Mutations = mutation;
    }
}
