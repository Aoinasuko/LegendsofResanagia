namespace Resanagia;

public partial class Game
{
    public Dictionary<string, string> GodNames = [];

    internal void AddInhabitant(Actor a)
    {
        Faiths.Assign(this, a);
        Actors.Add(a);
    }
}

public partial class Actor
{
    public string FaithId = "";
    public int Devotion;
}

// The definition is shared. Per-person data belongs on Actor, not the handler.
public readonly record struct FaithBlessing(int Critical = 0, int ManaSaving = 0, int BargainChance = 0,
    int Discount = 0, int Fishing = 0, int Gathering = 0, int ExtraCrops = 0);

public abstract class Faith_Behavior : DefinitionBehavior
{
    public virtual FaithBlessing Blessing => default;
    public virtual int OfferingValue(Game game, Actor believer, Item gift, int points) => points;
    public virtual void OnOffered(Game game, Actor believer, Item gift, int gained) { }
}

public sealed class Faith_Strife : Faith_Behavior
{
    public override FaithBlessing Blessing => new(Critical: 5);
}

public sealed class Faith_Magic : Faith_Behavior
{
    public override FaithBlessing Blessing => new(ManaSaving: 50);
}

public sealed class Faith_Skill : Faith_Behavior
{
    public override FaithBlessing Blessing => new(BargainChance: 15, Discount: 20);
}

public sealed class Faith_Harvest : Faith_Behavior
{
    public override FaithBlessing Blessing => new(Fishing: 15, Gathering: 15, ExtraCrops: 1);
}

internal sealed record God(string Id, string Title, string[] Names, string Description, HashSet<Kind> Likes,
    HashSet<string> Items, Faith_Behavior? Handler)
{
    internal readonly Dictionary<Stat, int> Stats = [];
    internal readonly Dictionary<string, int> Skills = [];
    internal readonly FaithBlessing Blessing = Handler?.Blessing ?? default;
    internal string Name(int seed) => Names[WorldGen.Sample(seed, Faiths.NameCode(Id), 71) % Names.Length];
}

internal static partial class Faiths
{
    internal static readonly Dictionary<string, God> ById = [];
    internal static God[] All = [];
    internal static God? Of(Actor a) => a.FaithId.Length == 0 ? null : ById.GetValueOrDefault(a.FaithId);
    internal static FaithBlessing Gift(Actor a) => Of(a)?.Blessing ?? default;

    internal static void Load()
    {
        var root = XmlData.Root("Faiths.xml", "Faiths");
        root.Only();
        ById.Clear();
        var skills = SkillDefinitions.All.Select(s => s.Key).ToHashSet();
        foreach (var e in root.Elements())
        {
            if (e.Name != "God") throw e.Error("God を指定してください。");
            e.Only("id", "name", "names", "description", "likes", "items", "class");
            string id = e.Required("id");
            string Tr(string field) => Loc.Xml("Faiths", id, field, e.Required(field));
            static string[] Split(string? text) => (text ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries);
            var god = new God(id, Tr("name"), Split(Tr("names")), Tr("description"), [],
                Split((string?)e.Attribute("items")).ToHashSet(), ModHooks.Bind<Faith_Behavior>(e));
            if (god.Names.Length == 0 || !ById.TryAdd(id, god)) throw e.Error($"神の候補名が空か、ID {id} が重複しています。");
            foreach (var name in Split((string?)e.Attribute("likes")))
            {
                if (!Enum.TryParse<Kind>(name, out var k) || !Enum.IsDefined(k)) throw e.Error($"不明な供物の分類 {name}");
                god.Likes.Add(k);
            }
            foreach (var item in god.Items)
                if (!ItemDefinitions.All.ContainsKey(item)) throw e.Error($"不明な供物 {item}");
            foreach (var bonus in e.Elements())
            {
                bonus.Only("id", "every");
                string key = bonus.Required("id");
                int step = bonus.Number("every", 1, 1000000);
                if (bonus.HasElements || !(bonus.Name.LocalName switch
                {
                    "Stat" => god.Stats.TryAdd(bonus.Choice<Stat>("id"), step),
                    "Skill" => skills.Contains(key) && god.Skills.TryAdd(key, step),
                    _ => false
                })) throw bonus.Error($"不明または重複した加護 {key}");
            }
            var b = god.Blessing;
            if (b.Critical is < 0 or > 100 || b.ManaSaving is < 0 or > 100 || b.BargainChance is < 0 or > 100 ||
                b.Discount is < 0 or > 100 || b.Fishing is < 0 or > 100 || b.Gathering is < 0 or > 100 || b.ExtraCrops is < 0 or > 50)
                throw e.Error("信仰の加護が範囲外です。");
        }
        All = ById.Values.ToArray();
        if (All.Length == 0) throw root.Error("少なくとも一柱の神が必要です。");
    }

    // Independent of the history RNG. The creation preview and generated world agree.
    internal static int NameCode(string id)
    {
        int code = 17;
        foreach (char c in id) code = unchecked(code * 31 + c);
        return code;
    }

    internal static void Initialize(Game g)
    {
        foreach (var god in All) g.GodNames.TryAdd(god.Id, god.Name(g.Seed));
    }

    internal static void Assign(Game g, Actor a)
    {
        if (a.Wits < Intellect.人間並み || a.FaithId.Length != 0 || All.Length == 0) return;
        a.FaithId = All[WorldGen.Sample(g.Seed ^ 0x24ad, a.Id, 17) % All.Length].Id;
    }

    internal static int Bonus(int points, int every) => every == 0 ? 0 : Math.Clamp(points / every, 0, 20);
    internal static int Attribute(Actor a, Stat s) => a.Devotion <= 0 ? 0 : Bonus(a.Devotion, Of(a)?.Stats.GetValueOrDefault(s) ?? 0);
    internal static int Skill(Actor a, string key) => a.Devotion <= 0 ? 0 : Bonus(a.Devotion, Of(a)?.Skills.GetValueOrDefault(key) ?? 0);
    internal static int Cost(Actor a, int cost) => (cost * (100 - Gift(a).ManaSaving) + 99) / 100;

    internal static int GatheringChance(Actor a) =>
        Math.Clamp(80 + Talents.Harvest(a) + Gift(a).Gathering, 5, 100);

    // A failed attempt uses an action but leaves the wild plant in place.
    internal static bool Gather(Game g)
    {
        if (g.Roll(100) < GatheringChance(g.Player)) return true;
        g.Log(Loc.T("Faith.Miss"));
        return false;
    }

    internal static bool Critical(Game g, Actor a)
    {
        int chance = Gift(a).Critical;
        return chance > 0 && g.Roll(100) < chance;
    }

    // Quote and settlement use the same roll. Browsing an item never consumes RNG.
    internal static int Discount(Game g, Actor merchant, Item item)
    {
        var b = Gift(g.Player);
        return b.BargainChance > 0 && WorldGen.Sample(g.Seed ^ merchant.Id, item.Id, g.Player.Id) % 100 < b.BargainChance
            ? b.Discount : 0;
    }
}
