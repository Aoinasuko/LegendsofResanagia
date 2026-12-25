namespace Resanagia;

public partial class Actor
{
    public Dictionary<string, int>? ExperienceRemainders;
}

public abstract class Difficulty_Behavior : DefinitionBehavior
{
    public virtual int Experience(Game game, Actor actor, string key, int amount) => amount;
    public virtual int TimePercent(Game game, Actor player, int percent) => percent;
}

internal static class Difficulty
{
    sealed record Preset(int Slots, int FreeGrams, int Penalty, int SkillRate, int StatRate, int Time, Difficulty_Behavior? Handler);
    static Preset active = new(27, 30000, 200, 100, 100, 100, null);
    internal static int Slots => active.Slots;
    internal static int FreeGrams => active.FreeGrams;
    internal static int Penalty => active.Penalty;

    internal static int Experience(Game g, Actor a, string key, int amount, bool stat)
    {
        if (a != g.Player) return amount;
        int rate = stat ? active.StatRate : active.SkillRate;
        long scaled = (long)amount * rate + (a.ExperienceRemainders?.GetValueOrDefault(key) ?? 0);
        int remainder = (int)(scaled % 100);
        if (remainder > 0) (a.ExperienceRemainders ??= [])[key] = remainder;
        else a.ExperienceRemainders?.Remove(key);
        int adjusted = (int)Math.Min(10000000, scaled / 100);
        if (active.Handler is { } b && ModHooks.Enabled(b))
            try { return Math.Clamp(b.Experience(g, a, key, adjusted), 0, 10000000); }
            catch (Exception ex) { ModHooks.Failed(g, b, ex); }
        return adjusted;
    }

    internal static int Time(Game g)
    {
        if (active.Handler is { } b && ModHooks.Enabled(b))
            try { return Math.Clamp(b.TimePercent(g, g.Player, active.Time), 10, 1000); }
            catch (Exception ex) { ModHooks.Failed(g, b, ex); }
        return active.Time;
    }

    internal static void Load() => Load(XmlData.Root("Difficulty.xml", "Difficulty"));

    internal static void Load(System.Xml.Linq.XElement root)
    {
        root.Only("active");
        Dictionary<string, Preset> rows = [];
        foreach (var e in root.Elements())
        {
            e.Only("id", "slots", "freeGrams", "penalty", "skillRate", "statRate", "actionTime", "class");
            if (e.Name != "Preset" || e.HasElements || !rows.TryAdd(e.Required("id"), new(e.Number("slots", 1, 999),
                e.Number("freeGrams", 1, 10000000), e.Number("penalty", 0, 2000), e.Number("skillRate", 0, 1000),
                e.Number("statRate", 0, 1000), e.Number("actionTime", 10, 1000), ModHooks.Bind<Difficulty_Behavior>(e))))
                throw e.Error("難易度の名前か内容が不正です。");
        }
        active = rows.GetValueOrDefault(root.Required("active")) ?? throw root.Error("active に使用する Preset の id を指定してください。");
    }
}
