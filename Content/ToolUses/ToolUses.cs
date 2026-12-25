namespace Resanagia;

public abstract class Tool_Behavior : DefinitionBehavior
{
    public virtual int Score(Game game, Actor worker, Item tool, string task, string? materialId, int score) => score;
    public virtual void OnUsed(Game game, Item tool, string task, int x, int y, int z) { }
}

internal static class ToolUses
{
    sealed record Tool(string[] Uses, int Rate, int Wear, string[] Targets, Tool_Behavior? Handler);
    static readonly Dictionary<string, Tool> tools = [];
    public static bool IsTool(Item i) => i.Kind == Kind.Tool && tools.ContainsKey(i.BaseId);
    public static bool Supports(Item i, string task) => IsTool(i) && tools[i.BaseId].Uses.Contains(task);
    public static int Rate(Item i) => tools.GetValueOrDefault(i.BaseId)?.Rate ?? 100;
    internal static int Score(Game g, Actor worker, Item item, string task, string? material)
    {
        var rule = tools[item.BaseId];
        if (rule.Targets.Length > 0 && (material == null || !rule.Targets.Any(t =>
            t == material || MaterialDefinitions.All[material].Matches(t)))) return 0;
        int score = Fieldwork.ToolRating(item);
        if (rule.Handler is { } b && ModHooks.Enabled(b))
            try { return Math.Clamp(b.Score(g, worker, item, task, material, score), 0, 100000); }
            catch (Exception ex) { ModHooks.Failed(g, b, ex); }
        return score;
    }

    public static void Used(Game g, Item tool, string task, int x, int y, int z)
    {
        tool.Durability = Math.Max(0, tool.Durability - tools[tool.BaseId].Wear);
        if (tools[tool.BaseId].Handler is { } b && ModHooks.Enabled(b))
            try { b.OnUsed(g, tool, task, x, y, z); }
            catch (Exception ex) { ModHooks.Failed(g, b, ex); }
        if (ModHooks.Active) ModHooks.ToolUsed(g, tool, task, x, y, z);
    }

    internal static void Load()
    {
        var root = XmlData.Root("ToolUses.xml", "ToolUses");
        root.Only();
        tools.Clear();
        foreach (var e in root.Elements())
        {
            e.Only("id", "uses", "efficiency", "wear", "targets", "class");
            string id = e.Required("id");
            var uses = e.Required("uses").Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(s => s switch
            {
                "Fell" => Mining.Axe, "Dig" => Mining.Shovel, "Mine" => Mining.Pick,
                _ => throw e.Error($"用途 {s} が不明です。")
            }).ToArray();
            string[] targets = e.Attribute("targets") == null ? [] : e.Required("targets").Split(' ', StringSplitOptions.RemoveEmptyEntries);
            foreach (string target in targets)
                if (!MaterialDefinitions.All.Values.Any(m => m.Id == target || m.Matches(target)))
                    throw e.Error($"対象材質 {target} が不明です。");
            if (e.Name != "Tool" || e.HasElements || ItemDefinitions.All.GetValueOrDefault(id)?.Kind != Kind.Tool ||
                !tools.TryAdd(id, new(uses, e.Number("efficiency", 1, 1000), e.Number("wear", 0, 100), targets, ModHooks.Bind<Tool_Behavior>(e))))
                throw e.Error($"道具 {id} の定義・重複を確認してください。");
        }
    }
}
