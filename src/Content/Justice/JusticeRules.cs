namespace Resanagia;

public abstract class Justice_Behavior : DefinitionBehavior
{
    public virtual bool Dispatch(Game game, Site court, Nation nation, Testimony news) => true;
    public virtual int Delay(Game game, Site from, Site to, int turns) => turns;
    public virtual bool Contraband(Game game, Site town, Actor buyer, Item item, bool prohibited) => prohibited;
}

internal static class JusticeRules
{
    internal sealed record Law(string Id, string? Polity, SiteKind? Town, int Alert, int Delay, int Speed, int Troops,
        bool Broadcast, bool Dispatch, Justice_Behavior? Handler, HashSet<string>? Contraband = null, int Penalty = 0);
    internal static readonly List<Law> Rules = [];

    internal static void Load()
    {
        var root = XmlData.Root("Justice.xml", "Justice");
        root.Only();
        Rules.Clear();
        foreach (var e in root.Elements())
        {
            e.Only("id", "polity", "town", "alert", "initialDelay", "distancePerTurn", "expedition", "broadcast",
                "dispatch", "class", "contraband", "penalty");
            string id = e.Required("id");
            var contraband = e.IfPresent("contraband")?.Split(' ', StringSplitOptions.RemoveEmptyEntries).ToHashSet();
            if (e.Name != "Law" || e.HasElements || Rules.Any(r => r.Id == id) ||
                contraband != null && contraband.Any(i => !ItemDefinitions.All.ContainsKey(i)) ||
                id == "default" && (e.Attribute("polity") != null || e.Attribute("town") != null))
                throw e.Error($"法令 {id} の定義を確認してください。");
            Rules.Add(new(id, e.IfPresent("polity"), e.Optional<SiteKind>("town"), e.IntOr("alert", 36, 1, 10000),
                e.IntOr("initialDelay", 12, 1, 10000), e.IntOr("distancePerTurn", 1000, 1, 100000),
                e.IntOr("expedition", 3, 1, 30), e.Attribute("broadcast") == null || e.Flag("broadcast"),
                e.Attribute("dispatch") == null || e.Flag("dispatch"), ModHooks.Bind<Justice_Behavior>(e),
                contraband, e.IntOr("penalty", 0, 0, 100)));
        }
        if (!Rules.Any(r => r.Id == "default")) throw root.Error("Law id=default が必要です。");
    }

    internal static Law For(Game game, Site site) => Rules.FindLast(r => r.Id != "default" &&
        (r.Polity == null || r.Polity == SocietyExtensions.Polity(game, site)) &&
        (r.Town == null || r.Town == site.Kind)) ?? Rules.Single(r => r.Id == "default");

    // Apply import restrictions to visiting traders and to offers from the player.
    // The local shops may still sell licensed goods produced in town.
    internal static bool Prohibited(Game game, Actor merchant, Item item, bool offer = false)
    {
        int location = merchant.CaravanId == 0 ? merchant.SiteId : game.At(merchant.X, merchant.Y, merchant.Z).SiteId;
        if (game.Site(location) is not { IsTown: true } town) return false;
        var law = For(game, town);
        bool blocked = law.Contraband?.Contains(item.BaseId) == true;
        if (law.Handler is { } h)
            blocked = SocietyExtensions.Call(game, h, () => h.Contraband(game, town, merchant, item, blocked), blocked);
        if (!blocked || !offer) return blocked;
        if (item.Identified) merchant.Affinity = Math.Max(-100, merchant.Affinity - law.Penalty);
        if (ModHooks.Active) ModHooks.Law(game, JusticeEvent.Contraband, town, new(game.Player.Id, town.Id, merchant.Id));
        return true;
    }

    internal static int Delay(Game game, Site from, Site to)
    {
        var law = For(game, from);
        int turns = law.Delay + (Math.Max(Math.Abs(to.X - from.X), Math.Abs(to.Y - from.Y)) + law.Speed - 1) / law.Speed;
        if (law.Handler is { } h)
            turns = Math.Clamp(SocietyExtensions.Call(game, h, () => h.Delay(game, from, to, turns), turns), 1, 1000000);
        return turns;
    }
}
