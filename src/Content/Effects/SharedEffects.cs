namespace Resanagia;

[Flags]
public enum EffectSource
{
    Potion = 1, Spell = 2, Wand = 4, Scroll = 8, Plant = 16, Skill = 32,
    Other = 64,
    All = Potion | Spell | Wand | Scroll | Plant | Skill | Other
}

internal sealed record EffectDefinition(Essence Id, string Name, string Element, bool Harmful, int Risk, int Pool, string Description)
{
    public string ItemName { get; init; } = Name;
    public EffectSource Sources { get; init; } = EffectSource.All;
    public Dictionary<(EffectSource, Shape?), EffectPrices.Range> Prices { get; init; } = [];
    public bool IgnoresResistance => Id == Essence.SoulBurn;
}

internal static class SharedEffects
{
    static readonly Essence[] core = Enum.GetValues<Essence>();
    public static Essence[] Pool { get; private set; } = core;
    public static Essence[] RawPlants { get; private set; } = [];
    internal static Essence[] Refined { get; private set; } = [];
    internal static Essence[] ScrollOnly { get; private set; } = [];
    internal static Essence[] WandOnly { get; private set; } = [];
    static readonly Dictionary<Essence, EffectDefinition> definitions = [];
    static readonly Dictionary<string, Essence> names = new(StringComparer.Ordinal);
    static readonly Dictionary<Essence, string> keys = [];
    static readonly Dictionary<Essence, Effect_Behavior> behaviors = [];
    public static string Key(Essence id) => keys[id];
    public static bool TryResolve(string key, out Essence id) => names.TryGetValue(key, out id);
    public static Effect_Behavior? Behavior(Essence id) => behaviors.GetValueOrDefault(id);
    public static EffectDefinition Of(Essence id) => definitions[id];

    // Saves contain numeric Essence values. Reserve a high range and reject
    // collisions so adding or reordering mods never renumbers existing effects.
    internal static Essence CustomId(string key)
    {
        uint h = 2166136261u;
        foreach (var c in key) h = unchecked((h ^ c) * 16777619u);
        return (Essence)((h & 0x3fffffff) | 0x40000000);
    }

    internal static EffectSource ReadSources(System.Xml.Linq.XElement row)
    {
        if (row.Attribute("sources") == null) return EffectSource.All;
        EffectSource mask = 0;
        foreach (var token in row.Required("sources").Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries))
        {
            if (!Enum.TryParse<EffectSource>(token, out var source) || !Enum.IsDefined(source) ||
                source is EffectSource.All or EffectSource.Other || source.ToString() != token || (mask & source) != 0)
                throw row.Error($"sources の指定「{token}」が不正または重複しています。Potion Spell Wand Scroll Plant Skill から選んでください。", "sources");
            mask |= source;
        }
        if (mask == 0) throw row.Error("sources を空にできません。", "sources");
        return mask;
    }

    internal static bool Allows(Essence id, EffectSource source) => (Of(id).Sources & source) == source;
    internal static bool SkillAllowed(string key) => !Skill(key, out var id) || Allows(id, EffectSource.Skill);
    internal static bool Allows(Formula f, EffectSource source) =>
        f.Effects.All(d => Allows(d.Effect, source) && (d.Content == null || Allows(d.Content.Value, source)));

    public static void Load()
    {
        definitions.Clear();
        names.Clear();
        keys.Clear();
        behaviors.Clear();
        foreach (var id in core)
        {
            names.Add(id.ToString(), id);
            keys.Add(id, id.ToString());
        }
        foreach (string file in new[] { "Effects.xml", "BodyEffects.xml", "ExtraEffects.xml" })
        {
            var root = XmlData.Root(file, "Effects");
            string table = Path.GetFileNameWithoutExtension(file);
            root.Only();
            foreach (var e in root.Elements())
            {
                if (e.Name != "Effect") throw e.Error("Effect を指定してください。");
                e.Only("id", "name", "itemName", "element", "harmful", "risk", "pool", "description", "class", "sources");
                string key = e.Required("id");
                var handler = ModHooks.Bind<Effect_Behavior>(e);
                if (!TryResolve(key, out var id))
                {
                    if (handler == null || key.Any(char.IsWhiteSpace) || !key.Any(char.IsAsciiLetter))
                        throw e.Error($"新しい効能 {key} には英字を含む空白なしの ID と class が必要です。");
                    id = CustomId(key);
                    if (!keys.TryAdd(id, key)) throw e.Error($"効能 ID の衝突 {key} / {keys[id]}");
                    names.Add(key, id);
                }
                if (id == Essence.Regrow) handler ??= new Effect_Regrow { Id = key };
                if (id == Essence.Enhance) handler ??= new Effect_Enhance { Id = key };
                if (id == Essence.Charm) handler ??= new Effect_Charm { Id = key };
                if (id == Essence.Hallucination) handler ??= new Effect_Hallucination { Id = key };
                if (handler != null && !behaviors.TryAdd(id, handler)) throw e.Error($"重複した効能 {key}");
                var element = e.Required("element");
                int pool = e.Number("pool", 30, 100);
                if (pool is not (30 or 60 or 100)) throw e.Error("pool は 100、60、30 のいずれかです。");
                if (!ElementData.Names.Contains(element)) throw e.Error("未定義の属性です。");
                string name = e.Required("name");
                string itemName = e.IfPresent("itemName") ?? Loc.Xml(table, key, "name", name);
                var definition = new EffectDefinition(id, name, element, e.Flag("harmful"),
                    e.Number("risk", 1, 5), pool, e.Required("description"))
                {
                    Sources = ReadSources(e), Prices = EffectPrices.Read(e), ItemName = Loc.Xml(table, key, "itemName", itemName)
                };
                if (!definitions.TryAdd(id, definition)) throw e.Error($"重複した効能 {id}");
            }
        }
        foreach (var id in core) if (!definitions.ContainsKey(id)) throw new InvalidDataException($"効能 {id} がありません。");
        Pool = names.Values.ToArray();
        RawPlants = Pool.Where(id => Allows(id, EffectSource.Plant)).ToArray();
        Refined = Pool.Where(id => Allows(id, EffectSource.Potion) && !Allows(id, EffectSource.Plant) &&
            id is not (Essence.Enhance or Essence.Regrow)).ToArray();
        ScrollOnly = Pool.Where(id => Allows(id, EffectSource.Scroll) && !Allows(id, EffectSource.Spell)).ToArray();
        WandOnly = Pool.Where(id => Allows(id, EffectSource.Wand) && !Allows(id, EffectSource.Spell)).ToArray();
        if (RawPlants.Length == 0) throw new InvalidDataException("植物の抽選候補がありません。sources を確認してください。");
    }

    // One independent admission roll per candidate. Selection is uniform over
    // survivors. A catalog change cannot shift the main world-history stream.
    internal static bool Admitted(Essence id, int roll) => roll < Of(id).Pool;
    public static Essence? Draw(Random rng, IEnumerable<Essence> choices, EffectSource source = EffectSource.Other)
    {
        var table = new Random(rng.Next());
        Essence? chosen = null;
        int count = 0;
        foreach (var id in choices)
            if (Allows(id, source) && Admitted(id, table.Next(100)) && table.Next(++count) == 0) chosen = id;
        return chosen;
    }

    public static Essence Pick(Random rng) => Pick(rng, Pool);

    public static Essence Pick(Random rng, Essence[] choices, EffectSource source = EffectSource.Other)
    {
        if (!choices.Any(id => Allows(id, source))) throw new InvalidDataException($"{source} の抽選候補がありません。sources を確認してください。");
        while (true)
            if (Draw(rng, choices, source) is { } id) return id;
    }

    // A dose carries its own immutable birth seed. No string.GetHashCode
    // (whose randomized salt changes on restart) and no mutable combat RNG.
    public static int Seed(Game g, string id, int index = 0)
    {
        uint h = unchecked((uint)g.Seed ^ 2166136261u);
        foreach (var ch in id) h = unchecked((h ^ ch) * 16777619u);
        return (int)(WorldGen.Sample((int)h, index, g.Seed) & 0x7fffffff) | 1;
    }

    public static Dose[] Stamp(Game g, string key, Dose[] doses) =>
        doses.Select((d, i) =>
        {
            int seed = d.Seed != 0 ? d.Seed : Seed(g, key, i);
            return d with { Seed = seed, Content = Sim.Payload(g, d.Effect, seed) };
        }).ToArray();

    public static bool Skill(string name, out Essence effect)
    {
        effect = default;
        return name.StartsWith("効能・", StringComparison.Ordinal) &&
            names.GetAlternateLookup<ReadOnlySpan<char>>().TryGetValue(name.AsSpan(3), out effect);
    }

    // Attribute attacks (e.g. a guild spell) describe contact and inhalation
    // separately. Use the same effect IDs for their labels and prices.
    internal static IEnumerable<Essence> AttackEffects(string skill)
    {
        if (!ElementData.Attacks.TryGetValue(skill, out var attack)) yield break;
        foreach (var rule in attack.Touch.Concat(attack.Inhale))
        {
            if (rule.Chance <= 0) continue;
            Essence? effect = rule.Op switch
            {
                EffectOp.Shared => rule.Effect,
                EffectOp.Venom => Essence.Poison,
                EffectOp.Nerve => Essence.Paralysis,
                EffectOp.Mutate => Essence.Mutation,
                _ => TryResolve(rule.Op.ToString(), out var id) ? id : null
            };
            if (effect.HasValue) yield return effect.Value;
        }
    }

    // Built-in supplies without a Formula use their original XML keys.
    internal static Essence? Traditional(string name) => name switch
    {
        "治癒" => Essence.Heal, "魔力" => Essence.Mana, "解毒" => Essence.Antidote,
        "変異" => Essence.Mutation, "神経毒" => Essence.Paralysis, "灯明" => Essence.Light,
        "守護" => Essence.Ward, "鑑定" => Essence.Identify, Wands.ChargeSpell => Essence.Charge,
        "火矢" or "火油" => Essence.Fire, "雷油" => Essence.Shock,
        _ => Skill(name, out var id) || TryResolve(name, out id) ? id : null
    };

    public static string SkillName(string skill) => Skill(skill, out var effect) ? Of(effect).Name : skill;

    public static string PickSkill(Random rng, string[] skills, IReadOnlyCollection<string> learned)
    {
        var choices = skills.Where(s => SkillAllowed(s) && !learned.Contains(s)).ToArray();
        if (choices.Length == 0) throw new ArgumentException("未習得の技能がありません。", nameof(skills));
        while (true)
        {
            var table = choices.Where(s => !Skill(s, out var id) || Admitted(id, rng.Next(100))).ToArray();
            if (table.Length > 0) return table[rng.Next(table.Length)];
        }
    }
}
