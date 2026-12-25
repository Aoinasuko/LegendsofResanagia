using System.Xml.Linq;

namespace Resanagia;

public enum TradeEvent { Purchase, Sale, CaravanPurchase, CaravanSale }
public enum JusticeEvent { Raid, WitnessFled, Testified, Reported, Warrant, Pardon, Contraband }

public abstract partial class GameMod
{
    public virtual void OnTrade(Game game, Actor customer, Actor merchant, Item item, TradeEvent kind) { }
    public virtual void OnErrandChanged(Game game, Errand request) { }
    public virtual void OnJustice(Game game, JusticeEvent stage, Site town, int heroId, int witnessId) { }
    public virtual void OnBondChanged(Game game, Actor first, Actor second, int before, int after) { }
    public virtual void OnMarriage(Game game, Actor first, Actor second, int year) { }
    public virtual void OnBirth(Game game, Actor child, Actor mother, Actor? father, int year) { }
    public virtual void OnAccession(Game game, Nation nation, Ruler? former, Ruler current) { }
    public virtual void OnInformationBought(Game game, Actor informant, string topic, int price) { }
}

internal static partial class ModHooks
{
    internal static void Traded(Game g, Actor customer, Actor merchant, Item item, TradeEvent kind) =>
        Notify(g, (mod, world) => mod.OnTrade(world, customer, merchant, item, kind));
    internal static void Requested(Game g, Errand request) =>
        Notify(g, (mod, world) => mod.OnErrandChanged(world, request));
    internal static void Law(Game g, JusticeEvent stage, Site town, Testimony? news = null) =>
        Notify(g, (mod, world) => mod.OnJustice(world, stage, town, news?.Hero ?? g.Player.Id, news?.Witness ?? 0));
    internal static void Married(Game g, Actor first, Actor second, int year) =>
        Notify(g, (mod, world) => mod.OnMarriage(world, first, second, year));
    internal static void BondChanged(Game g, Actor first, Actor second, int before, int after) =>
        Notify(g, (mod, world) => mod.OnBondChanged(world, first, second, before, after));
    internal static void Born(Game g, Actor child, Actor mother, Actor? father, int year) =>
        Notify(g, (mod, world) => mod.OnBirth(world, child, mother, father, year));
    internal static void Crowned(Game g, Nation nation, Ruler? former, Ruler current) =>
        Notify(g, (mod, world) => mod.OnAccession(world, nation, former, current));
    internal static void Information(Game g, Actor informant, string topic, int price) =>
        Notify(g, (mod, world) => mod.OnInformationBought(world, informant, topic, price));
}

internal static class SocietyExtensions
{
    internal static void Load()
    {
        TradeRules.Load();
        SocialServices.Load();
        WorldSecrets.Load();
        RequestRules.Load();
        SocialHistory.Load();
        JusticeRules.Load();
    }

    internal static T? Optional<T>(this XElement e, string name) where T : struct, Enum =>
        e.Attribute(name) == null ? null : e.Choice<T>(name);

    internal static string? IfPresent(this XElement e, string name) =>
        e.Attribute(name) == null ? null : e.Required(name);

    internal static string? Polity(Game g, Site? town) => g.Nations.Find(n => n.Id == town?.NationId)?.PolityId;

    internal static T Call<T>(Game game, DefinitionBehavior behavior, Func<T> run, T fallback)
    {
        if (!ModHooks.Enabled(behavior)) return fallback;
        try { return run(); }
        catch (Exception ex) { ModHooks.Failed(game, behavior, ex); return fallback; }
    }
}
