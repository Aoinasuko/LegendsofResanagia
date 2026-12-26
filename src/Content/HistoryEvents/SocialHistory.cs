using System.Xml.Linq;

namespace Resanagia;

public abstract class HistoryEvent_Behavior : DefinitionBehavior
{
    public virtual bool Eligible(Game game, Site candidate, bool initial) => true;
    public virtual void Occurred(Game game, Site site, Chronicle record, Item? relic, bool initial) { }
    public virtual bool CanBless(Game game, Actor owner, Item relic) => true;
    public virtual void Bless(Game game, Actor owner, Item relic) { }
}

public partial class Game
{
    public Dictionary<string, int> EventTotals = [];
    public Dictionary<string, int> EventYears = [];
}

public partial class Item
{
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public string? OriginEvent;
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public long LastBlessing;
}

internal static class SocialHistory
{
    internal enum Trigger { Tick, Drink, Store }
    internal sealed record Event(string Id, string Story, SiteKind? Site, string? Polity, int First, int Last, int Chance,
        int Interval, int Limit, string? Item, string? Wonder, int BlessEvery, string? Effect, int Power,
        Trigger BlessOn, HistoryEvent_Behavior? Handler);

    internal static readonly List<Event> Rules = [];

    internal static void Load()
    {
        var root = XmlData.Root("HistoryEvents.xml", "HistoryEvents");
        root.Only();
        Rules.Clear();
        foreach (var e in root.Elements())
        {
            var ev = Read(e);
            if (Rules.Any(r => r.Id == ev.Id)) throw e.Error($"事件 {ev.Id} が重複しています。");
            Rules.Add(ev);
        }
    }

    internal static Event Read(XElement e)
    {
        e.Only("id", "story", "site", "polity", "first", "last", "chance", "interval", "limit", "item", "wonder",
            "blessEvery", "blessOn", "effect", "power", "class");
        string id = e.Required("id");
        string? item = e.IfPresent("item"), wonder = e.IfPresent("wonder"), effect = e.IfPresent("effect");
        int first = e.IntOr("first", 1, 1, 1000000);
        var trigger = e.Optional<Trigger>("blessOn") ?? Trigger.Tick;
        int blessEvery = e.IntOr("blessEvery", trigger == Trigger.Tick ? 0 : 1, 1, 100000);
        var handler = ModHooks.Bind<HistoryEvent_Behavior>(e);
        var plan = wonder == null ? null : Wonders.Plans(wonder).FirstOrDefault();
        if (e.Name != "Event" || e.HasElements ||
            item != null && (wonder != null || !ItemDefinitions.All.TryGetValue(item, out var def) ||
                def.Kind is not (Kind.Weapon or Kind.Armor)) ||
            wonder != null && (plan == null || plan.AncientOnly) ||
            trigger == Trigger.Store && plan?.Basis.Kind != Kind.Container ||
            trigger == Trigger.Drink && plan?.Basis.Kind != Kind.Potion ||
            effect != null && (!SharedEffects.TryResolve(effect, out _) || blessEvery == 0) ||
            blessEvery != 0 && (item == null && wonder == null || effect == null && handler == null))
            throw e.Error($"事件 {id} の品目・恩恵・発動間隔を確認してください。");
        return new(id, Loc.Xml("HistoryEvents", id, "story", e.Required("story")), e.Optional<SiteKind>("site"),
            e.IfPresent("polity"), first, e.IntOr("last", 1000000, first, 1000000), e.Number("chance", 0, 100),
            e.IntOr("interval", 1, 1, 1000000), e.IntOr("limit", 1, 1, item != null || wonder != null ? 1 : 1000000),
            item, wonder, blessEvery, effect, e.IntOr("power", 1, 1, 999), trigger, handler);
    }

    internal static void Year(Game g, bool initial)
    {
        foreach (var e in Rules)
        {
            if (g.Year < e.First || g.Year > e.Last || g.EventTotals.GetValueOrDefault(e.Id) >= e.Limit ||
                g.EventYears.TryGetValue(e.Id, out int last) && g.Year - last < e.Interval ||
                e.Wonder != null && Wonders.Made(g, e.Wonder)) continue;
            var random = ModApi.RandomFor(g, "HistoryEvent." + e.Id, 0, g.Year);
            if (random.Next(100) >= e.Chance) continue;
            var sites = g.Sites.Where(t => !t.IsFlasia && (e.Site == null ? t.IsTown : t.Kind == e.Site) &&
                t.Founded <= g.Year && (e.Polity == null || e.Polity == SocietyExtensions.Polity(g, t)) &&
                (e.Handler == null || SocietyExtensions.Call(g, e.Handler, () => e.Handler.Eligible(g, t, initial), false))).ToArray();
            if (sites.Length == 0) continue;
            Site site = sites[random.Next(sites.Length)];
            Item? relic = null;
            var state = g.State;
            try
            {
                // Isolate relic creation and the local witnesses from the world generation rolls.
                g.State = (uint)random.Next() | 1u;
                if (e.Item != null || e.Wonder != null)
                {
                    relic = Society.EventRelic(g, e, site);
                    if (relic == null) continue;
                }
                string story = e.Story.Replace("{site}", site.Name)
                    .Replace("{nation}", g.Nations.Find(n => n.Id == site.NationId)?.Name ?? site.Name)
                    .Replace("{year}", g.Year.ToString()).Replace("{item}", relic?.Name ?? "");
                if (relic != null)
                {
                    relic.Origin = story;
                    if (!initial) Society.ReportEventRelic(g, site);
                }
                var record = new Chronicle(g.Year, story, site.Id, relic?.Id ?? 0);
                g.History.Add(record);
                g.EventTotals[e.Id] = g.EventTotals.GetValueOrDefault(e.Id) + 1;
                g.EventYears[e.Id] = g.Year;
                if (e.Handler != null)
                    SocietyExtensions.Call(g, e.Handler, () => { e.Handler.Occurred(g, site, record, relic, initial); return true; }, false);
            }
            finally { g.State = state; }
        }
    }

    internal static void Tick(Game g)
    {
        if (Rules.Count == 0 || g.EventTotals.Count == 0) return;
        var actor = g.Player;
        foreach (var item in actor.Bag.Concat(Society.Equipped(actor)).Where(i => i.OriginEvent != null).Distinct().ToArray())
            Bless(g, item, Trigger.Tick);
    }

    internal static void Bless(Game g, Item item, Trigger trigger)
    {
        var actor = g.Player;
        if (item.OriginEvent == null || !actor.Alive || !item.Identified || Markets.Unpaid(item) || item.WonderPaused) return;
        var e = Rules.Find(r => r.Id == item.OriginEvent);
        if (e == null || e.BlessOn != trigger || e.BlessEvery == 0 ||
            trigger == Trigger.Tick && g.Turn % e.BlessEvery != 0 ||
            item.LastBlessing >= 0 && g.Turn - item.LastBlessing < e.BlessEvery) return;
        if (e.Handler != null && !SocietyExtensions.Call(g, e.Handler, () => e.Handler.CanBless(g, actor, item), false)) return;
        item.LastBlessing = g.Turn;
        if (e.Effect != null) ModApi.ApplyEffect(g, actor, e.Effect, e.Power, actor, true);
        if (e.Handler != null) SocietyExtensions.Call(g, e.Handler, () => { e.Handler.Bless(g, actor, item); return true; }, false);
    }
}

public static partial class Society
{
    internal static Item? EventRelic(Game g, SocialHistory.Event ev, Site site)
    {
        int z = site.EndZ;
        var spots = Spaces(g, site, z).Where(s => g.At(s.X, s.Y, z).SiteId == site.Id &&
            g.At(s.X, s.Y, z).ShelfId == 0 && g.Occupant(s.X, s.Y, z) == null).ToArray();
        if (spots.Length == 0) return null;
        var spot = g.Pick(spots);
        if (ev.Wonder != null && Wonders.Made(g, ev.Wonder)) return null;
        var item = ev.Wonder == null ? DesignUnique(g, ev.Item!, g.Year) : Wonders.Create(g, g.Pick(Wonders.Plans(ev.Wonder)), g.Year);
        if (ev.Wonder != null) g.MadeWonders.Add(item.WonderId);
        item.OriginEvent = ev.Id;
        item.LastBlessing = -1;
        item.Identified = g.Roll(4) == 0;
        ItemLevels.Apply(item, site.BoundLevel(ItemLevels.Floor(site.Difficulty + Math.Abs(z)) + 20));
        Put(g, item, spot.X, spot.Y, z);
        return item;
    }

    internal static void ReportEventRelic(Game game, Site site)
    {
        int start = game.Rumors.Count;
        if (start == 0) return;
        RecordLegends(game, site);
        foreach (var town in game.Sites.Where(t => t.IsTown)) AssignKnowledge(game, town, start);
        InformWizards(game);
    }
}
