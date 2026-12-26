namespace Resanagia;

public sealed class CreatureRecord
{
    public int Stage, Number;
    public long LastClash = -1;
    public string FirstSight = "";
}

public partial class Game
{
    // A lineage's observations belong to this world, not to a species or a character.
    public Dictionary<int, CreatureRecord> CreatureRecords = [];
}

public partial class Actor
{
    // Refresh modifies only the three HP arrays and scalar fields. Never take
    // gear off a real actor while calculating the unarmoured comparison.
    internal Actor WithoutEquipment()
    {
        var copy = (Actor)MemberwiseClone();
        copy.Hp = (int[])Hp.Clone();
        copy.MaxHp = (int[])MaxHp.Clone();
        copy.HpAdjustments = (int[]?)HpAdjustments?.Clone();
        copy.Weapon = copy.Armor = null;
        copy.OtherGear = [];
        Stats.Refresh(copy);
        return copy;
    }
}

internal static class CreatureLore
{
    public static int Stage(Game g, Actor a) => a == g.Player ? 3 : Perception.Hidden(g, a) ? 0 : g.CreatureRecords.GetValueOrDefault(a.Id)?.Stage ?? 0;
    public static bool Certain(Game g, Actor a) => Stage(g, a) == 3;
    public static string Label(Game g, Actor a) => Stage(g, a) switch
    {
        3 => Loc.T("Text.CreatureLore.Label.01"),
        2 => Loc.T("Text.CreatureLore.Label.02"),
        1 => Loc.T("Text.CreatureLore.Label.03"),
        _ => Loc.T("Text.CreatureLore.Label.04")
    };

    static bool Awake(Game g) => !g.AwaitingHeir && g.Player.Alive && !g.Player.Unconscious &&
        g.Player.Sleep == 0 && g.Player.Hallucination == 0;

    public static void Observe(Game g, Actor a)
    {
        if (a == g.Player || !a.Alive || !Awake(g) || g.CreatureRecords.ContainsKey(a.Id) ||
            !Sim.CanSee(g, a)) return;
        var tile = g.At(a.X, a.Y, a.Z);
        string place = g.Site(tile.SiteId)?.Name ?? "野外";
        g.CreatureRecords.Add(a.Id, new()
        {
            Number = g.CreatureRecords.Count + 1,
            FirstSight = $"{g.Year}年 {"春夏秋冬"[g.Day / 30]}節{g.Day % 30 + 1}日   {place}  {Game.LevelName(a.Z)}"
        });
    }

    public static void ObserveVisible(Game g)
    {
        if (!Awake(g)) return;
        foreach (var a in g.Actors)
            if (a.Distance(g.Player) <= 20) Observe(g, a);
    }

    // A pair of blades, a reflected blow or a multi-part spell still counts
    // as one exchange with that individual during the same world tick.
    public static void Engage(Game g, Actor? attacker, Actor victim)
    {
        Actor? a = attacker == g.Player ? victim : victim == g.Player ? attacker : null;
        if (a == null || a == g.Player || !a.Alive || !Awake(g) || Certain(g, a) ||
            !Sim.CanSee(g, a)) return;
        Observe(g, a);
        var record = g.CreatureRecords[a.Id];
        if (record.LastClash == g.Turn) return;
        record.LastClash = g.Turn;
        record.Stage++;
        if (record.Stage == 3) g.Log(Loc.T("Log.CreatureLore.Engage.01", a.DisplayName(g)), LogTone.Notice);
    }

    public static int Price(Actor subject) => SocialServices.PerLevel * subject.Level;
    public static int Limit(Actor broker) => Math.Min(ItemLevels.MaxLevel, broker.Level + SocialServices.ExtraLevels);
}

public static partial class Society
{
    internal static bool BuyCreatureLore(Game g, Actor broker, Actor subject)
    {
        if (Perception.Hidden(g, subject) || subject == g.Player || !g.Actors.Contains(subject) || !g.Actors.Contains(broker)) return false;
        CreatureLore.Observe(g, subject);
        if (!g.CreatureRecords.TryGetValue(subject.Id, out var record)) return Fail(g, Loc.T("Log.CreatureLore.BuyCreatureLore.01"));
        if (record.Stage >= 3) return Fail(g, Loc.T("Log.CreatureLore.BuyCreatureLore.02"));
        if (subject.Level > CreatureLore.Limit(broker)) return Fail(g, Loc.T("Log.CreatureLore.BuyCreatureLore.03"));
        int price = CreatureLore.Price(subject);
        if (!Broker(g, broker, price)) return false;
        g.Player.Gold -= price;
        broker.Gold += price;
        record.Stage = 3;
        if (ModHooks.Active) ModHooks.Information(g, broker, "Creature", price);
        g.Log(Loc.T("Log.CreatureLore.BuyCreatureLore.04", subject.DisplayName(g), price));
        return true;
    }
}
