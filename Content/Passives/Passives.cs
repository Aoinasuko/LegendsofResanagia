using System.Xml.Linq;

namespace Resanagia;

public partial class Actor
{
    public HashSet<string> Passives = [];
    public bool HeartSpent, WindSpent;
}

public enum PassiveKind { Special, Block, Ward, Stat, Combat, Hit, Retaliate, Kill, Death, Crisis, Pulse }

internal sealed record Passive(string Id, string Name, PassiveKind Kind, bool Random, int Chance, int Proc,
    string Target, int Amount, int Interval, Essence? Effect, string Description, Passive_Behavior? Behavior);

internal static partial class Passives
{
    static readonly Dictionary<string, Passive> catalog = [];
    static Passive[] randomPool = [];
    static int maxRandom;
    public static IEnumerable<Passive> All => catalog.Values;
    public static Passive Of(string id) => catalog[id];
    static readonly HashSet<string> special = ["Deathless", "Undead", "HeadOnly", "Reflect", "Regenerate", "Invisible", "Infrared", "Telepathy", "Bloodless", "Heatproof", "Fur", "Feather", "IronGrip", "Drownproof", "Photosynthesis", "FastMind", "StoneSkin", "SecondWind", "VenomBlood", "SpareHeart", "Manavore"];
    static readonly HashSet<string> combat = ["Rage", "Finisher", "Hunter", "NightFang", "Dayblade", "Ambusher", "Sniper", "Brawler", "Duellist", "Pack", "GiantSlayer", "Skyhunter", "Witchbane", "ToxicFang", "BloodScent", "ArmorPierce", "ShieldBreak", "Cleave", "Maul", "FirstStrike", "CrownGuard", "HeartGuard", "Brace", "Greaves", "ArrowGuard", "DuelGuard", "IronHide", "Elastic", "Aegis", "DeepGuard"];

    public static void Load() => Load(XmlData.Root("Passives.xml", "Passives"));
    internal static void Load(XElement root)
    {
        root.Only("maxRandom");
        int limit = root.Number("maxRandom", 0, 20);
        Dictionary<string, Passive> next = [];
        foreach (var e in root.Elements())
        {
            if (e.Name != "Passive" || e.HasElements) throw e.Error("Passive を指定してください。");
            e.Only("id", "name", "type", "target", "amount", "random", "chance", "proc", "interval", "description", "class");
            string id = e.Required("id"), name = e.Required("name");
            if (id.Any(char.IsWhiteSpace)) throw e.Error("ID には空白を使えません。");
            var kind = e.Choice<PassiveKind>("type");
            var behavior = ModHooks.Bind<Passive_Behavior>(e);
            if (behavior != null && kind != PassiveKind.Special)
                throw e.Error("class を使う能力は Special を指定してください。");
            if ((special.Contains(id) || behavior != null) != (kind == PassiveKind.Special) || combat.Contains(id) != (kind == PassiveKind.Combat))
                throw e.Error($"専用の能力 {id} と type が一致しません。");
            if (e.Attribute("random") == null) throw e.Error("random の指定が必要です。");
            string target = kind is PassiveKind.Special or PassiveKind.Combat ? "" : e.Required("target");
            int amount = kind is PassiveKind.Special or PassiveKind.Combat or PassiveKind.Block ? 0 : e.Number("amount", 1, kind == PassiveKind.Ward ? 20 : 35);
            int interval = kind == PassiveKind.Pulse ? e.Number("interval", 1, 2880) : 0;
            int proc = kind >= PassiveKind.Hit ? e.Number("proc", 1, 100) : 100;
            if (kind == PassiveKind.Ward && !ElementData.Names.Contains(target)) throw e.Error("耐性に未知の属性があります。");
            if (kind == PassiveKind.Stat) _ = e.Choice<Stat>("target");
            Essence? effect = kind is PassiveKind.Block or >= PassiveKind.Hit ? e.Choice<Essence>("target") : null;
            var rule = new Passive(id, name, kind, e.Flag("random"), e.Number("chance", 0, 100), proc, target, amount, interval, effect,
                kind is PassiveKind.Special or PassiveKind.Combat ? e.Required("description") : "", behavior);
            if (!next.TryAdd(id, rule)) throw e.Error($"能力 {id} が重複しています。");
        }
        catalog.Clear();
        foreach (var entry in next) catalog.Add(entry.Key, entry.Value);
        maxRandom = limit;
        randomPool = catalog.Values.Where(p => p.Random && p.Chance > 0).ToArray();
    }

    public static string[] Read(XElement e)
    {
        if (e.Attribute("passives") == null) return [];
        string[] ids = e.Required("passives").Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        if (ids.Distinct().Count() != ids.Length) throw e.Error("同じ能力が重複しています。");
        foreach (string id in ids) if (!catalog.ContainsKey(id)) throw e.Error($"未知の能力 {id}");
        return ids;
    }

    // Use an independent stream for birth traits. A cap after uniform sampling
    // prevents entries near the top of the XML from crowding out the others.
    public static void Roll(Game g, Actor a)
    {
        bool wild = a.Role is Role.Beast or Role.Giant or Role.Demon;
        bool citizen = a.Role is Role.Resident or Role.Recruit or Role.Merchant or Role.Guard or Role.Captive;
        if ((!wild && !citizen) || maxRandom == 0) return;
        var rng = new Random(SharedEffects.Seed(g, "passives", a.Id));
        if (citizen && rng.Next(100) >= 25) return;
        int count = 0, limit = citizen ? 1 : maxRandom;
        var selected = new Passive[limit];
        foreach (var p in randomPool)
        {
            if (citizen && p.Kind is not (PassiveKind.Stat or PassiveKind.Combat or PassiveKind.Ward or PassiveKind.Block)) continue;
            if (a.Passives.Contains(p.Id) || rng.Next(100) >= p.Chance) continue;
            int put = count < limit ? count : rng.Next(count + 1);
            if (put < limit) selected[put] = p;
            count++;
        }
        bool stats = false;
        for (int i = 0; i < Math.Min(count, limit); i++)
        {
            var p = selected[i];
            a.Passives.Add(p.Id);
            if (p.Kind == PassiveKind.Stat) stats = true;
        }
        if (stats) Stats.Refresh(a, true);
    }

    public static string Describe(Actor a) => string.Join("・", a.Passives.Select(id => Of(id).Name));
    public static IEnumerable<string> Details(Actor a) => a.Passives.Select(id => Of(id).Name + "  " + Text(Of(id)));
    internal static string Text(Passive p)
    {
        string label = p.Effect is { } id ? Flora.Label(id) : p.Target;
        string when = p.Kind switch
        {
            PassiveKind.Block => Loc.T("Text.Passives.Text.01", label),
            PassiveKind.Ward => Loc.T("Text.Passives.Text.02", label, p.Amount),
            PassiveKind.Stat => $"{label} +{p.Amount}",
            PassiveKind.Hit => Loc.T("Text.Passives.Text.03"),
            PassiveKind.Retaliate => Loc.T("Text.Passives.Text.04"),
            PassiveKind.Kill => Loc.T("Text.Passives.Text.05"),
            PassiveKind.Death => Loc.T("Text.Passives.Text.06"),
            PassiveKind.Crisis => Loc.T("Text.Passives.Text.07"),
            PassiveKind.Pulse => Loc.T("Text.Passives.Text.08", p.Interval),
            _ => p.Description
        };
        return p.Kind >= PassiveKind.Hit ? $"{when}{label} {p.Amount}（{p.Proc}％）" : when;
    }

    public static bool Blocks(Actor a, Essence effect)
    {
        if (a.Passives.Count == 0) return false;
        if (a.HeadOnly && effect is Essence.InstantDeath or Essence.DeathClock or Essence.EraseSpecies) return true;
        if (effect == Essence.InstantDeath && a.Passives.Contains("Deathless")) return true;
        foreach (var id in a.Passives)
            if (Of(id) is { Kind: PassiveKind.Block } p && p.Effect == effect) return true;
        return false;
    }

    public static int Bonus(Actor a, PassiveKind kind, string target)
    {
        int bonus = 0;
        foreach (var id in a.Passives)
        {
            var p = Of(id);
            if (p.Kind == kind && p.Target == target) bonus += p.Amount;
        }
        return bonus;
    }
}
