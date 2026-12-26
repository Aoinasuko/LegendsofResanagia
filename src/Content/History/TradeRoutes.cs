namespace Resanagia;

public partial class Actor
{
    public int BandId, CaravanId;
}

public partial class Item
{
    public string Inscription = "";
}

public partial class Tile
{
    public int BandId;
}

public partial class Game
{
    public List<TradeWay> Ways = [];
    public List<BandCamp> Camps = [];
    public List<Caravan> Caravans = [];
    public int CaravanTarget = -1;
    public List<Remains> Corpses = [];
}

public record RoadPoint(int X, int Y)
{
    public int Distance(RoadPoint p) => Math.Abs(p.X - X) + Math.Abs(p.Y - Y);
    public RoadPoint Toward(RoadPoint p, int steps) => new(
        X + Math.Sign(p.X - X) * steps, Y + Math.Sign(p.Y - Y) * steps);
}

public sealed class TradeWay
{
    public int A, B, Year;
    public string Name = "";
    public bool Opened;
    // Ordered path from town A to town B. No tile arrays even for a 50,000-step journey.
    public List<RoadPoint> Points = [];
    public int Length => Points.Zip(Points.Skip(1), (p, q) => p.Distance(q)).Sum();
    public bool Connects(int a, int b) => A == a && B == b || B == a && A == b;
}

internal static partial class Roads
{
    static string[] Inscriptions => Vocabulary.Get("TradeRoutes.Inscriptions");

    public static void Link(Game g, Site a, Site b, Highway[] parts)
    {
        var way = new TradeWay
        {
            A = a.Id,
            B = b.Id,
            Year = g.Catalog.Count == 0 ? Math.Min(g.Year, g.HistoryYears) : g.Year,
            Name = $"{a.Name}・{b.Name}街道",
            Points = [new(a.X, a.Y)]
        };
        foreach (var segment in parts)
        {
            RoadPoint from = way.Points[^1];
            var next = new RoadPoint(segment.X1 + segment.X2 - from.X, segment.Y1 + segment.Y2 - from.Y);
            if (next != from) way.Points.Add(next);
        }
        g.Ways.Add(way);
    }

    static bool FreeRoad(Game g, int x, int y)
    {
        var t = g.At(x, y);
        return t.SiteId == 0 && !t.Open && !t.Up && !t.Down && t.Walkable && !t.Aquatic &&
            t.Terrain is Terrain.Road or Terrain.Bridge && !g.At(x, y, 1).Open;
    }

    static void Write(Game g, RoadPoint p, string name, string text)
    {
        if (!FreeRoad(g, p.X, p.Y)) return;
        var existing = g.Ground.Find(i => i.Kind == Kind.Sign && i.Z == 0 && i.X == p.X && i.Y == p.Y);
        if (existing != null)
        {
            // New roads may add a branch to a public sign. Never overwrite a traveller's own sign.
            if (existing.Name == "街道の道標" && name == existing.Name && !existing.Inscription.Contains(text))
                existing.Inscription += "\n" + text;
            return;
        }
        var sign = ItemDefinitions.Supply(g, "sign");
        sign.X = p.X;
        sign.Y = p.Y;
        sign.Name = name;
        sign.Inscription = text;
        g.Ground.Add(sign);
    }

    static string Direction(RoadPoint p, RoadPoint goal) => p.X == goal.X ?
        p.Y > goal.Y ? Loc.T("Text.TradeRoutes.Direction.01") : Loc.T("Text.TradeRoutes.Direction.02") : p.X > goal.X ? Loc.T("Text.TradeRoutes.Direction.03") : Loc.T("Text.TradeRoutes.Direction.04");

    static void Signpost(Game g, TradeWay way, int segment, RoadPoint p)
    {
        RoadPoint a = way.Points[segment], b = way.Points[segment + 1];
        int steps = p.Distance(a);
        for (int j = 0; j < segment; j++) steps += way.Points[j].Distance(way.Points[j + 1]);
        RoadPoint back = p == a && segment > 0 ? way.Points[segment - 1] : a;
        RoadPoint forth = p == b && segment + 2 < way.Points.Count ? way.Points[segment + 2] : b;
        string Route(int id, RoadPoint to, int remaining) =>
            $"{Direction(p, to)}へ   {g.Site(id)!.Name}まで {remaining:N0} 歩";
        Write(g, p, "街道の道標", $"【{way.Name}】  {way.Year}年開通\n" +
            Route(way.A, back, steps) + "\n" + Route(way.B, forth, way.Length - steps));
    }

    static void MarkRoad(Game g, TradeWay way)
    {
        var rng = new Random(unchecked(g.Seed + way.A * 41 + way.B * 337));
        void AtGate(int id, int segment, RoadPoint from, RoadPoint to)
        {
            var town = g.Site(id)!;
            int distance = (from.X == to.X ? town.RadiusY : town.RadiusX) + 2;
            if (from.Distance(to) >= distance) Signpost(g, way, segment, from.Toward(to, distance));
        }
        for (int i = 0; i < way.Points.Count - 1; i++)
        {
            RoadPoint a = way.Points[i], b = way.Points[i + 1];
            int len = a.Distance(b);
            if (i == 0) AtGate(way.A, i, a, b);
            if (i == way.Points.Count - 2) AtGate(way.B, i, b, a);
            if (i != 0) Signpost(g, way, i, a);
            if (len > 42 && (i == 0 || rng.Next(4) == 0))
                Write(g, a.Toward(b, rng.Next(19, Math.Min(81, len - 18))), "道端の落書き",
                    Inscriptions[rng.Next(Inscriptions.Length)]);

            foreach (var other in g.Ways.Where(w => w != way && w.Opened))
                for (int j = 0; j < other.Points.Count - 1; j++)
                {
                    var c = other.Points[j];
                    var d = other.Points[j + 1];
                    if ((a.X == b.X) == (c.X == d.X)) continue;
                    var p = a.X == b.X ? new RoadPoint(a.X, c.Y) : new(c.X, a.Y);
                    if (a.Distance(p) + p.Distance(b) != len || c.Distance(p) + p.Distance(d) != c.Distance(d)) continue;
                    Signpost(g, way, i, p);
                    Signpost(g, other, j, p);
                }
        }
    }

    public static void OpenLinks(Game g)
    {
        if (g.Catalog.Count == 0) return;
        foreach (var way in g.Ways.Where(w => !w.Opened))
        {
            way.Opened = true;
            g.History.Add(new(way.Year, HistoryStories.Compose(g, way.Year, "Road", way.Name, way.Length.ToString("N0")), way.A));
            MarkRoad(g, way);
        }
    }

    public static void Notice(Game g)
    {
        var p = g.Player;
        var note = g.Ground.Find(i => i.Kind == Kind.Sign && p.Distance(i.X, i.Y, i.Z) == 0);
        if (note != null) g.Log(Loc.T("Log.TradeRoutes.Notice.01", note.Label, note.Inscription.Replace('\n', ' ')));
        if (p.Z == 0 && g.At(p.X, p.Y).BandId != 0) g.Log(Loc.T("Log.TradeRoutes.Notice.02"));
    }

    public static void Generate(Game g)
    {
        OpenLinks(g);
        FoundBands(g);
        MountainCamps(g);
        Dispatch(g, initial: true);
        g.History = g.History.OrderBy(e => e.Year).ToList();
    }

    public static void Year(Game g)
    {
        if (g.Catalog.Count == 0) return;
        // Succession advances civil history without replaying roughly 69,000
        // moves. Account for bodies left beside an occupied camp in that time.
        if (!g.Player.Alive)
        {
            foreach (var corpse in g.Corpses.Where(b => b.Z == 0 && b.Items.Count > 0))
            {
                var robber = g.Actors.Find(a => a.Alive && !a.Detained && a.BandId != 0 &&
                    a.Distance(corpse.X, corpse.Y, corpse.Z) <= 8);
                if (robber == null || g.Camps.Find(c => !c.Destroyed && c.Id == robber.BandId) is not { } camp) continue;
                if (Recover(g, robber, corpse, true)) Bury(g, robber, camp, true);
            }
        }
        OpenLinks(g);
        FoundBands(g);
        // A succession advances whole years without running the midnight ticks.
        if (!g.Player.Alive) Dispatch(g);
    }

    internal static void Day(Game g) => Dispatch(g);

    public static void Tick(Game g)
    {
        if (g.Corpses.Count != 0)
            g.Corpses.RemoveAll(body => g.Turn - body.Turn > Game.TurnsPerDay * 30 || body.Items.Count == 0);
        if (g.Turn % Game.TurnsPerDay == 0) Reinforce(g);
    }
}
