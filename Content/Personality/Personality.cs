using System.Xml.Linq;

namespace Resanagia;

public partial class Actor
{
    // Values are keyed by XML ID so an axis keeps its meaning when the list is reordered.
    public Dictionary<string, int> Traits = [];
}

internal enum TraitEffect
{
    Outrage, Restock, Intervention, Conversation, Friendship, Reward, Wander, Gift, FirstContact
}

internal static class Personality
{
    internal sealed record Axis(string Id, string Left, string Right, int Weight, bool Complementary,
        TraitEffect? Effect, int Amount, int Salt);

    internal static Axis[] Axes { get; private set; } = [];
    static Axis[][] effects = [];

    public static void Load() => Read(XmlData.Root("Personality.xml", "Personality"));

    internal static void Read(XElement root)
    {
        root.Only();
        List<Axis> axes = [];
        HashSet<string> ids = [];
        foreach (var e in root.Elements())
        {
            if (e.Name != "Axis" || e.HasElements) throw e.Error("性格は Axis で定義してください。");
            e.Only("id", "left", "right", "weight", "complementary", "effect", "amount");
            string id = e.Required("id"), left = e.Required("left"), right = e.Required("right");
            if (!ids.Add(id)) throw e.Error($"性格の ID「{id}」が重複しています。");
            if (left == right) throw e.Error("left と right は異なる性格にしてください。");
            if ((e.Attribute("effect") == null) != (e.Attribute("amount") == null))
                throw e.Error("effect と amount は両方を指定してください。");
            TraitEffect? effect = e.Attribute("effect") == null ? null : e.Choice<TraitEffect>("effect");
            // String.GetHashCode varies by process. A stable axis seed keeps generation independent of XML ordering.
            int salt = 17517;
            foreach (char ch in id) salt = unchecked(salt * 31 + ch);
            axes.Add(new(id, left, right, e.Number("weight", 1, 100), e.Flag("complementary"),
                effect, effect == null ? 0 : e.Number("amount", -100, 100), salt));
        }
        if (axes.Count < 3) throw root.Error("性格の軸を 3 つ以上指定してください。");
        Axes = axes.ToArray();
        effects = Enum.GetValues<TraitEffect>().Select(key => Axes.Where(x => x.Effect == key).ToArray()).ToArray();
    }

    internal static void Assign(Game g, Actor a)
    {
        if (a.Role == Role.Player) return;
        foreach (var axis in Axes)
            a.Traits.TryAdd(axis.Id, (int)(WorldGen.Sample(g.Seed, a.Id, axis.Salt) % 201) - 100);
    }

    internal static int Change(Actor a, TraitEffect effect)
    {
        if (a.Traits.Count == 0) return 0;
        long total = 0;
        foreach (var axis in effects[(int)effect])
            total += axis.Amount * a.Traits.GetValueOrDefault(axis.Id);
        return (int)Math.Round(total / 100.0, MidpointRounding.AwayFromZero);
    }

    internal static int FirstContact(Actor a, int initial) =>
        Math.Clamp(initial + Change(a, TraitEffect.FirstContact), -10, 100);

    internal static int Reward(Actor a, int gold) =>
        Math.Max(1, (gold * Math.Clamp(100 + Change(a, TraitEffect.Reward), 25, 300) + 50) / 100);

    internal static string Summary(Actor a)
    {
        if (a.Traits.Count == 0 || a.Role == Role.Player) return "";
        var names = Axes.Select(axis => (Axis: axis, Strength: a.Traits.GetValueOrDefault(axis.Id)))
            .OrderByDescending(x => Math.Abs(x.Strength)).Take(3)
            .Select(x => x.Strength < 0 ? x.Axis.Left : x.Strength > 0 ? x.Axis.Right : "中庸");
        return Loc.T("Text.Personality.Summary.01") + string.Join("・", names) + "\n";
    }

    // The expected absolute difference between two uniformly distributed scores
    // is about 67. Centre a random pair near 50, and cap extreme conflicts at zero.
    internal static int Compatibility(Actor a, Actor b)
    {
        long total = 0, weight = 0;
        foreach (var axis in Axes)
        {
            if (!a.Traits.TryGetValue(axis.Id, out int x) || !b.Traits.TryGetValue(axis.Id, out int y)) continue;
            total += axis.Weight * Math.Abs(axis.Complementary ? x + y : x - y);
            weight += axis.Weight;
        }
        return weight == 0 ? 50 : Math.Max(0, 100 - (int)((total * 3 + 2 * weight) / (4 * weight)));
    }

    internal const int FeudThreshold = -75;

    internal static int FirstImpression(Actor a, Actor b, int baseline)
    {
        int fit = Compatibility(a, b);
        // A few people in established households have an old grievance.
        // Ordinary incompatibility alone should never be enough to start a fight.
        if (fit <= 30 && baseline <= -10)
            return Math.Max(-100, FeudThreshold + fit - 30 + baseline + 10);
        return Math.Clamp(baseline + (fit - 50) / 2, -100, 100);
    }

    internal static int Friendship(Actor a, Actor b, int baseline)
    {
        int initiative = Change(a, TraitEffect.Friendship) + Change(b, TraitEffect.Friendship);
        return Math.Clamp(baseline + (Compatibility(a, b) - 50) / 4 + initiative, -100, 100);
    }
}
