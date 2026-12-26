namespace Resanagia;

public enum ArtForm { Strike, Sweep, Flurry, Wave, Guard, Breath, Pierce, Bash }

public sealed record MartialArt(int Id, string Name, int Year, int SiteId, string Origin, ArtForm Form,
    string Equipment, int Level, int Cooldown, int Power, int Range, int Hits, string OnUse,
    string OnHit, int Strength, int Chance, int Duration, bool Ancient);

public partial class Game
{
    public List<MartialArt> Arts = [];
}

public partial class Actor
{
    public HashSet<int> LearnedArts = [];
    public Dictionary<int, long> ArtReadyAt = [];
    public int GuardTurns, GuardPercent, GuardShieldId;
}

internal static partial class MartialArts
{
    internal static int Remaining(Game g, MartialArt art) =>
        (int)Math.Max(0, g.Player.ArtReadyAt.GetValueOrDefault(art.Id) - g.Turn);
}
