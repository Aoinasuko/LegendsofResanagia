using System.Globalization;
using System.Xml.Linq;

namespace Resanagia;

public enum BodySlot
{
    Head, Core, LeftArm, RightArm, LeftLeg, RightLeg,
    Brain, LeftEye, RightEye, LeftEar, RightEar, Neck,
    Heart, Liver, LeftKidney, RightKidney, LeftLung, RightLung, Stomach, Gut,
    LeftHand, RightHand, LeftFoot, RightFoot, LeftWing, RightWing,
    Spine, Tail, LeftSensor, RightSensor, Shell, Gland, Pump, Filter
}

public partial class Actor
{
    // Indices refer to this individual's HP array. Surface parts have no parent.
    public int[]? PartParents, PartChances;
}

internal sealed record BodyDefinition(string[] Names, int[] Percent, bool Armed, BodySlot[] Slots, bool OptionalWings,
    int[] Parents, int[] Chances)
{
    // The first six regions anchor armor coverage and the old injury actions.
    // Additional parts have independent HP. Only the final wing pair can be optional.
    public static BodyDefinition Read(XElement body)
    {
        body.Only("id", "armed", "optionalWings");
        var parts = new Dictionary<BodySlot, XElement>();
        foreach (var part in body.Elements())
        {
            if (part.Name != "Part" || part.HasElements) throw part.Error("Part を指定してください。");
            part.Only("slot", "name", "percent", "inside", "chance");
            var slot = part.Choice<BodySlot>("slot");
            if (!parts.TryAdd(slot, part))
                throw part.Error($"部位 {slot} が重複しています。");
        }
        bool optional = body.Flag("optionalWings");
        bool wings = parts.ContainsKey(BodySlot.LeftWing);
        if (wings != parts.ContainsKey(BodySlot.RightWing) || optional && !wings)
            throw body.Error("翼は左右一組で指定してください。");
        BodySlot[] anchors = [BodySlot.Head, BodySlot.Core, BodySlot.LeftArm, BodySlot.RightArm, BodySlot.LeftLeg, BodySlot.RightLeg];
        if (!parts.ContainsKey(BodySlot.LeftArm) && wings && !optional)
        {
            anchors[2] = BodySlot.LeftWing;
            anchors[3] = BodySlot.RightWing;
        }
        if (!anchors.All(parts.ContainsKey)) throw body.Error("頭・胴・前肢または翼・後肢の定義が必要です。");
        var slots = anchors.Concat(parts.Keys.Except(anchors).OrderBy(slot => slot is BodySlot.LeftWing or BodySlot.RightWing)).ToArray();
        // Resolve after sorting so forward references use the same indices as Body.Build.
        var parents = new int[slots.Length];
        var chances = new int[slots.Length];
        Array.Fill(parents, -1);
        for (int i = 0; i < slots.Length; i++)
        {
            var part = parts[slots[i]];
            if (part.Attribute("inside") == null)
            {
                if (part.Attribute("chance") != null) throw part.Error("chance は inside と一緒に指定してください。");
                continue;
            }
            if (i < anchors.Length) throw part.Error($"基本部位 {slots[i]} は外層に置いてください。");
            var outer = part.Choice<BodySlot>("inside");
            if (!parts.TryGetValue(outer, out var surface)) throw part.Error($"外側の部位 {outer} がありません。");
            if (surface.Attribute("inside") != null) throw part.Error("inside は外層の部位だけを指定できます。");
            if (optional && outer is BodySlot.LeftWing or BodySlot.RightWing)
                throw part.Error("飛行種だけが持つ翼は inside に指定できません。");
            parents[i] = Array.IndexOf(slots, outer);
            chances[i] = part.Number("chance", 1, 100);
        }
        return new(slots.Select(s => parts[s].Required("name")).ToArray(), slots.Select(s => parts[s].Number("percent", 1, 500)).ToArray(),
            body.Flag("armed"), slots, optional, parents, chances);
    }

    public void Build(Actor a, int hp, bool flies)
    {
        int n = Slots.Length - (OptionalWings && !flies ? 2 : 0);
        a.Anatomy = Names[..n];
        a.Parts = Slots[..n];
        a.PartParents = Parents[..n];
        a.PartChances = Chances[..n];
        a.BrainSlot = Array.IndexOf(a.Parts, BodySlot.Brain);
        a.NeckSlot = Array.IndexOf(a.Parts, BodySlot.Neck);
        a.Hp = new int[n];
        a.MaxHp = new int[n];
        a.HpAdjustments = null;
        a.Prostheses = 0;
        a.OrganSource = null;
        a.MindLimb = 0;
        for (int i = 0; i < n; i++) a.Hp[i] = a.MaxHp[i] = Math.Max(1, hp * Percent[i] / 100);
    }
}

internal enum SexRule { ランダム, 男性, 女性, 不明 }

internal sealed record CreatureDefinition(string Name, char Glyph, BodyDefinition Body, int Hp, int Attack,
    int Defense, Role Role, int Color)
{
    public int[] InitialStats = [];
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
    public bool Territorial, Nocturnal, Flies, ColdBlooded;
    public bool HasVitality = true;
    public Intellect Wits;
    public Diet Diet;
    public string Title = Name, Description = "", Skill = "", Resist = "";
    public Dictionary<string, int> Affinities = [];

    public void Apply(Actor a, int? vital = null)
    {
        a.Species = Name;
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
        a.Nocturnal = Nocturnal;
        a.Flies = Flies;
        a.ColdBlooded = ColdBlooded;
        a.Resist = Resist;
        a.Innate = new(Affinities);
        a.Wounds.Clear();
        if (Skill.Length > 0) a.Skills.Add(Skill);
    }
}

internal static class CreatureDefinitions
{
    internal sealed record People(CreatureDefinition Type, int Weight, int GoldBonus, bool LongEars, string Gift);
    internal sealed record Job(int Attack, int MaxAttack, int Defense, int[] Colors);
    internal sealed record Limb(string Name, int Bonus, bool Wings = false);
    internal sealed record Mutation(int MinPercent, int MaxPercent, int MinSkills, int MaxSkills,
        string[] Forms, string[] Hides, string[] Wards, string[] Skills, int NoVitalityChance, int NoVitalityFormChance);

    public static People[] Playable { get; private set; } = [];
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

    static int Color(XElement e, string rgb) =>
        rgb.Length == 6 && int.TryParse(rgb, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out int n)
            ? n : throw e.Error($"色 {rgb} は 6 桁の 16 進数にしてください。");

    static string VerifySkill(XElement e, string skill) => skill switch
    {
        "吸血" or "治癒の歌" or "地響き" or "不死のブレス" => skill,
        _ when SharedEffects.Skill(skill, out _) => skill,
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
        e.Only("minPercent", "maxPercent", "minSkills", "maxSkills", "forms", "hides", "wards", "skills", "noVitalityChance", "noVitalityFormChance");
        var skills = Words(e, "skills").Select(s => VerifySkill(e, s)).ToArray();
        var wards = Words(e, "wards").Select(s => VerifyResist(e, s)).ToArray();
        int min = e.Number("minPercent", 1, 500), minSkills = e.Number("minSkills", 1, skills.Length);
        return new(min, e.Number("maxPercent", min, 500), minSkills, e.Number("maxSkills", minSkills, skills.Length),
            Words(e, "forms"), Words(e, "hides"), wards, skills,
            e.Number("noVitalityChance", 0, 100), e.Number("noVitalityFormChance", 0, 100));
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
                e.Only("name", "attack", "wings");
                front.Add(new(e.Required("name"), e.Number("attack", 0, 99), e.Flag("wings")));
            }
            else if (e.Name == "Rear" && !e.HasElements)
            {
                e.Only("name", "defense");
                rear.Add(new(e.Required("name"), e.Number("defense", 0, 99)));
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
        var bodies = LoadBodies(XmlData.Root("Bodies.xml", "Bodies"));
        var root = XmlData.Root("Creatures.xml", "Creatures");
        root.Only();
        HashSet<(Role, string)> names = [];
        CreatureDefinition Read(XElement e, Role role, int color = 0)
        {
            string[] extra = role switch
            {
                Role.Player => ["diet", "weight", "goldBonus", "longEars", "gift"],
                Role.Animal => ["diet", "territorial", "nocturnal"],
                Role.Monster => ["color", "skill", "resist", "tier", "lineage"],
                Role.Boss => ["color", "skill", "resist", "title", "description"],
                _ => ["color", "role", "maxHp", "maxAttack"]
            };
            e.Only(["name", "glyph", "body", "hp", "attack", "defense", "mp", "minTemp", "maxTemp", "flies", "affinity", "vitality", "wits", "sex", "passives", "stats", "coldBlooded", .. extra]);
            string name = e.Required("name"), id = e.Required("body");
            if (!names.Add((role, name))) throw e.Error($"{role} の種族「{name}」が重複しています。");
            if (!bodies.TryGetValue(id, out var body)) throw e.Error($"未定義の体型「{id}」です。");
            if (e.Attribute("color") != null) color = Color(e, e.Required("color"));
            else if (role is not (Role.Player or Role.Animal)) throw e.Error("color を指定してください。");
            var type = new CreatureDefinition(name, e.Glyph(), body, e.Number("hp", 1, 999),
                e.Number("attack", 0, 999), e.Number("defense", 0, 999), role, color)
            {
                Wits = e.Attribute("wits") != null ? e.Choice<Intellect>("wits") :
                    role == Role.Animal ? Intellect.無し : Intellect.人間並み,
                HasVitality = e.Attribute("vitality") == null || e.Flag("vitality"),
                Flies = e.Flag("flies"),
                ColdBlooded = e.Flag("coldBlooded"),
                Nocturnal = e.Flag("nocturnal"),
                Territorial = e.Flag("territorial")
            };
            if (e.Attribute("sex") != null) type.SexRule = e.Choice<SexRule>("sex");
            if (e.Attribute("passives") != null) type.Passives = Passives.Read(e);
            if (e.Attribute("tier") != null) type.Tier = e.Number("tier", 1, 5);
            if (e.Attribute("lineage") != null) type.Lineage = e.Required("lineage");
            if (e.Attribute("stats") != null)
            {
                if (role == Role.Player) throw e.Error("People の能力値は Races.xml を使用してください。");
                var values = e.Required("stats").Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
                if (values.Length != Stats.All.Length) throw e.Error("stats は六大能力を空白区切りで指定してください。");
                type.InitialStats = values.Select(s => int.TryParse(s, out int n) && n is >= 1 and <= 99
                    ? n : throw e.Error("stats の各能力は 1 ～ 99 を指定してください。")).ToArray();
            }
            if (e.Attribute("mp") != null) type.Mp = e.Number("mp", 0, 999);
            if (e.Attribute("minTemp") != null) type.MinTemp = e.Number("minTemp", -200, 200);
            if (e.Attribute("maxTemp") != null) type.MaxTemp = e.Number("maxTemp", -200, 200);
            if (type.MinTemp > type.MaxTemp) throw e.Error("適温の下限が上限を超えています。");
            if (role is Role.Player or Role.Animal) type.Diet = e.Choice<Diet>("diet");
            if (role == Role.Animal && type.Diet is not (Diet.Herbivore or Diet.Carnivore))
                throw e.Error("動物の diet は Herbivore または Carnivore にしてください。");
            if (e.Attribute("skill") != null) type.Skill = VerifySkill(e, e.Required("skill"));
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
            if (role == Role.Boss)
            {
                type.Title = e.Required("title");
                type.Description = e.Required("description");
            }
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
            if (e.Name != "Wildlife" && e.HasElements) throw e.Error("子要素は指定できません。");
            switch (e.Name.ToString())
            {
                case "People":
                    people.Add(new(Read(e, Role.Player), e.Number("weight", 1, 100),
                        e.Number("goldBonus", 0, 9999), e.Flag("longEars"), e.Required("gift")));
                    break;
                case "Job":
                    e.Only("role", "attack", "maxAttack", "defense", "colors");
                    var role = e.Choice<Role>("role");
                    int attack = e.Number("attack", 0, 999);
                    if (!townsfolk.Contains(role) || !jobs.TryAdd(role, new(attack, e.Number("maxAttack", attack, 999),
                        e.Number("defense", 0, 999), Words(e, "colors").Select(rgb => Color(e, rgb)).ToArray())))
                        throw e.Error($"不正または重複した職業 {role} です。");
                    break;
                case "Wildlife":
                    e.Only("biome", "color");
                    int biome = (int)BiomeData.Parse(e.Required("biome")), color = Color(e, e.Required("color"));
                    if (wildlife[biome] != null || !e.HasElements) throw e.Error("同じ生息域の重複、または動物がいません。");
                    wildlife[biome] = e.Elements().Select(animal => animal.Name == "Animal" && !animal.HasElements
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
        Playable = people.ToArray();
        Residents = people.SelectMany(r => Enumerable.Repeat(r, r.Weight)).ToArray();
        Jobs = jobs;
        Wildlife = wildlife;
        Monsters = monsters.ToArray();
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
