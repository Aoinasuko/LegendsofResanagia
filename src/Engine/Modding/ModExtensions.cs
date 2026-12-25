using System.Xml.Linq;

namespace Resanagia;

public abstract partial class GameMod
{
    public virtual void RegisterDefinitions(ModRegistry registry) { }
    public virtual void OnYearStarted(Game game, bool initial) { }
    public virtual void OnYearEnded(Game game, bool initial) { }
    public virtual void OnToolUsed(Game game, Actor user, Item tool, string task, int x, int y, int z) { }
    public virtual void OnDelivery(Game game, Actor merchant, bool opening) { }
}

public sealed class ModRegistry
{
    readonly string owner;
    internal ModRegistry(string id) => owner = id;
    internal bool Closed;
    public void Table(string name, string root, Action<XElement> read)
    {
        ArgumentNullException.ThrowIfNull(read);
        if (Closed || string.IsNullOrEmpty(name) || !char.IsAsciiLetter(name[0]) ||
            !name.All(c => char.IsAsciiLetterOrDigit(c) || c is '.' or '_' or '-') || name.EndsWith('.'))
            throw new InvalidOperationException($"Invalid XML table: {name}");
        System.Xml.XmlConvert.VerifyNCName(root);
        XmlDefinitions.Register(owner, name + ".xml", root, read);
    }
}

internal static partial class ModHooks
{
    internal static void RegisterTables()
    {
        foreach (var mod in mods)
        {
            var registry = new ModRegistry(mod.Id);
            try { mod.RegisterDefinitions(registry); }
            catch (Exception ex) { throw new InvalidDataException($"MOD {mod.Id} / {ex.GetBaseException().Message}"); }
            finally { registry.Closed = true; }
        }
    }

    public static void Year(Game game, bool initial, bool start) =>
        Notify(game, (m, g) => { if (start) m.OnYearStarted(g, initial); else m.OnYearEnded(g, initial); });

    public static void ToolUsed(Game game, Item tool, string task, int x, int y, int z) =>
        Notify(game, (m, g) => m.OnToolUsed(g, g.Player, tool, task, x, y, z));

    public static void Delivery(Game game, Actor merchant, bool opening) =>
        Notify(game, (m, g) => m.OnDelivery(g, merchant, opening));
}

public static partial class ModApi
{
    // Separate streams prevent content changes in one mod from disturbing other rolls.
    public static Random RandomFor(Game game, string key, int subjectId, long occurrence)
    {
        uint hash = 2166136261;
        void Add(uint n) => hash = unchecked((hash ^ n) * 16777619);
        Add((uint)game.Seed);
        foreach (char c in key) Add(c);
        Add((uint)subjectId);
        Add((uint)occurrence);
        Add((uint)(occurrence >> 32));
        return new Random((int)hash);
    }

    public static XElement ReadDefinitions(string table) => XmlDefinitions.Copy(table + ".xml");
}

public partial class Game
{
    public string[] NumericDefinitions = [];
    internal static string[] CurrentDefinitions() => BiomeData.All.Select(b => "biome/" + b.Id)
        .Concat(StructureCatalog.SaveKeys).Concat(Strongholds.SaveKeys).ToArray();
}
