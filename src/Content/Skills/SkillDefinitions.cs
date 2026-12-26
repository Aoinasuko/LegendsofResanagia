using System.Xml.Linq;

namespace Resanagia;

public abstract class Skill_Behavior : DefinitionBehavior
{
    public virtual bool CanLearn(Game game, Actor actor) => true;
    public virtual int Training(Game game, Actor actor, int hundredths) => hundredths;
    public virtual int Chance(Game game, Actor actor, int chance) => chance;
    public virtual void OnLevel(Game game, Actor actor, int previous, int level) { }
}

internal enum SkillKind { Action, Weapon, Spell, Technique }
internal readonly record struct Aptitude(int Start, int Rate);

// The counters hold earned points only. Starting levels and training speed
// come from the same definition for a new character, an NPC or an heir.
internal sealed class SkillDefinition(SkillKind kind, string id, string name, int points, Aptitude normal)
{
    public SkillKind Kind => kind;
    public string Id => id;
    public string Name => name;
    public string Key { get; } = $"{kind}:{id}";
    public int PointsPerLevel => points;
    public int Step { get; init; }
    public Skill_Behavior? Behavior { get; init; }
    int CostFor(int gains) => points * gains + Step * gains * (gains - 1) / 2;
    int Gains(int earned)
    {
        if (Step == 0) return earned / points;
        int low = 0, high = Society.MaxWeaponLevel;
        while (high - low > 1)
        {
            int mid = (high + low) / 2;
            if (CostFor(mid) <= earned) low = mid;
            else high = mid;
        }
        return low;
    }

    public bool CanLearn(Game g, Actor actor)
    {
        if (Behavior is not { } h) return true;
        if (ModHooks.Enabled(h))
            try { return h.CanLearn(g, actor); }
            catch (Exception ex) { ModHooks.Failed(g, h, ex); }
        return false;
    }

    public int Chance(Game g, Actor a, int chance)
    {
        if (Behavior is { } h && ModHooks.Enabled(h))
            try { return Math.Clamp(h.Chance(g, a, chance), 0, 100); }
            catch (Exception ex) { ModHooks.Failed(g, h, ex); }
        return Math.Clamp(chance, 0, 100);
    }
    public Dictionary<string, Aptitude> Races { get; } = [];
    public SkillDefinition? Source { get; init; }
    public Stat Attribute { get; init; }
    public int Reward { get; init; }
    public List<SkillDefinition> Techniques { get; } = [];

    // A historical spell borrows an XML school's learning curve. Its own
    // counters stay keyed by the historical name within the current world.
    string? SchoolKey { get; init; }
    public SkillDefinition Variation(string spell)
    {
        var result = new SkillDefinition(SkillKind.Spell, spell, spell, points, normal) { SchoolKey = Key, Step = Step, Behavior = Behavior, Attribute = Attribute, Reward = Reward };
        foreach (var pair in Races) result.Races.Add(pair.Key, pair.Value);
        result.Techniques.AddRange(Techniques);
        return result;
    }

    public Aptitude For(string species) => Races.TryGetValue(species, out var training)
        ? training : Races.GetValueOrDefault(CreatureDefinitions.RaceOf(species), normal);

    public Aptitude For(Actor a)
    {
        var inherited = Inherited(a);
        return a.StartingSkills?.TryGetValue(SchoolKey ?? Key, out int start) == true
            ? inherited with { Start = start } : inherited;
    }

    Aptitude Inherited(Actor a)
    {
        if (Races.Count == 0) return normal;
        if (Family.BloodOf(a) is not { Count: > 0 } blood) return For(a.Species);
        double start = 0, rate = 0;
        foreach (var (race, share) in blood)
        {
            var inherited = For(race);
            start += inherited.Start * share;
            rate += inherited.Rate * share;
        }
        return new((int)Math.Round(start, MidpointRounding.AwayFromZero),
            (int)Math.Round(rate, MidpointRounding.AwayFromZero));
    }

    Dictionary<string, int>? Counters(Actor a) => kind switch
    {
        SkillKind.Action => a.ActionUses,
        SkillKind.Weapon => a.WeaponUses,
        SkillKind.Spell => a.SpellUses,
        _ => a.TechniqueUses
    };

    public int Points(Actor a) => Counters(a)?.GetValueOrDefault(id) ?? 0;
    int Fraction(Actor a) => a.SkillFractions?.GetValueOrDefault(Key) ?? 0;
    public bool Practiced(Actor a) => Points(a) > 0 || Fraction(a) > 0;
    public int Level(Actor a) => Math.Clamp(For(a).Start + Gains(Points(a)) + Faiths.Skill(a, Key) +
        Gear.SkillBonus(a, Key), 1, Society.MaxWeaponLevel);

    public void Practice(Game g, Actor a, int multiplier = 1)
    {
        if (!a.Alive || multiplier <= 0 || !CanLearn(g, a)) return;
        // An attached technique has its own cap, even when the main skill is mastered.
        foreach (var technique in Techniques) technique.Practice(g, a, multiplier);
        var ability = For(a);
        int earned = Points(a), cap = CostFor(Society.MaxWeaponLevel - ability.Start);
        if (earned >= cap) return;

        int xp = Difficulty.Experience(g, a, Key, (int)Math.Min(10000000, (long)ability.Rate * multiplier), false);
        if (Behavior is { } b && ModHooks.Enabled(b))
            try { xp = Math.Clamp(b.Training(g, a, xp), 0, 10000000); }
            catch (Exception ex) { ModHooks.Failed(g, b, ex); return; }
        long total = (long)xp + Fraction(a);
        int next = (int)Math.Min(cap, earned + total / 100);
        if (next != earned)
            (Counters(a) ?? (a.TechniqueUses = []))[id] = next;
        if (next < cap && total % 100 != 0) (a.SkillFractions ??= [])[Key] = (int)(total % 100);
        else a.SkillFractions?.Remove(Key);

        int gained = Gains(next) - Gains(earned);
        if (gained == 0) return;
        if (a == g.Player) g.Log(Loc.T("Log.SkillDefinitions.Practice.01", Loc.Label(name), Level(a)), LogTone.Notice);
        if (Reward > 0) Stats.Gain(g, a, Attribute, Reward * gained);
        if (Behavior is { } handler && ModHooks.Enabled(handler))
            try { handler.OnLevel(g, a, ability.Start + Gains(earned), ability.Start + Gains(next)); }
            catch (Exception ex) { ModHooks.Failed(g, handler, ex); }
    }

    public string Progress(Actor a)
    {
        if (Level(a) >= Society.MaxWeaponLevel) return Loc.T("Text.SkillDefinitions.Progress.01");
        decimal left = CostFor(Gains(Points(a)) + 1) - Points(a) - Fraction(a) / 100m;
        return Loc.T("Text.SkillDefinitions.Progress.02", left);
    }

    public string Describe(Actor a, int multiplier = 1)
    {
        var ability = For(a);
        string label = ability.Rate > 100 ? Loc.T("Text.SkillDefinitions.Describe.01") : ability.Rate < 100 ? Loc.T("Text.SkillDefinitions.Describe.02") : Loc.T("Text.SkillDefinitions.Describe.03");
        string training = multiplier == 1 ? "" : Loc.T("Text.SkillDefinitions.Describe.04", multiplier);
        return Loc.T("Text.SkillDefinitions.Describe.05", ability.Start, label, ability.Rate, training) +
            Loc.T("Text.SkillDefinitions.Describe.06", ability.Rate * (decimal)multiplier / 100, points + Step * Gains(Points(a)));
    }
}

internal static class SkillDefinitions
{
    static readonly Dictionary<string, SkillDefinition> ByKey = [];
    static readonly Dictionary<string, SkillDefinition> Weapons = [], Spells = [];
    static readonly SkillDefinition[] Actions = new SkillDefinition[Enum.GetValues<Talent>().Length];
    public static int DefaultPoints { get; private set; }
    public static IEnumerable<SkillDefinition> All => ByKey.Values;
    internal static bool Has(string key) => ByKey.ContainsKey(key);
    internal static string Label(string key) => Loc.Label(ByKey.GetValueOrDefault(key)?.Name ?? key);
    public static SkillDefinition Action(Talent talent) => Actions[(int)talent];
    public static SkillDefinition Action(string id) => ByKey["Action:" + id];
    public static IEnumerable<SkillDefinition> AdditionalActions =>
        All.Where(s => s.Kind == SkillKind.Action && !Actions.Contains(s));
    public static SkillDefinition? Weapon(string id) => Weapons.GetValueOrDefault(id);
    internal static bool HasSpell(string name) => Spells.ContainsKey(name);
    public static SkillDefinition Spell(string name) => Spells[name];
    public static SkillDefinition Spell(Actor a, string name) =>
        a.Schools?.GetValueOrDefault(name) is { } study ? Spell(study.Basis).Variation(name) : Spell(name);

    public static void Load() => Load(XmlData.Root("Skills.xml", "Skills"));

    static Aptitude Read(XElement e, Aptitude fallback) => new(
        e.Attribute("start") == null ? fallback.Start : e.Number("start", 1, 99),
        e.Attribute("rate") == null ? fallback.Rate : e.Number("rate", 1, 500));

    internal static void Load(XElement root)
    {
        root.Only("points");
        DefaultPoints = root.Number("points", 1, 999);
        ByKey.Clear();
        Weapons.Clear();
        Spells.Clear();
        Array.Clear(Actions);

        var spells = ItemDefinitions.Spells.Concat(Guilds.Spells).Concat(ElementData.Attacks.Keys).Concat(EnemySkills.Names)
            .Concat(SharedEffects.Pool.Select(e => "効能・" + SharedEffects.Key(e)))
            .Concat(["地響き", "治癒の歌", "吸血"]).ToHashSet();
        foreach (var e in root.Elements().Where(e => e.Name != "Race" && e.Name != "Technique"))
        {
            e.Only("id", "name", "points", "start", "rate", "step", "stat", "reward", "class");
            if (e.HasElements) throw e.Error("技能に子要素は指定できません。");
            string id = e.Required("id");
            var kind = e.Name.LocalName switch
            {
                "Action" => SkillKind.Action,
                "Weapon" when ItemDefinitions.All.TryGetValue(id, out var w) && w.Kind == Kind.Weapon => SkillKind.Weapon,
                "Spell" when spells.Contains(id) => SkillKind.Spell,
                _ => throw e.Error($"技能「{id}」の種類か ID を確認してください。")
            };
            string name = e.Attribute("name") != null ? e.Required("name") :
                kind == SkillKind.Weapon ? ItemDefinitions.All[id].Name : id;
            if (e.Attribute("reward") != null && e.Attribute("stat") == null) throw e.Error("reward には stat が必要です。");
            var skill = new SkillDefinition(kind, id, name, Cost(e), Read(e, new(1, 100)))
            {
                Step = e.IntOr("step", 0, 0, 999),
                Attribute = e.Attribute("stat") == null ? default : e.Choice<Stat>("stat"),
                Reward = e.IntOr("reward", 0, 0, 100),
                Behavior = ModHooks.Bind<Skill_Behavior>(e)
            };
            if (!ByKey.TryAdd(skill.Key, skill)) throw e.Error($"技能「{skill.Key}」が重複しています。");
            if (kind == SkillKind.Action)
            {
                if (Enum.TryParse<Talent>(id, out var talent) && Enum.IsDefined(talent) && talent.ToString() == id)
                    Actions[(int)talent] = skill;
                else if (e.Attribute("name") == null || !char.IsAsciiLetter(id[0]) ||
                    id.Any(c => !char.IsAsciiLetterOrDigit(c) && c is not ('-' or '_' or '.')))
                    throw e.Error($"行動「{id}」は未定義です。追加の Action は英字で始まる ID と name が必要です。");
            }
            else if (kind == SkillKind.Weapon) Weapons.Add(id, skill);
            else Spells.Add(id, skill);
        }
        foreach (var talent in Enum.GetValues<Talent>())
            if (Action(talent) == null) throw root.Error($"行動「{talent}」の定義が必要です。");

        // Adding a weapon or an elemental attack in another XML file should
        // be enough for it to have a usable, independent skill.
        foreach (var w in ItemDefinitions.All.Values.Where(w => w.Kind == Kind.Weapon))
            Default(Weapons, SkillKind.Weapon, w.Id, w.Name);
        foreach (string spell in spells) Default(Spells, SkillKind.Spell, spell, SharedEffects.SkillName(spell));

        foreach (var e in root.Elements("Technique"))
        {
            e.Only("id", "name", "source", "stat", "reward", "points", "start", "rate");
            if (e.HasElements) throw e.Error("Technique に子要素は指定できません。");
            if (!ByKey.TryGetValue(e.Required("source"), out var parent) || parent.Kind == SkillKind.Technique)
                throw e.Error("source は Action、Weapon、Spell のいずれかの技能を指定してください。");
            var skill = new SkillDefinition(SkillKind.Technique, e.Required("id"), e.Required("name"),
                Cost(e), Read(e, new(1, 100)))
            {
                Source = parent,
                Attribute = e.Choice<Stat>("stat"),
                Reward = e.Number("reward", 1, 100)
            };
            if (!ByKey.TryAdd(skill.Key, skill)) throw e.Error($"技能「{skill.Key}」が重複しています。");
            parent.Techniques.Add(skill);
        }

        var available = CreatureDefinitions.TownRaces.Select(p => p.Type)
            .Concat(CreatureDefinitions.Monsters).Concat(CreatureDefinitions.Special.Values)
            .Concat(CreatureDefinitions.Wildlife.SelectMany(b => b)).SelectMany(c => new[] { c.Name, c.Lineage }).ToHashSet();
        HashSet<string> races = [];
        foreach (var race in root.Elements("Race"))
        {
            race.Only("name");
            string species = race.Required("name");
            if (!available.Contains(species) || !races.Add(species))
                throw race.Error($"種族「{species}」が不明か、重複しています。");
            foreach (var e in race.Elements())
            {
                e.Only("skill", "start", "rate");
                if (e.Name != "Aptitude" || e.HasElements || e.Attribute("start") == null && e.Attribute("rate") == null)
                    throw e.Error("Aptitude に start または rate を指定してください。");
                if (!ByKey.TryGetValue(e.Required("skill"), out var skill))
                    throw e.Error($"不明な技能「{e.Required("skill")}」です。");
                if (!skill.Races.TryAdd(species, Read(e, skill.For(species))))
                    throw e.Error($"「{species}」の技能「{skill.Key}」が重複しています。");
            }
        }

        int Cost(XElement e) => e.Attribute("points") == null ? DefaultPoints : e.Number("points", 1, 999);
        void Default(Dictionary<string, SkillDefinition> table, SkillKind kind, string id, string name)
        {
            if (table.ContainsKey(id)) return;
            var skill = new SkillDefinition(kind, id, name, DefaultPoints, new(1, 100));
            table.Add(id, skill);
            ByKey.Add(skill.Key, skill);
        }
    }
}
