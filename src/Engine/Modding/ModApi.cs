using System.Text.Json.Serialization;
using System.Xml.Linq;

namespace Resanagia;

// One instance per active mod entry point, for the lifetime of the process.
public abstract partial class GameMod
{
    public string Id { get; internal set; } = "";
    public string Directory { get; internal set; } = "";
    public virtual void OnDefinitionsLoaded() { }
    public virtual void OnWorldCreated(Game game) { }
    public virtual void OnHeroStarted(Game game) { }
    public virtual void OnSaving(Game game) { }
    public virtual void OnLoaded(Game game) { }
    public virtual void OnTurnStarted(Game game) { }
    public virtual void OnTurnEnded(Game game) { }
    public virtual void OnDayStarted(Game game) { }
    public virtual void OnDamage(Game game, Actor? attacker, Actor target, int bodyIndex, ref int damage) { }
    public virtual void OnDeath(Game game, Actor? killer, Actor target) { }
    public virtual void OnItemUsed(Game game, Actor user, Item item) { }
    public virtual void OnEffect(Game game, Actor? source, Actor target, string effectId, ref int power) { }
}

// One instance per XML definition. Store per-instance state on Game, Actor or Item.
public abstract class DefinitionBehavior
{
    public string Id { get; internal set; } = "";
    public virtual void Configure(XElement definition) { }
}

public abstract class Passive_Behavior : DefinitionBehavior
{
    public virtual void OnTick(Game game, Actor owner) { }
    public virtual void OnTrigger(Game game, Actor owner, PassiveKind trigger, Actor recipient) { }
}

public abstract class Item_Behavior : DefinitionBehavior
{
    public virtual void OnCreated(Game game, Item item) { }
    public virtual void OnCopied(Game game, Item item, int originalId) { }
    public virtual void OnEquipped(Game game, Actor wearer, Item item, WearSlot slot) { }
    public virtual void OnUnequipped(Game game, Actor wearer, Item item, WearSlot slot) { }
}

public enum UseResult { Cancel, Keep, Consume }

public abstract class Item_Usable : Item_Behavior
{
    public abstract UseResult OnUse(Game game, Actor user, Item item);
    public virtual int NpcScore(Game game, Actor user, Actor? foe, Item item) => 0;
    public virtual UseResult OnNpcUse(Game game, Actor user, Actor? foe, Item item) => OnUse(game, user, item);
}

public abstract class Effect_Behavior : DefinitionBehavior
{
    public abstract void Apply(Game game, Actor target, int power, Actor? source, bool magic, int seed);
}

public static partial class ModApi
{
    public const int Version = 1;
    public static IEnumerable<string> Items => ItemDefinitions.All.Keys;
    public static IEnumerable<string> Passives => Resanagia.Passives.All.Select(p => p.Id);
    public static IEnumerable<string> Effects => SharedEffects.Pool.Select(SharedEffects.Key);
    public static bool AllowsEffect(string id, EffectSource source) => source != 0 &&
        SharedEffects.TryResolve(id, out var effect) && SharedEffects.Allows(effect, source);

    public static string ItemName(string id) => ItemDefinitions.All[id].Name;
    public static string PassiveName(string id) => Resanagia.Passives.Of(id).Name;
    public static string EffectName(string id) => Flora.Label(Effect(id));

    public static Item CreateItem(Game game, string id, string? materialId = null)
    {
        var def = ItemDefinitions.All[id];
        if (materialId == null && (def.Materials.Length == 1 || def.Kind == Kind.Wand))
            return ItemDefinitions.Supply(game, id);
        var material = materialId == null ? def.Materials[0] : def.Materials.FirstOrDefault(m => m.Id == materialId)
            ?? throw new ArgumentException($"{id} / {materialId}", nameof(materialId));
        if (def.Kind == Kind.Wand)
            return Wands.Make(game, new Random(game.Roll(int.MaxValue)), design: def with { Materials = [material] });
        return def.Create(game, material);
    }

    // Null means the base item sets the price for this medium.
    public static int? EffectBasePrice(string id, EffectSource source, int power, Shape? shape = null) =>
        EffectPrices.Value(Effect(id), source, power, shape);

    public static void ApplyEffect(Game game, Actor target, string id, int power, Actor? source = null,
        bool magic = false, int seed = 0) => Flora.Apply(game, target, Effect(id), power, source, magic, seed);

    public static Essence Effect(string id) => SharedEffects.TryResolve(id, out var effect)
        ? effect : throw new KeyNotFoundException(id);

    public static void Damage(Game game, Actor target, int bodyIndex, int amount, string cause,
        Actor? source = null, bool impact = true)
    {
        if ((uint)bodyIndex >= target.Hp.Length) throw new ArgumentOutOfRangeException(nameof(bodyIndex));
        Sim.BodyHit(game, source, target, bodyIndex, amount, cause, impact: impact);
    }

    public static bool GrantPassive(Actor owner, string id)
    {
        var definition = Resanagia.Passives.Of(id);
        // A handler may grant a trait during OnTick or OnTrigger. The current
        // dispatch must finish iterating the original set without invalidation.
        if (owner.Passives.Contains(id)) return false;
        owner.Passives = new(owner.Passives) { id };
        if (definition.Kind == PassiveKind.Stat) Stats.Refresh(owner);
        return true;
    }

    public static bool RemovePassive(Actor owner, string id)
    {
        var definition = Resanagia.Passives.Of(id);
        if (!owner.Passives.Contains(id)) return false;
        owner.Passives = new(owner.Passives);
        owner.Passives.Remove(id);
        if (definition.Kind == PassiveKind.Stat) Stats.Refresh(owner);
        return true;
    }
}

public partial class Game
{
    internal bool InDamageHook;

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public Dictionary<string, string>? ModData;
}

public partial class Actor
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public Dictionary<string, string>? ModData;
}

public partial class Item
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public Dictionary<string, string>? ModData;
}
