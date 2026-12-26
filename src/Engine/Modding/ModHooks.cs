using System.Reflection;
using System.Runtime.Loader;
using System.Xml.Linq;

namespace Resanagia;

internal static partial class ModHooks
{
    // All mods share the host API, even in a single-file build. Each pack gets
    // its own private assembly dependencies. This is not a security sandbox.
    sealed class PackContext(string id, string folder) : AssemblyLoadContext(id, isCollectible: true)
    {
        protected override Assembly? Load(AssemblyName name)
        {
            var host = typeof(GameMod).Assembly;
            if (name.Name == host.GetName().Name) return host;
            if (name.Name == null || Path.GetFileName(name.Name) != name.Name) return null;
            string file = Path.Combine(folder, name.Name + ".dll");
            return File.Exists(file) ? LoadFromAssemblyPath(file) : null;
        }
    }

    static readonly Dictionary<string, Type> types = new(StringComparer.Ordinal);
    static readonly List<PackContext> contexts = [];
    static readonly List<GameMod> mods = [];
    static readonly HashSet<object> disabled = new(ReferenceEqualityComparer.Instance);
    internal static bool Active => mods.Count != 0;
    internal static bool Enabled(object behavior) => !disabled.Contains(behavior);

    static void Register(Type type)
    {
        if (!types.TryAdd(type.FullName!, type))
            throw new InvalidDataException($"MODクラスの名前が重複しています。{type.FullName}");
    }

    public static void Load()
    {
        mods.Clear();
        types.Clear();
        disabled.Clear();
        foreach (var old in contexts) old.Unload();
        contexts.Clear();
        Register(typeof(Item_Torch));
        Register(typeof(Item_Hoe));
        Register(typeof(Faith_Strife));
        Register(typeof(Faith_Magic));
        Register(typeof(Faith_Skill));
        Register(typeof(Faith_Harvest));
        Register(typeof(Request_Courier));
        Register(typeof(Request_Expedition));
        Register(typeof(Request_Flasia));
        Register(typeof(Item_Expedition));
        Register(typeof(Effect_Regrow));
        Register(typeof(Effect_Enhance));
        Register(typeof(Effect_Charm));
        Register(typeof(Effect_Hallucination));
        Register(typeof(Passive_Regenerate));
        Register(typeof(Passive_FastMind));
        foreach (var pack in ContentPacks.Ordered)
        {
            if (pack.IsCore || !pack.AllowCode) continue;
            string folder = Path.Combine(pack.Directory, "Assemblies");
            if (!Directory.Exists(folder)) continue;
            var context = new PackContext(pack.Id, folder);
            contexts.Add(context);
            foreach (string file in Directory.EnumerateFiles(folder, "*.dll").Order(StringComparer.Ordinal))
            {
                try
                {
                    var name = AssemblyName.GetAssemblyName(file);
                    if (name.Name == typeof(GameMod).Assembly.GetName().Name)
                        throw new InvalidDataException("ゲーム本体のアセンブリを同梱できません。");
                    var library = context.LoadFromAssemblyPath(file);
                    foreach (var type in library.GetExportedTypes().OrderBy(t => t.FullName, StringComparer.Ordinal))
                    {
                        if (type.IsAbstract || type.ContainsGenericParameters) continue;
                        if (typeof(DefinitionBehavior).IsAssignableFrom(type)) Register(type);
                        if (!typeof(GameMod).IsAssignableFrom(type)) continue;
                        var instance = (GameMod)Activator.CreateInstance(type)!;
                        instance.Id = pack.Id;
                        instance.Directory = pack.Directory;
                        mods.Add(instance);
                    }
                }
                catch (Exception ex)
                {
                    throw new InvalidDataException($"MOD {pack.Id} / {Path.GetFileName(file)} / {ex.GetBaseException().Message}");
                }
            }
        }
    }

    public static T? Bind<T>(XElement e) where T : DefinitionBehavior
    {
        if (e.Attribute("class") == null) return null;
        string name = e.Required("class");
        if (!types.TryGetValue(name, out var type) || !typeof(T).IsAssignableFrom(type))
            throw e.Error($"クラス {name} は {typeof(T).Name} として使用できません。DLLと許可設定を確認してください。");
        try
        {
            var instance = (T)Activator.CreateInstance(type)!;
            instance.Id = e.Required("id");
            instance.Configure(XmlDefinitions.WithSettings(e));
            return instance;
        }
        catch (Exception ex) { throw e.Error($"{name} / {ex.GetBaseException().Message}"); }
    }

    public static void Ready()
    {
        foreach (var mod in mods)
        {
            try { mod.OnDefinitionsLoaded(); }
            catch (Exception ex) { throw new InvalidDataException($"MOD {mod.Id} / {ex.GetBaseException().Message}"); }
        }
    }

    internal static void Failed(Game g, object handler, Exception ex)
    {
        if (!disabled.Add(handler)) return;
        g.Log(Loc.T("Mod.Handler.Disabled", handler.GetType().FullName, ex.GetBaseException().Message));
    }

    static void Notify(Game game, Action<GameMod, Game> call)
    {
        foreach (var mod in mods)
        {
            if (!Enabled(mod)) continue;
            try { call(mod, game); }
            catch (Exception ex) { Failed(game, mod, ex); }
        }
    }

    public static void WorldCreated(Game g) => Notify(g, static (m, world) => m.OnWorldCreated(world));
    public static void HeroStarted(Game g) => Notify(g, static (m, world) => m.OnHeroStarted(world));
    public static void Saving(Game g) => Notify(g, static (m, world) => m.OnSaving(world));
    public static void Loaded(Game g) => Notify(g, static (m, world) => m.OnLoaded(world));
    public static void Start(Game g) => Notify(g, static (m, world) => m.OnTurnStarted(world));
    public static void End(Game g) => Notify(g, static (m, world) => m.OnTurnEnded(world));
    public static void Day(Game g) => Notify(g, static (m, world) => m.OnDayStarted(world));

    public static void Damage(Game g, Actor? attacker, Actor target, int index, ref int damage)
    {
        if (g.InDamageHook) return;
        g.InDamageHook = true;
        try
        {
            foreach (var mod in mods)
            {
                if (!Enabled(mod)) continue;
                int next = damage;
                try { mod.OnDamage(g, attacker, target, index, ref next); damage = Math.Max(0, next); }
                catch (Exception ex) { Failed(g, mod, ex); }
            }
        }
        finally { g.InDamageHook = false; }
    }

    public static void Death(Game g, Actor? killer, Actor target) =>
        Notify(g, (m, world) => m.OnDeath(world, killer, target));

    public static void Used(Game g, Actor user, Item item) =>
        Notify(g, (m, world) => m.OnItemUsed(world, user, item));

    public static bool Use(Game g, Actor user, Item item, Item_Usable handler, Actor? foe = null)
    {
        if (!Enabled(handler) || item.Durability <= 0) return false;
        try
        {
            var result = user == g.Player ? handler.OnUse(g, user, item) : handler.OnNpcUse(g, user, foe, item);
            if (result == UseResult.Consume) user.Bag.Remove(item);
            return result is UseResult.Consume or UseResult.Keep;
        }
        catch (Exception ex) { Failed(g, handler, ex); return false; }
    }

    public static void Effect(Game g, Actor? source, Actor target, Essence effect, ref int power)
    {
        foreach (var mod in mods)
        {
            if (!Enabled(mod)) continue;
            int next = power;
            try { mod.OnEffect(g, source, target, SharedEffects.Key(effect), ref next); power = Math.Max(0, next); }
            catch (Exception ex) { Failed(g, mod, ex); }
        }
    }

    public static void Equipment(Game g, Actor wearer, Item item, WearSlot slot, bool equipped)
    {
        if (ItemDefinitions.Behavior(item) is not { } behavior || !Enabled(behavior)) return;
        try
        {
            if (equipped) behavior.OnEquipped(g, wearer, item, slot);
            else behavior.OnUnequipped(g, wearer, item, slot);
        }
        catch (Exception ex) { Failed(g, behavior, ex); }
    }
}
