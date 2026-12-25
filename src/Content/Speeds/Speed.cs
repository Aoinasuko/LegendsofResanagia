namespace Resanagia;

public partial class Actor
{
    public int Speed = 100;
    public int ActionCredit;
}

public partial class Game
{
    public double PendingTime;
}

internal static class Speeds
{
    static readonly Dictionary<Role, (int Min, int Max)> Roles = [];
    static readonly Dictionary<string, (int Min, int Max)> Species = [];

    public static void Load()
    {
        Roles.Clear();
        Species.Clear();
        var root = XmlData.Root("Speeds.xml", "Speeds");
        root.Only();
        foreach (var e in root.Elements())
        {
            int min = e.Number("min", 1, 300);
            var range = (min, e.Number("max", min, 300));
            if (e.Name == "Role")
            {
                e.Only("role", "min", "max");
                if (!Roles.TryAdd(e.Choice<Role>("role"), range)) throw e.Error("職種が重複しています。");
            }
            else if (e.Name == "Species")
            {
                e.Only("name", "min", "max");
                if (!Species.TryAdd(e.Required("name"), range)) throw e.Error("種族が重複しています。");
            }
            else throw e.Error("Role か Species を指定してください。");
        }
        if (Roles.Count != Enum.GetValues<Role>().Length) throw root.Error("すべての職種の速度が必要です。");
    }

    public static void Assign(Game g, Actor a)
    {
        var (min, max) = a.Role != Role.Player && Species.TryGetValue(a.Species, out var species)
            ? species : Roles[a.Role];
        var random = new Random(unchecked(g.Seed ^ (a.Id * 16807)));
        a.Speed = random.Next(min, max + 1);
    }
}

public static partial class Sim
{
    public static int FreeLoad => Difficulty.FreeGrams;

    public static int Speed(Actor a) => Speed(a, a.Role == Role.Player ? Society.LoadGrams(a) : 0);

    internal static int Speed(Actor a, int loadGrams)
    {
        int speed = a.Speed + Family.Speed(a) + SpeedModifier(a) + Society.Bonus(a, "速度");
        if (a.Role == Role.Player)
        {
            long extra = Math.Max(0, loadGrams - FreeLoad);
            speed = (int)((long)speed * FreeLoad / (FreeLoad + extra * Difficulty.Penalty / 100));
        }
        return Math.Clamp(speed - AnatomyRules.Movement(a), 10, 300);
    }

    // Calendar, hunger, status duration and sleep run on five-minute world ticks.
    // Carry fractional action costs across speed changes and save boundaries.
    public static void SpendAction(Game g, int speed)
    {
        Justice.ResolveRaids(g);
        g.PendingTime += (double)Difficulty.Time(g) / speed;
        int count = (int)Math.Floor(g.PendingTime + 1e-9);
        g.PendingTime = Math.Max(0, g.PendingTime - count);
        for (int j = 0; j < count && g.Player.Alive; j++) Tick(g);
    }
}
