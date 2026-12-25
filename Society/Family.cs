using System.Numerics;

namespace Resanagia;

public enum Sex { Unknown, Male, Female }

// Save both parents' contributions at conception. A child's father can die and
// leave the player slot before the baby is born.
public sealed record Parentage(int Mother, string MotherName, int Father, string FatherName,
    Dictionary<string, double> Blood, string Looks);

public partial class Actor
{
    public Sex Sex;
    public Parentage? Parents, Expected;
    public int BornOn = -1, AgedOn, Lifespan, DeliveryDay, PregnantDays;
    public int SpouseId, MarriageYear, ChildCount;
    public string SpouseName = "";
    public Dictionary<int, int>? Bonds;
}

public partial class Game
{
    public int FamilyDay;
}

internal static partial class Family
{
    internal sealed record Race(CreatureDefinition Body, int Min, int Max, int Life, int Spread, string Heritage);
    static readonly Dictionary<string, Race> Races = [];
    static readonly HashSet<string> Sexless = [];
    internal static int Marriage { get; private set; }
    internal const int Gestation = 45;

    public static void Load()
    {
        var root = XmlData.Root("Races.xml", "Races");
        root.Only("marriage");
        Marriage = root.Number("marriage", 1, 100);
        Races.Clear();
        Sexless.Clear();
        foreach (var e in root.Elements())
        {
            if (e.HasElements) throw e.Error("子要素は指定できません。");
            if (e.Name == "Sexless")
            {
                e.Only("species");
                foreach (var name in e.Required("species").Split(' ', StringSplitOptions.RemoveEmptyEntries))
                    if (!Sexless.Add(name)) throw e.Error("性別のない種族が重複しています。");
                continue;
            }
            if (e.Name != "Race") throw e.Error("Race または Sexless を設定してください。");
            e.Only("name", "minAge", "maxAge", "life", "spread", "heritage", "筋力", "耐久", "器用", "知力", "魔力", "魅力");
            string key = e.Required("name");
            var body = CreatureDefinitions.Playable.SingleOrDefault(p => p.Type.Name == key)?.Type ??
                throw e.Error($"{key} に対応する People がありません。");
            body.InitialStats = Stats.All.Select(s => e.Number(s.ToString(), 1, 99)).ToArray();
            int life = e.Number("life", 21, 9999);
            int min = e.Number("minAge", 18, life - 1);
            if (!Races.TryAdd(key, new(body, min, e.Number("maxAge", min, life - 1),
                life, e.Number("spread", 0, life - 20), e.Required("heritage"))))
                throw e.Error($"{key} の種族設定が重複しています。");
        }
        foreach (var race in CreatureDefinitions.Playable)
            if (!Races.ContainsKey(race.Type.Name) || Sexless.Contains(race.Type.Name))
                throw root.Error($"{race.Type.Name} の Race が必要です。Sexless と兼用できません。");
    }

    static int Today(Game g) => g.Year * 120 + g.Day;
    static Random RandomFor(Game g, int key, int date = 0) =>
        new(unchecked((g.Seed * 39989) ^ (key * 91771) ^ (date * 719)));
    public static int Life(string race) => Races[race].Life;
    public static string Age(Game g, string race) => g.Roll(Races[race].Min, Races[race].Max + 1).ToString();
    static int Years(Actor a) => a.Age.Length == 0 ? -1 : int.TryParse(a.Age, out var age) ? age :
        BigInteger.TryParse(a.Age, out var large) && large > 0 ? int.MaxValue : -1;
    public static bool Child(Actor a) => Years(a) is >= 0 and < 18;
    public static bool Adult(Actor a) => Years(a) >= 18;
    public static string SexName(Sex sex) => sex switch { Sex.Male => "男性", Sex.Female => "女性", _ => "不明" };
    public static int Speed(Actor a) => a.DeliveryDay == 0 ? 0 : -5 - Math.Min(2, a.PregnantDays / 15) * 5;
    public static int Evasion(Actor a) => a.DeliveryDay == 0 ? 0 : -Math.Min(2, a.PregnantDays / 15) * 5;

    public static void Wild(Game g, Actor a, CreatureDefinition? kind = null)
    {
        Personality.Assign(g, a);
        kind ??= CreatureDefinitions.Find(a.Species);
        a.Sex = kind?.FixedSex ?? (Sexless.Contains(a.Species) ? Sex.Unknown :
            RandomFor(g, a.Id).Next(2) == 0 ? Sex.Female : Sex.Male);
        string name = kind?.Lineage ?? a.Species;
        if (Races.TryGetValue(name, out var race) && a.Age.Length == 0)
            a.Age = RandomFor(g, a.Id, 3).Next(race.Min, race.Max + 1).ToString();
    }

    public static void Person(Game g, Actor a)
    {
        Wild(g, a);
        if (!Races.TryGetValue(a.Species, out var race)) return;
        var rng = RandomFor(g, a.Id, Today(g));
        a.Lifespan = Math.Max(Years(a) + 1, race.Life + rng.Next(-race.Spread, race.Spread + 1));
        a.AgedOn = Today(g);
    }

    public static void Player(Game g, Actor a, Sex sex)
    {
        a.Sex = CreatureDefinitions.Find(a.Species)?.FixedSex ?? sex;
        a.AgedOn = Today(g);
    }

    static string Bloodline(Parentage line) => string.Join(" / ", line.Blood.Select(p => $"{p.Key} {p.Value:P0}"));

    public static string Profile(Actor a, Game? world = null)
    {
        string Name(int id, string recorded) => world != null && Perception.Hidden(world, id) ? "何か" : recorded;
        string phase = a.BornOn < 0 ? "" : (a.AgedOn - a.BornOn) switch
        {
            < 15 => "    赤ん坊",
            < 60 => "    子供",
            < 120 => "    少年期",
            _ => ""
        };
        string text = $"\n性別  {SexName(a.Sex)}{phase}";
        if (a.Parents is { } p)
            text += $"\n母  {Name(p.Mother, p.MotherName)}    父  {Name(p.Father, p.FatherName)}\n血統  {Bloodline(p)}\n" +
                string.Join("・", p.Blood.Keys.Select(r => Races[r].Heritage));
        if (a.SpouseId != 0) text += $"\n配偶者  {Name(a.SpouseId, a.SpouseName)}  （{a.MarriageYear}年に婚姻）";
        if (a.ChildCount > 0) text += $"\n子供  {a.ChildCount}人";
        if (a.Expected != null)
            text += $"\n妊娠{(a.PregnantDays / 15) switch { 0 => "初", 1 => "中", _ => "後" }}期    出産まで{Math.Max(0, Gestation - a.PregnantDays)}日" +
                $"\n速度 {Speed(a)}    回避 {Evasion(a)}%";
        return text;
    }

    static string[] Features(Actor a) => a.Description.Split(['、', '。'], StringSplitOptions.RemoveEmptyEntries);
    static Parentage Combine(Actor mother, Actor father, Random rng)
    {
        Dictionary<string, double> blood = [];
        foreach (var parent in new[] { mother, father })
        {
            if (parent.Parents == null)
                blood[parent.Species] = blood.GetValueOrDefault(parent.Species) + 0.5;
            else
                foreach (var (race, share) in parent.Parents.Blood)
                    blood[race] = blood.GetValueOrDefault(race) + share / 2;
        }
        var left = Features(mother);
        var right = Features(father);
        bool eyes = rng.Next(2) == 0;
        string looks = string.Join("、", Enumerable.Range(0, 3)
            .Select(i => (i == 2 ? rng.Next(2) == 0 : i == 0 == eyes) ? left.ElementAtOrDefault(i) : right.ElementAtOrDefault(i))
            .Where(s => !string.IsNullOrEmpty(s)));
        return new(mother.Id, mother.Name, father.Id, father.Name, blood, looks.Length == 0 ? "" : looks + "。");
    }

    // Average unmodified race traits, never the parents' gear, injuries or profession.
    static void Inherit(Game g, Actor baby, Parentage parents)
    {
        Personality.Assign(g, baby);
        var main = parents.Blood.MaxBy(p => p.Value).Key;
        Races[main].Body.Apply(baby);
        baby.Parents = parents;
        int Blend(Func<Race, int> select) => (int)Math.Round(
            parents.Blood.Sum(p => p.Value * select(Races[p.Key])), MidpointRounding.AwayFromZero);
        // A mixed lineage can inherit flight even if the primary parent has no wings.
        baby.Flies = Blend(r => r.Body.Flies ? 1 : 0) > 0;
        var anatomy = Races[main].Body;
        if (baby.Flies != anatomy.Flies)
        {
            anatomy = parents.Blood.Keys.Select(key => Races[key].Body).First(r => r.Flies == baby.Flies);
            anatomy.Body.Build(baby, anatomy.Hp, baby.Flies);
        }
        for (int i = 0; i < baby.Hp.Length; i++)
        {
            var part = AnatomyRules.Kind(baby, i);
            baby.MaxHp[i] = baby.Hp[i] = Blend(r =>
            {
                int slot = Array.IndexOf(r.Body.Body.Slots, part);
                return slot < 0 ? baby.MaxHp[i] : Math.Max(1, r.Body.Hp * r.Body.Body.Percent[slot] / 100);
            });
        }
        baby.Mp = baby.MaxMp = Blend(r => r.Body.Mp);
        Stats.Initialize(baby, Stats.All.Select(s => Blend(r => r.Body.InitialStats[(int)s])).ToArray());
        baby.Attack = Blend(r => r.Body.Attack);
        baby.Defense = Blend(r => r.Body.Defense);
        baby.MinTemp = Blend(r => r.Body.MinTemp);
        baby.MaxTemp = Blend(r => r.Body.MaxTemp);
        baby.Innate.Clear();
        foreach (string element in ElementData.Names)
        {
            int points = Blend(r => r.Body.Affinities.GetValueOrDefault(element));
            if (points != 0) baby.Innate.Add(element, points);
        }
        baby.Description = parents.Looks;
        int deviation = Blend(r => r.Spread);
        baby.Lifespan = Math.Max(Years(baby) + 1, Blend(r => r.Life) + RandomFor(g, baby.Id).Next(-deviation, deviation + 1));
        Speeds.Assign(g, baby);
    }
}
