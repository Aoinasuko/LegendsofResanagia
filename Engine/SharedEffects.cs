namespace Resanagia;

internal sealed record EffectDefinition(Essence Id, string Name, string Element, bool Harmful, int Risk, int Pool, string Description);

internal static class SharedEffects
{
    public static readonly Essence[] Pool = Enum.GetValues<Essence>();
    // Regrowth requires refinement. A raw sprout or spore never regrows a limb.
    public static readonly Essence[] RawPlants = Pool.Where(id => id != Essence.Regrow).ToArray();
    static readonly Dictionary<Essence, EffectDefinition> definitions = [];
    public static EffectDefinition Of(Essence id) => definitions[id];

    public static void Load()
    {
        definitions.Clear();
        foreach (string file in new[] { "Effects.xml", "BodyEffects.xml", "ExtraEffects.xml" })
        {
            var root = XmlData.Root(file, "Effects");
            root.Only();
            foreach (var e in root.Elements())
            {
                if (e.Name != "Effect" || e.HasElements) throw e.Error("Effect を指定してください。");
                e.Only("id", "name", "element", "harmful", "risk", "pool", "description");
                var id = e.Choice<Essence>("id");
                var element = e.Required("element");
                int pool = e.Number("pool", 30, 100);
                if (pool is not (30 or 60 or 100)) throw e.Error("pool は 100、60、30 のいずれかです。");
                if (!ElementData.Names.Contains(element)) throw e.Error("未定義の属性です。");
                if (!definitions.TryAdd(id, new(id, e.Required("name"), element, e.Flag("harmful"),
                    e.Number("risk", 1, 5), pool, e.Required("description")))) throw e.Error($"重複した効能 {id}");
            }
        }
        foreach (var id in Pool) if (!definitions.ContainsKey(id)) throw new InvalidDataException($"効能 {id} がありません。");
    }

    // One independent admission roll per candidate. Selection is uniform over
    // survivors. A catalog change cannot shift the main world-history stream.
    internal static bool Admitted(Essence id, int roll) => roll < Of(id).Pool;
    public static Essence? Draw(Random rng, IEnumerable<Essence> choices)
    {
        var table = new Random(rng.Next());
        Essence? chosen = null;
        int count = 0;
        foreach (var id in choices)
            if (Admitted(id, table.Next(100)) && table.Next(++count) == 0) chosen = id;
        return chosen;
    }

    public static Essence Pick(Random rng) => Pick(rng, Pool);

    public static Essence Pick(Random rng, Essence[] choices)
    {
        if (choices.Length == 0) throw new ArgumentException("抽選候補がありません。", nameof(choices));
        while (true)
            if (Draw(rng, choices) is { } id) return id;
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
            Enum.TryParse(name.AsSpan(3), out effect) && definitions.ContainsKey(effect) && name.AsSpan(3).SequenceEqual(effect.ToString());
    }

    public static string SkillName(string skill) => Skill(skill, out var effect) ? Of(effect).Name : skill;

    public static string PickSkill(Random rng, string[] skills, IReadOnlyCollection<string> learned)
    {
        var choices = skills.Where(s => !learned.Contains(s)).ToArray();
        if (choices.Length == 0) throw new ArgumentException("未習得の技能がありません。", nameof(skills));
        while (true)
        {
            var table = choices.Where(s => !Skill(s, out var id) || Admitted(id, rng.Next(100))).ToArray();
            if (table.Length > 0) return table[rng.Next(table.Length)];
        }
    }
}
