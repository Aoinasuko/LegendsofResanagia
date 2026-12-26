namespace Resanagia;

internal static class CombatExtensions
{
    internal static void Load()
    {
        FixedFormulas.Load();
        TrapDefinitions.Load(XmlData.Root("Traps.xml", "Traps"));
        SpawnRules.Load(XmlData.Root("Spawns.xml", "Spawns"));
        foreach (var design in StructureCatalog.Forms)
            foreach (string guard in design.Guards)
                if (!CreatureDefinitions.Monsters.Any(m => m.Name == guard && !m.Boss && !m.Named && !SpawnRules.Managed.Contains(m)))
                    throw new InvalidDataException($"横穴「{design.Id}」の住人「{guard}」に通常の敵を指定してください。");
        Strongholds.Load(XmlData.Root("Strongholds.xml", "Strongholds"));
        NpcActions.Load(XmlData.Root("NpcActions.xml", "NpcActions"));
        CombatRules.Load(XmlData.Root("CombatRules.xml", "CombatRules"));
    }
}

public sealed record StrikeContext(Actor? Attacker, Actor Target, Item? Weapon, Item? Arrow, int Part, string Element)
{
    // Empty for damage that does not come from a weapon or natural attack.
    public string MethodId { get; init; } = "";
    public int ArtId { get; init; }
}
public enum CombatStat { Aim, Dodge, Attack, Armor, Resistance }

public abstract class Combat_Behavior : DefinitionBehavior
{
    public virtual int Modify(Game game, StrikeContext strike, CombatStat stat, int current) => current;
}

public abstract partial class GameMod
{
    public virtual void OnStrikeResolved(Game game, StrikeContext strike, bool hit, int lostHp) { }
}

public partial class Game
{
    internal bool InCombatRule;
}

internal static partial class ModHooks
{
    internal static void Strike(Game g, StrikeContext strike, bool hit, int lostHp)
    {
        if (!Active || g.InCombatRule) return;
        g.InCombatRule = true;
        try { Notify(g, (m, game) => m.OnStrikeResolved(game, strike, hit, lostHp)); }
        finally { g.InCombatRule = false; }
    }
}

internal static class CombatRules
{
    internal sealed record Rule(CombatStat Stat, string? Species, string? Passive, string? Item, string? Element,
        bool? Ranged, int Chance, int Add, int Percent, int Min, int Max, Combat_Behavior? Handler);
    static readonly List<Rule> rules = [];
    internal static bool Active => rules.Count != 0;
    internal static void Load(System.Xml.Linq.XElement root)
    {
        root.Only();
        rules.Clear();
        HashSet<string> seen = [];
        foreach (var e in root.Elements())
        {
            e.Only("id", "stat", "species", "passive", "item", "element", "ranged", "chance", "add", "percent", "min", "max", "class");
            var stat = e.Choice<CombatStat>("stat");
            string? passive = (string?)e.Attribute("passive"), item = (string?)e.Attribute("item"), element = (string?)e.Attribute("element");
            if (e.Name != "Rule" || e.HasElements || !seen.Add(e.Required("id")) ||
                passive != null && !ModApi.Passives.Contains(passive) ||
                item != null && !ItemDefinitions.All.ContainsKey(item) || element != null && !ElementData.Names.Contains(element))
                throw e.Error("戦闘補正の重複・参照先を確認してください。");
            int min = e.IntOr("min", -100000, -100000, 100000);
            rules.Add(new(stat, (string?)e.Attribute("species"), passive, item, element,
                e.Attribute("ranged") == null ? null : e.Flag("ranged"), e.IntOr("chance", 100, 0, 100),
                e.IntOr("add", 0, -100000, 100000), e.IntOr("percent", 100, 0, 1000), min,
                e.IntOr("max", 100000, min, 100000), ModHooks.Bind<Combat_Behavior>(e)));
        }
    }

    internal static int Modify(Game g, StrikeContext context, CombatStat stat, int value)
    {
        var actor = stat is CombatStat.Aim or CombatStat.Attack ? context.Attacker : context.Target;
        if (actor == null || g.InCombatRule) return value;
        g.InCombatRule = true;
        try
        {
            foreach (var rule in rules)
            {
                if (stat != rule.Stat || rule.Element != null && rule.Element != context.Element ||
                    rule.Species != null && rule.Species != actor.Species && rule.Species != CreatureDefinitions.RaceOf(actor.Species) ||
                    rule.Passive != null && !actor.Passives.Contains(rule.Passive) ||
                    rule.Ranged != null && rule.Ranged != (context.Arrow != null) ||
                    rule.Item != null && !Society.Equipped(actor).Any(i => i.Durability > 0 && i.BaseId == rule.Item) ||
                    rule.Chance < 100 && g.Roll(100) >= rule.Chance) continue;
                value = (value + rule.Add) * rule.Percent / 100;
                if (rule.Handler is { } handler && ModHooks.Enabled(handler))
                {
                    try { value = handler.Modify(g, context, stat, value); }
                    catch (Exception ex) { ModHooks.Failed(g, handler, ex); }
                }
                value = Math.Clamp(value, rule.Min, rule.Max);
            }
            return stat == CombatStat.Resistance ? Math.Clamp(value, -20, 20) : value;
        }
        finally { g.InCombatRule = false; }
    }
}
