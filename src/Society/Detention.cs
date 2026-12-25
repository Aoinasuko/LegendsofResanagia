namespace Resanagia;

public enum Custody { Free, Escort, Cell, Cage, Bound }
public partial class Actor
{
    public Custody CustodyState;
    public bool Detained => CustodyState != Custody.Free;
    public int Will, Unrest, CageId;
    public long NextAudience, ReviewAt, CaredUntil;
    public bool Rebel;
}

public partial class Game
{
    public int EscortX, EscortY, EscortZ;
}

internal static class Detention
{
    public static bool Eligible(Actor a) => a.Alive && Family.Adult(a) && a.DeliveryDay == 0 &&
        (a.BandId != 0 || a.Role is Role.Resident or Role.Recruit or Role.Captive or Role.Merchant or Role.Guard) &&
        a.Glyph is '@' or 'f';

    static bool Fail(Game g, string reason) { g.Log(reason); return false; }
    static bool Near(Game g, Actor a) => a.Alive && a.Distance(g.Player) <= 1 && g.Actors.Contains(a);

    public static int SubdueChance(Game g, Actor a) => Math.Clamp(55 + g.Player.Attack * 2 - a.Defense * 4 +
        (a.MaxHp[1] - a.Hp[1]) - Sim.Evasion(a) + Talents.Subdue(g.Player), 10, 95);

    public static bool Subdue(Game g, Actor a)
    {
        if (!Near(g, a) || !Eligible(a) || a.Detained || a.Companion || !a.HasVitality || a.Unconscious) return false;
        int chance = SubdueChance(g, a);
        Sim.Provoke(g, a);
        Talents.Train(g, g.Player, Talent.制圧);
        Stats.Gain(g, g.Player, Stat.筋力, 4);
        if (g.Roll(100) < chance)
        {
            Sim.KnockOut(a);
            if (Sim.OrganDeath(g, a, g.Player)) return true;
            if (a.Role == Role.Guard) Justice.ResolveRaids(g);
            g.Log(a.DisplayName(g) + Loc.T("Log.Detention.Subdue.01"));
        }
        else g.Log(a.DisplayName(g) + Loc.T("Log.Detention.Subdue.02"));
        return true;
    }

    public static bool Vulnerable(Actor a) => a.Unconscious || a.NervePoison > 0 || a.Paralysis > 0;
    public static bool Capture(Game g, Actor a)
    {
        if (!Near(g, a) || !Eligible(a) || a.Detained || a.Companion || !Vulnerable(a))
            return Fail(g, Loc.T("Log.Detention.Capture.01"));
        if (g.Actors.Any(b => b.Alive && b.CustodyState == Custody.Escort)) return Fail(g, Loc.T("Log.Detention.Capture.02"));
        Sim.Provoke(g, a);
        if (a.Shop != null) Markets.OnDeath(g, a);
        a.CustodyState = Custody.Escort;
        a.Hostile = a.Rebel = false;
        a.Pursuit = null;
        a.Will = Math.Clamp(45 + a.Attack * 3, 50, 100);
        a.Unrest = 10;
        a.BandId = a.CaravanId = 0;
        a.Affinity = -100;
        a.Role = Role.Resident;
        a.Facility = Facility.None;
        a.SiteId = 0;
        a.NextAudience = g.Turn;
        a.ReviewAt = g.Turn + 3 * Game.TurnsPerHour;
        (g.EscortX, g.EscortY, g.EscortZ) = (g.Player.X, g.Player.Y, g.Player.Z);
        g.Log(Loc.T("Log.Detention.Capture.03", a.DisplayName(g)));
        return true;
    }

    // A cell must have a door, closed perimeter and no vertical escape.
    public static bool Enclosed(Game g, Actor a)
    {
        var q = new Queue<(int X, int Y)>();
        HashSet<(int, int)> seen = [];
        q.Enqueue((a.X, a.Y));
        bool door = false;
        while (q.TryDequeue(out var pos))
        {
            if (!seen.Add(pos)) continue;
            if (!g.Inside(pos.X, pos.Y, a.Z) || seen.Count > 80) return false;
            var tile = g.At(pos.X, pos.Y, a.Z);
            if (tile.Terrain == Terrain.Wall) continue;
            if (tile.Terrain == Terrain.Door) { door = true; continue; }
            if (tile.Up || tile.Down || !tile.Walkable || tile.Aquatic || tile.Terrain == Terrain.Lava) return false;
            foreach (var (x, y) in new[] { (1, 0), (-1, 0), (0, 1), (0, -1) })
                q.Enqueue((pos.X + x, pos.Y + y));
        }
        return door && g.At(a.X, a.Y, a.Z).Terrain != Terrain.Door;
    }

    public static bool Locked(Game g, Item item) => item.Kind == Kind.Cage &&
        g.Actors.Any(a => a.Alive && a.CustodyState == Custody.Cage && a.CageId == item.Id);

    public static IEnumerable<Item> Cages(Game g) => g.Ground.Where(i => i.Kind == Kind.Cage &&
        !Markets.Unpaid(i) && g.Player.Distance(i.X, i.Y, i.Z) <= 1 && !Locked(g, i));

    public static bool Confine(Game g, Actor a, Item? cage = null)
    {
        if (!Near(g, a) || a.CustodyState != Custody.Escort) return false;
        if (cage != null)
        {
            if (!Cages(g).Contains(cage)) return Fail(g, Loc.T("Log.Detention.Confine.01"));
            if (g.Player.Distance(cage.X, cage.Y, cage.Z) == 0)
            {
                (g.Player.X, g.Player.Y) = (a.X, a.Y);
                g.ChartSurroundings();
            }
            else if (g.Occupant(cage.X, cage.Y, cage.Z) is { } other && other != a)
                return Fail(g, Loc.T("Log.Detention.Confine.02"));
            a.X = cage.X; a.Y = cage.Y;
            a.CageId = cage.Id;
            a.CustodyState = Custody.Cage;
        }
        else
        {
            if (!Enclosed(g, a)) return Fail(g, Loc.T("Log.Detention.Confine.03"));
            a.CustodyState = Custody.Cell;
        }
        // Moving an unconscious person into custody never restores their HP.
        a.NextAudience = g.Turn;
        g.Log(Loc.T("Log.Detention.Confine.06", a.DisplayName(g), (cage == null ? Loc.T("Log.Detention.Confine.04") : Loc.T("Log.Detention.Confine.05"))));
        return true;
    }

    public static void Bind(Game g, Actor a)
    {
        a.CustodyState = Custody.Bound;
        a.CageId = 0;
        a.Companion = true;
        a.Hostile = false;
        a.Will = 0;
        a.Unrest = Math.Max(15, a.Unrest);
        a.ReviewAt = g.Turn + 3 * Game.TurnsPerHour;
        a.CaredUntil = 0;
        g.Log(Loc.T("Log.Detention.Bind.01", a.DisplayName(g), a.Unrest));
    }

    public static bool Speak(Game g, Actor a, bool force)
    {
        if (!Near(g, a) || a.CustodyState is not (Custody.Cage or Custody.Cell)) return false;
        if (a.Unconscious) return Fail(g, Loc.T("Log.Detention.Speak.01"));
        if (g.Turn < a.NextAudience) return Fail(g, Loc.T("Log.Detention.Speak.02"));
        if (a.Will <= 0) return Fail(g, Loc.T("Log.Detention.Speak.03"));
        a.NextAudience = g.Turn + Game.TurnsPerHour;
        a.Will = Math.Max(0, a.Will - (force ? 35 : 15));
        a.Unrest = Math.Clamp(a.Unrest + (force ? 19 : -3), 0, 100);
        g.Log(Loc.T("Log.Detention.Speak.04", a.DisplayName(g), a.Will, a.Unrest) + (a.Will == 0 ? Loc.T("Log.Detention.Speak.05") : Loc.T("Log.Detention.Speak.06")));
        return true;
    }

    public static bool Enslave(Game g, Actor a)
    {
        if (!Near(g, a) || a.CustodyState is not (Custody.Cage or Custody.Cell) || a.Will > 0 || a.Unconscious) return false;
        Bind(g, a);
        return true;
    }

    public static bool Care(Game g, Actor a, bool gold)
    {
        if (!Near(g, a) || !a.Detained) return false;
        if (gold)
        {
            if (g.Player.Gold < 5) return Fail(g, Loc.T("Log.Detention.Care.01"));
            g.Player.Gold -= 5;
            a.CaredUntil = Math.Max(g.Turn, a.CaredUntil) + 12 * Game.TurnsPerHour;
            a.Unrest = Math.Max(0, a.Unrest - 20);
        }
        else
        {
            var food = g.Player.Bag.Find(i => i.Kind == Kind.Food && !Markets.Unpaid(i));
            if (food == null) return Fail(g, Loc.T("Log.Detention.Care.02"));
            g.Player.Bag.Remove(food);
            Nutrition.Eat(g, a, food, source: g.Player);
            if (!a.Alive) return true;
            a.Unrest = Math.Max(0, a.Unrest - 12);
        }
        g.Log(Loc.T("Log.Detention.Care.03", a.DisplayName(g), a.Unrest));
        return true;
    }

    static void Free(Game g, Actor a, bool revolt)
    {
        a.CustodyState = Custody.Free;
        a.CageId = 0;
        a.Companion = false;
        a.Hostile = a.Rebel = revolt;
        a.Affinity = revolt ? -100 : 0;
        a.HomeX = a.X; a.HomeY = a.Y; a.HomeZ = a.Z;
        a.NervePoison = a.Paralysis = 0;
        if (revolt)
        {
            a.Alert = 48;
            var p = g.Player;
            a.Pursuit = new Sighting(p.Id, p.X, p.Y, p.Z, g.Turn);
            g.Log(Loc.T("Log.Detention.Free.01", a.DisplayName(g)));
            WorldGen.Record(g, "の蜂起", $"{a.DisplayName(g)}が{p.Name}に反旗を翻した。");
        }
        else g.Log(a.DisplayName(g) + Loc.T("Log.Detention.Free.02"));
    }

    public static bool Release(Game g, Actor a)
    {
        if (!Near(g, a) || !a.Detained) return false;
        Free(g, a, false);
        return true;
    }

    public static void Follow(Game g)
    {
        var a = g.Actors.Find(n => n.Alive && n.CustodyState == Custody.Escort);
        if (a == null) return;
        var p = g.Player;
        if (a.Distance(p) > 1)
        {
            if (p.Distance(g.EscortX, g.EscortY, g.EscortZ) != 1 ||
                g.Occupant(g.EscortX, g.EscortY, g.EscortZ) != null) { Free(g, a, true); return; }
            a.X = g.EscortX; a.Y = g.EscortY;
        }
        (g.EscortX, g.EscortY, g.EscortZ) = (p.X, p.Y, p.Z);
    }

    public static void Tick(Game g)
    {
        foreach (var a in g.Actors)
        {
            if (!a.Alive || !a.Detained) continue;
            if (a.CustodyState == Custody.Cell && !Enclosed(g, a) ||
                a.CustodyState == Custody.Cage && !g.Ground.Any(i => i.Id == a.CageId && a.Distance(i.X, i.Y, i.Z) == 0))
            {
                Free(g, a, true);
                continue;
            }
            if (g.Turn < a.ReviewAt) continue;
            a.ReviewAt = g.Turn + 3 * Game.TurnsPerHour;
            a.Unrest = Math.Clamp(a.Unrest + (a.CaredUntil >= g.Turn ? -3 : 9) +
                (a.Hunger <= 25 ? 12 : 0) + (a.Wounds.Count > 0 ? 4 : 0), 0, 100);
            if (a.Unrest >= 100) Free(g, a, true);
            else if (a.Unrest >= 70) g.Log(Loc.T("Log.Detention.Tick.01", a.DisplayName(g), a.Unrest));
        }
    }

    public static void OnDeath(Game g, Actor a)
    {
        a.CustodyState = Custody.Free; a.CageId = 0;
    }

    public static void Succession(Game g)
    {
        foreach (var a in g.Actors.Where(a => a.Alive && a.Detained)) Free(g, a, false);
        foreach (var a in g.Actors) a.Rebel = false;
    }

    public static string Profile(Actor a) => a.Detained
        ? Loc.T("Text.Detention.Profile.01", Label(a), a.Will, a.Unrest)
        : a.Rebel ? Loc.T("Text.Detention.Profile.02") : "";

    public static string Label(Actor a) => a.CustodyState switch
    {
        Custody.Escort => Loc.T("Text.Detention.Label.01"),
        Custody.Cage => Loc.T("Text.Detention.Label.02"),
        Custody.Cell => Loc.T("Text.Detention.Label.03"),
        Custody.Bound => Loc.T("Text.Detention.Label.04"),
        _ => Loc.T("Text.Detention.Label.05")
    };
}
