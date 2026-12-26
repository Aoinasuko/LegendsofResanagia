using System.Xml.Linq;

namespace Resanagia;

public abstract class Trap_Behavior : DefinitionBehavior
{
    public virtual void Trigger(Game game, Actor victim, Trap trap) { }
    public virtual void Disarmed(Game game, Actor user, Trap trap) { }
}

internal static class TrapDefinitions
{
    internal enum Placement { Both, Floor, Box }
    internal enum Mechanism { Cut, Impact, Acid, Pit, EquipmentCurse, SpellBurst }
    internal sealed record Rule(string Id, string Name, string Info, string Message, Placement Location, int Weight,
        int MinZ, int MaxZ, int Search, int Disarm, int Bonus, bool Magic, Mechanism? Action, string? Attack,
        Essence? Effect, Trap_Behavior? Handler);

    internal static readonly Dictionary<string, Rule> All = [];
    internal static int FloorChance, BoxChance, DoorChance, Radius, DoorDifficulty;
    internal static bool FirstFloor;
    internal static void Load(XElement root)
    {
        root.Only("floorChance", "boxChance", "doorChance", "firstFloor", "radius", "doorDifficulty");
        FloorChance = root.Number("floorChance", 0, 100);
        BoxChance = root.Number("boxChance", 0, 100);
        DoorChance = root.Number("doorChance", 0, 100);
        FirstFloor = root.Flag("firstFloor");
        Radius = root.Number("radius", 1, 10);
        DoorDifficulty = root.Number("doorDifficulty", 0, 100);
        All.Clear();
        foreach (var e in root.Elements())
        {
            if (e.Name != "Trap" || e.HasElements) throw e.Error("Trap を指定してください。");
            e.Only("id", "name", "info", "message", "placement", "weight", "minZ", "maxZ", "search", "disarm",
                "bonus", "magic", "kind", "attack", "effect", "class");
            string id = e.Required("id");
            bool native = Enum.TryParse<TrapKind>(id, out var k) && Enum.IsDefined(k) && k.ToString() == id;
            string Label(string key, int index) => native && e.Attribute(key) == null ?
                Loc.T($"Text.Traps.Type.{(int)k * 2 + index:00}") : Loc.Xml("Traps", id, key, e.Required(key));
            string message = (string?)e.Attribute("message") ?? "Traps.Trigger";
            if (!Loc.Keys.TryGetValue(message, out var template) ||
                System.Text.CompositeFormat.Parse(template).MinimumArgumentCount > 1)
                throw e.Error($"発動メッセージ {message} のキー・引数を確認してください。");
            int minZ = e.IntOr("minZ", Game.MinZ, Game.MinZ, Game.MaxZ);
            string? attack = (string?)e.Attribute("attack");
            var handler = ModHooks.Bind<Trap_Behavior>(e);
            int n = e.Attributes().Count(a => a.Name.LocalName is "kind" or "attack" or "effect");
            if (n > 1 || n == 0 && handler == null || attack != null && !ElementData.Attacks.ContainsKey(attack))
                throw e.Error("kind、attack、effect から一つか、class を指定してください。");
            if (!All.TryAdd(id, new(id, Label("name", 1), Label("info", 2), message,
                e.Attribute("placement") == null ? Placement.Both : e.Choice<Placement>("placement"),
                e.Number("weight", 0, 10000), minZ, e.IntOr("maxZ", Game.MaxZ, minZ, Game.MaxZ),
                e.IntOr("search", 0, -100, 100), e.IntOr("disarm", 0, -100, 100),
                e.IntOr("bonus", 0, -100, 100), e.Flag("magic"),
                e.Attribute("kind") == null ? null : e.Choice<Mechanism>("kind"), attack,
                e.Attribute("effect") == null ? null : e.Choice<Essence>("effect"), handler)))
                throw e.Error($"罠 ID が重複しています。{id}");
        }
        foreach (string id in Enum.GetNames<TrapKind>())
            if (!All.ContainsKey(id)) throw root.Error($"標準の罠 {id} が必要です。抽選から外す場合は weight=0 にします。");
    }

    internal static Trap? Roll(uint sample, int z, Placement location, Game? world = null, bool pit = false)
    {
        bool Eligible(Rule r) => z >= r.MinZ && z <= r.MaxZ && (r.Location == location || r.Location == Placement.Both) &&
            (r.Action != Mechanism.Pit || pit && location == Placement.Floor) &&
            (r.Action != Mechanism.SpellBurst || world != null);
        int total = All.Values.Where(Eligible).Sum(r => r.Weight);
        if (total == 0) return null;
        int roll = (int)(sample % (uint)total);
        var r = All.Values.First(rule => Eligible(rule) && (roll -= rule.Weight) < 0);
        Formula? spell = null;
        if (r.Action == Mechanism.SpellBurst)
        {
            // A burst has no lingering field. Only inscribe a spell whose
            // harmful components can take effect on impact.
            var choices = Discipline.Spells(world!).Where(f => f.Offensive &&
                f.Effects.All(d => d.When != Trigger.滞在) &&
                f.Effects.Any(d => d.When == Trigger.接触 && Discipline.Harmful(d.Effect))).ToArray();
            if (choices.Length == 0) return Roll(sample, z, location, null, pit);
            spell = choices[(sample >> 5) % choices.Length];
        }
        return new() { Id = r.Id, Power = Math.Max(1, 5 + (int)(sample >> 8) % 4 + Math.Min(5, Math.Abs(z) / 8) + r.Bonus),
            Spell = spell };
    }

    internal static void Notify(Game game, Actor victim, Trap trap, bool triggered)
    {
        if (trap.Rule.Handler is not { } handler || !ModHooks.Enabled(handler)) return;
        try
        {
            if (triggered) handler.Trigger(game, victim, trap);
            else handler.Disarmed(game, victim, trap);
        }
        catch (Exception error) { ModHooks.Failed(game, handler, error); }
    }
}
