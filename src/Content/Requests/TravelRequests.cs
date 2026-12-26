using System.Xml.Linq;

namespace Resanagia;

public static partial class ModApi
{
    // Keep randomness inside the first occupied ring. The caller supplies only
    // eligible sites, so an empty nearby town never masks a deliverable route.
    public static Site[] NearbyRequestTargets(Site origin, IEnumerable<Site> candidates)
    {
        int nearest = int.MaxValue;
        List<Site> sites = [];
        foreach (var site in candidates)
        {
            if (site.Id == origin.Id) continue;
            int radius = RequestRules.Range(Math.Max(Math.Abs(site.X - origin.X), Math.Abs(site.Y - origin.Y)));
            if (radius > nearest) continue;
            if (radius < nearest) { sites.Clear(); nearest = radius; }
            sites.Add(site);
        }
        return sites.ToArray();
    }
}

public sealed class Request_Courier : Request_Behavior
{
    string[] cargo = [];

    public override void Configure(XElement definition)
    {
        var settings = definition.Element("ModSettings") ?? throw definition.Error("運送品の候補が必要です。");
        settings.Only("items");
        cargo = settings.Required("items").Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (cargo.Length == 0 || cargo.Any(id => !ItemDefinitions.All.TryGetValue(id, out var item) ||
            item.Materials.Length != 1 || item.Kind is Kind.Gold or Kind.Blood or Kind.Container or Kind.Wand or Kind.Weapon or Kind.Armor))
            throw settings.Error("運送品には単一素材の日用品・消耗品を指定してください。");
    }

    public override bool Prepare(Game game, Site town, Actor client, Errand request, Random random)
    {
        var locals = game.Actors.Where(a => a.Role == Role.Resident && Errands.Resident(a) && a.Z == 0)
            .ToLookup(a => a.SiteId);
        var targets = ModApi.NearbyRequestTargets(town, game.Sites.Where(s => s.IsTown && locals.Contains(s.Id)));
        if (targets.Length == 0) return false;
        var to = targets[random.Next(targets.Length)];
        var residents = locals[to.Id].ToArray();
        request.Kind = ErrandKind.Courier;
        request.Destination(to);
        request.ReportToId = residents[random.Next(residents.Length)].Id;
        request.Key = cargo[random.Next(cargo.Length)];
        request.Goal = Loc.T("Request.Travel.CargoGoal", to.Name, ItemDefinitions.All[request.Key].Label);
        return true;
    }

    public override bool Valid(Game game, Errand q) =>
        game.Site(q.DestinationId)?.IsTown == true && Errands.ReportTo(game, q) is { } person &&
        person.SiteId == q.DestinationId && Errands.Resident(person);

    public override bool Begin(Game game, Errand q)
    {
        var item = ItemDefinitions.All[q.Key];
        var parcel = item.Create(0, item.Materials[0]);
        parcel.Name = Loc.T("Request.Travel.Parcel", item.Label, Errands.ReportTo(game, q)!.DisplayName(game));
        if (!Society.CanCarry(game.Player, [parcel])) { game.Log(Inventory.Full); return false; }
        ItemDefinitions.Materialize(game, parcel);
        parcel.Year = game.Year;
        q.CargoId = parcel.Id;
        game.Player.ReceiveItem(parcel);
        game.Log(Loc.T("Request.Travel.Packed", parcel.Name));
        return true;
    }

    public override bool Ready(Game game, Errand q) =>
        game.Player.Z == 0 && game.At(game.Player.X, game.Player.Y).SiteId == q.DestinationId &&
        Errands.ReportTo(game, q) is { } person && person.Distance(game.Player) <= 1;
}

public sealed class Request_Expedition : Request_Behavior
{
    SiteKind kind = SiteKind.Dungeon;

    public override void Configure(XElement definition)
    {
        if (definition.Element("ModSettings") is not { } settings) return;
        settings.Only("kind");
        kind = settings.Choice<SiteKind>("kind");
        if (kind is not (SiteKind.Dungeon or SiteKind.Fort or SiteKind.Tower))
            throw settings.Error("調査先には Dungeon、Fort、Tower を指定してください。");
    }

    public override bool Prepare(Game game, Site town, Actor client, Errand request, Random random)
    {
        var sites = ModApi.NearbyRequestTargets(town, game.Sites.Where(s => !s.IsFlasia && s.Kind == kind && s.EndZ != 0));
        if (sites.Length == 0) return false;
        var site = sites[random.Next(sites.Length)];
        request.Kind = ErrandKind.Expedition;
        request.Destination(site, site.EndZ);
        request.Goal = site.Name;
        return true;
    }

    public override bool Valid(Game game, Errand q) =>
        game.Site(q.DestinationId) is { IsFlasia: false } site && site.Kind == kind && site.EndZ == q.TargetZ;

    public override void Arrived(Game game, Errand q, Site? site, int z)
    {
        if (site == null || site.Id != q.DestinationId || z != q.TargetZ || q.Progress != 0) return;
        q.Progress = 1;
        game.Log(Loc.T("Request.Travel.Surveyed", site.Name, Game.LevelName(z)));
    }

    public override bool Ready(Game game, Errand q) => q.Progress > 0;
}
