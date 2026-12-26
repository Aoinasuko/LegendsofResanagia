using System.Globalization;
using System.Xml.Linq;

namespace Resanagia;

internal static partial class Family
{
    // Store chances as integer hundredths of one percent. A single roll chooses
    // at most one secondary lineage, regardless of the number of candidates.
    static int BasisPoints(XElement e, string value)
    {
        if (!decimal.TryParse(value, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var n)
            || n < 0 || n > 100 || n * 100 != decimal.Truncate(n * 100))
            throw e.Error("確率は 0～100 の百分率（小数第2位まで）で指定してください。");
        return (int)(n * 100);
    }

    internal static int? Chance(XElement e) => e.Attribute("halfChance") is { } attr ? BasisPoints(e, attr.Value) : null;

    internal static Dictionary<string, int> ReadHybrids(XElement e)
    {
        Dictionary<string, int> result = [];
        if (e.Attribute("spawnHalf") == null) return result;
        foreach (var part in e.Required("spawnHalf").Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries))
        {
            var pair = part.Split(':');
            if (pair.Length != 2 || pair[0].Length == 0 || !result.TryAdd(pair[0], BasisPoints(e, pair[1])))
                throw e.Error("spawnHalf は種族名:確率の組を重複なく指定してください。");
        }
        if (result.Values.Sum() > 10000) throw e.Error("spawnHalf の確率の合計が 100% を超えています。");
        return result;
    }

    static void CheckHybrids(XElement root, Dictionary<string, int> options, string own)
    {
        foreach (string partner in options.Keys)
            if (partner == own || !Races.ContainsKey(partner))
                throw root.Error($"spawnHalf の種族「{partner}」は自種族または未定義です。");
    }

    internal static int[] Offsets(XElement e)
    {
        if (e.Attribute("statOffsets") == null) return [];
        var values = e.Required("statOffsets").Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        if (values.Length != Stats.All.Length) throw e.Error("statOffsets は六大能力の補正値を指定してください。");
        return values.Select(s => int.TryParse(s, out int n) && n is >= -98 and <= 98
            ? n : throw e.Error("能力補正は -98～98 の整数です。")).ToArray();
    }

    internal static bool HasRace(string key) => Races.ContainsKey(key);
    internal static CreatureDefinition? Definition(Actor a) => CreatureDefinitions.Special.GetValueOrDefault(a.Role)
        ?? CreatureDefinitions.Find(a.Species) ?? Races.GetValueOrDefault(a.Species)?.Body;
    internal static string RaceId(Actor a) => a.RaceId.Length > 0 ? a.RaceId : Definition(a)?.Lineage ?? a.Species;
    internal static Dictionary<string, double>? BloodOf(Actor a) => a.Parents?.Blood ?? a.Ancestry;

    static void SpawnAncestry(Game g, Actor a, CreatureDefinition type)
    {
        a.Ancestry = null;
        var role = ItemLevels.JobOf(a);
        if (a.Role == Role.Player || type.PureOnly || role?.PureOnly == true) return;
        var options = role?.SpawnHalf is { Count: > 0 } job ? job : type.SpawnHalf;
        if (options.Count == 0) return;
        int roll = ModApi.RandomFor(g, "Core.Birth.Half", a.Id, 0).Next(10000);
        foreach (var (other, chance) in options)
        {
            if ((roll -= chance) >= 0) continue;
            if (other != type.Lineage) a.Ancestry = new() { [type.Lineage] = .5, [other] = .5 };
            return;
        }
    }

    internal static int AncestryBonus(Actor a, int index)
    {
        if (BloodOf(a) is not { Count: > 1 } blood || !Races.TryGetValue(RaceId(a), out var race)) return 0;
        return (int)Math.Round(blood.Sum(p => p.Value * Races[p.Key].Stats[index]), MidpointRounding.AwayFromZero)
            - race.Stats[index];
    }

    static int ChanceOf(Actor a) => Definition(a)?.PureOnly == true || ItemLevels.JobOf(a)?.PureOnly == true ? 0 :
        ItemLevels.JobOf(a)?.HalfChance ?? Definition(a)?.HalfChance ?? Races[RaceId(a)].HalfChance;

    static (Dictionary<string, double>, string) Mix(Actor mother, Actor father, Random rng)
    {
        string left = RaceId(mother), right = RaceId(father);
        string primary = Races[left].Dominance >= Races[right].Dominance ? left : right;
        int chance = Math.Min(ChanceOf(mother), ChanceOf(father));
        if (chance == 0 || left == right && BloodOf(mother) == null && BloodOf(father) == null ||
            chance < 10000 && rng.Next(10000) >= chance)
            return (new() { [primary] = 1 }, primary);

        Dictionary<string, double> blood = [];
        void Add(Actor a)
        {
            if (BloodOf(a) is { Count: > 0 } ancestry)
                foreach (var (key, amount) in ancestry) blood[key] = blood.GetValueOrDefault(key) + amount * .5;
            else blood[RaceId(a)] = blood.GetValueOrDefault(RaceId(a)) + .5;
        }
        Add(mother);
        Add(father);
        return (blood, primary);
    }
}
