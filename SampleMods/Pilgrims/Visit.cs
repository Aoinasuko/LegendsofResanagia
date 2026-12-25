using Resanagia;

namespace Pilgrims;

// One instance is shared by every board. Each trip has its own Errand data.
public sealed class Visit : Request_Behavior
{
    public override bool Prepare(Game game, Site town, Actor client, Errand request, Random random)
    {
        var choices = ModApi.NearbyRequestTargets(town, game.Sites.Where(s => s.IsTown));
        if (choices.Length == 0) return false;
        var destination = choices[random.Next(choices.Length)];
        request.Destination(destination);
        request.Goal += "   " + destination.Name;
        return true;
    }

    public override bool Valid(Game game, Errand request) => game.Site(request.DestinationId)?.IsTown == true;

    public override void Arrived(Game game, Errand request, Site? site, int z)
    {
        if (z == 0 && site?.Id == request.DestinationId) request.Progress = 1;
    }

    public override bool Ready(Game game, Errand request) => request.Progress == 1;
}
