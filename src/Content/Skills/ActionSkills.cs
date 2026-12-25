namespace Resanagia;

public static partial class ModApi
{
    /// <summary>Action IDs (without the Action: prefix) in the active Skills.xml.</summary>
    public static IEnumerable<string> ActionSkills =>
        SkillDefinitions.All.Where(s => s.Kind == SkillKind.Action).Select(s => s.Id);

    public static int ActionChance(Game g, Actor actor, string id, int baseChance) =>
        SkillDefinitions.Action(id).Chance(g, actor, baseChance);
    public static int ActionSkillLevel(Actor actor, string id) => SkillDefinitions.Action(id).Level(actor);

    /// <summary>One practice event, including inherited aptitude and attached techniques.</summary>
    public static void PracticeAction(Game game, Actor actor, string id) => SkillDefinitions.Action(id).Practice(game, actor);
}
