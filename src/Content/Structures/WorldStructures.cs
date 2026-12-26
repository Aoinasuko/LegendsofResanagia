using System.Text.Json.Serialization;

namespace Resanagia;


// Remember the actual commission. A border war and a trade charter may
// produce the same type of fortress, but leave different relics behind.
public enum Project { None, Refuge, Prospect, Tower, Labyrinth, Observatory, Frontier, Memorial, Charter, Survey }

public sealed record PatrolPoint(int X, int Y);
public enum SettlementShape { Grid, T, L, I, E }

public partial class Site
{
    public bool Compact;
    public SettlementShape Shape;
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool Primitive;
    public int RadiusX = 6, RadiusY = 5;
    public Project Project;
    public PatrolPoint[] Patrol = [];
}

public partial class Tile
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool WoodFence;
}

public static partial class WorldGen
{
    const int TownX = 23, TownY = 18, VillageX = 17, VillageY = 14, KeepX = 6, KeepY = 5;
    static bool Vacant(Game g, int x, int y, bool town, bool compact = false)
    {
        int rx = compact ? VillageX : town ? TownX : KeepX, ry = compact ? VillageY : town ? TownY : KeepY;
        if (Construction.Occupies(g, x, y, rx + 1, ry + 1)) return false;
        if (g.BuiltHeight.Keys.Any(k => Math.Abs(k % Game.W - x) <= rx + 1 && Math.Abs(k / Game.W - y) <= ry + 1)) return false;
        if (g.Year > g.HistoryYears && Mining.Protected(g, x, y, rx + 1, ry + 1)) return false;
        if (!g.Inside(x - rx - 2, y - ry - 2) || !g.Inside(x + rx + 2, y + ry + 2)) return false;
        foreach (var r in g.Ravines)
            if (Math.Abs(r.X - x) <= rx + 6 && Math.Abs(r.Y - y) <= ry + 5) return false;
        foreach (var camp in g.Camps)
            if (!camp.Destroyed && Math.Abs(camp.X - x) <= rx + 5 && Math.Abs(camp.Y - y) <= ry + 4) return false;
        foreach (var s in g.Sites)
        {
            if (Math.Abs(s.X - x) <= rx + s.RadiusX + 2 && Math.Abs(s.Y - y) <= ry + s.RadiusY + 2) return false;
        }
        // A dry centre alone is insufficient for a shoreline or a winding
        // river. Keep the footprint and the landings clear all the way down.
        int land = Coast(g, x, y, out double margin);
        if (land < 0) return false;
        int river = LandscapeSettings.Basin(x - Cx - 110);
        bool checkRiver = land == 0 && Math.Abs(river) <= LandscapeSettings.Current.Pairs &&
            Math.Abs(Cx + 110 + LandscapeSettings.Current.Spacing * river - x) < 2650;
        if (margin > 300 && !checkRiver) return true;
        for (int v = y - ry - 1; v <= y + ry + 1; v++)
        {
            if (checkRiver && Math.Abs(RiverX(g, river, v) - x) <= HalfWidth(river, v) + rx + 1) return false;
            if (margin <= 300)
                for (int u = x - rx - 1; u <= x + rx + 1; u++)
                    if (Landmass(g, u, v) != land) return false;
        }
        return true;
    }

    static (int x, int y)? FindSpace(Game g, bool town, Site? near = null, bool remote = false, Design? design = null)
    {
        int origin = near == null ? -1 : Landmass(g, near.X, near.Y);
        for (int i = 0; i < (design == null ? 240 : 4096); i++)
        {
            int x, y;
            if (near != null && !remote && i < 180)
            {
                int distance = i < 120 ? (near == g.Sites[0] || g.Year > g.HistoryYears ? 285 : 1250) : 3900;
                x = near.X + g.Roll(-distance, distance + 1);
                y = near.Y + g.Roll(-distance, distance + 1);
                if (Landmass(g, x, y) != origin) continue;
            }
            else
            {
                x = g.Roll(20, Game.W - 20);
                y = g.Roll(20, Game.H - 20);
                if (remote && (!IsMainland(g, x, y) || Math.Max(Math.Abs(x - Cx), Math.Abs(y - Cy)) < 16000)) continue;
            }
            if (g.Year > g.HistoryYears)
            {
                if (g.Player.Distance(x, y) <= TownX) continue;
                if (!town && (g.Actors.Any(a => a.Alive && a.Z == 0 && a.Distance(x, y) <= KeepX + 1)
                    || g.Ground.Any(i => i.Z == 0 && Math.Abs(i.X - x) <= KeepX + 1 && Math.Abs(i.Y - y) <= KeepY + 1))) continue;
            }
            if (!Vacant(g, x, y, town)) continue;
            var ground = Natural(g, x, y);
            if (ground.Terrain is Terrain.Lava || design != null && !design.Allows(ground.Biome)) continue;
            return (x, y);
        }
        return null;
    }

    // A proposed plot includes one door on a public lane. A street, once
    // surveyed, is never built over. This leaves a path to every occupied lot.
    internal readonly record struct Plot(int Left, int Top, int Width, int Height, int DoorX, int DoorY);
    static List<Facility> Services(Game g, Site site)
    {
        bool home = site == g.Sites[0];
        var lots = new List<Facility> { Facility.Barracks, Facility.Home, Facility.Market };
        if (home || g.Roll(100) < SocialServices.Chance(g, site, Facility.Tavern)) lots.Add(Facility.Tavern);
        foreach (var service in new[] { Facility.Magic, Facility.Smith, Facility.Hall, Facility.Inn, Facility.Temple })
        {
            int chance = SocialServices.Chance(g, site, service);
            if (home || g.Roll(100) < chance) lots.Add(service);
        }
        if (!home && lots.Count == 9) lots.RemoveAt(g.Roll(4, 9));
        // Churches can coexist with the temple. Every starting town has both.
        if (home || Sample(g.Seed ^ 0xC417, site.Id, site.Founded) % 100 < SocialServices.Chance(g, site, Facility.Church))
            lots.Add(Facility.Church);
        return lots;
    }

    static void BuildTown(Game g, Site site, List<Facility> lots, Heritage.Suite furniture)
    {
        int sx = site.X, sy = site.Y, h = g.At(sx, sy).Height;
        var plan = new Random(unchecked(g.Seed * 73471 + site.Id));
        int rx = site.RadiusX = site.Compact ? VillageX - plan.Next(3) : TownX - plan.Next(4);
        int ry = site.RadiusY = site.Compact ? VillageY - plan.Next(2) : TownY - plan.Next(3);
        bool home = site == g.Sites[0], rough = site.Kind == SiteKind.Slum;
        site.Shape = home ? SettlementShape.Grid : (SettlementShape)(Sample(g.Seed ^ 0x1832AC, sx, sy) % 5);
        int homes = site.Compact ? plan.Next(2) : plan.Next(1, 4);
        Tile Cell(int x, int y) => g.At(sx + x, sy + y);
        if (site.Shape != SettlementShape.Grid)
        {
            var plots = BranchStreets(g, site, h, plan);
            // Preserve all services and at least one field even in a busy town.
            lots.AddRange(Enumerable.Repeat(Facility.Home, Math.Min(homes, plots.Count - lots.Count - 1)));
            Fill(plots);
            return;
        }
        lots.AddRange(Enumerable.Repeat(Facility.Home, homes));
        // Street direction, building frontage, depth and the four corner cuts
        // vary independently. Reserve one clear 5x5 plaza for travellers.
        int[] cut = Enumerable.Range(0, 4).Select(_ => plan.Next(site.Compact ? 3 : 4)).ToArray();
        bool Within(int x, int y) => Math.Abs(x) <= rx && Math.Abs(y) <= ry &&
            rx - Math.Abs(x) + ry - Math.Abs(y) >= cut[(x > 0 ? 1 : 0) + (y > 0 ? 2 : 0)];
        int west = home ? 10 : CrossX(), east = CrossX(), north = CrossY(), south = CrossY();
        // Follow this settlement's streets, including both the outer blocks and plaza.
        site.Patrol = [
            new(sx, sy), new(sx, sy - north), new(sx + east, sy - north),
            new(sx + east, sy), new(sx + east, sy + south), new(sx, sy + south),
            new(sx - west, sy + south), new(sx - west, sy), new(sx - west, sy - north),
            new(sx, sy - north)
        ];
        int CrossX() => site.Compact ? plan.Next(8, rx - 6) : plan.Next(9, rx - 7);
        int CrossY() => site.Compact ? plan.Next(6, ry - 5) : plan.Next(7, ry - 6);
        for (int y = -ry; y <= ry; y++)
            for (int x = -rx; x <= rx; x++)
            {
                if (!Within(x, y)) continue;
                var t = Cell(x, y);
                t.Height = h;
                t.SiteId = site.Id;
                t.BridgeMaterial = null;
                t.UnderBridge = default;
                bool boundary = !Within(x - 1, y) || !Within(x + 1, y) || !Within(x, y - 1) || !Within(x, y + 1);
                if (x == 0 || y == 0 || !boundary && (x == -west || x == east || y == -north || y == south))
                    t.Terrain = Terrain.Road;
                else if (Math.Abs(x) <= 2 && Math.Abs(y) <= 2) t.Terrain = Terrain.Floor;
                else if (boundary && site.Kind == SiteKind.Town) t.Terrain = Terrain.Wall;
                else t.Terrain = plan.Next(12) switch { 0 => Terrain.Tree, <= 4 => Terrain.Grass, _ => Terrain.Ground };
            }
        void Build(Plot p, Facility use)
        {
            for (int j = 0; j < p.Height; j++)
                for (int i = 0; i < p.Width; i++)
                {
                    int x = p.Left + i, y = p.Top + j;
                    var tile = Cell(x, y);
                    bool wall = i == 0 || i == p.Width - 1 || j == 0 || j == p.Height - 1;
                    bool corner = (i == 0 || i == p.Width - 1) && (j == 0 || j == p.Height - 1);
                    bool notch = (rough || corner) && plan.Next(rough ? 5 : 9) == 0;
                    // Keep the same plan draw, but seal even the corners of lockable shops.
                    if (use is Facility.Tavern or Facility.Market or Facility.Magic or Facility.Smith) notch = false;
                    tile.Terrain = x == p.DoorX && y == p.DoorY ? Terrain.Door :
                        wall ? (notch ? Terrain.Ground : Terrain.Wall) : Terrain.Floor;
                    if (!wall) tile.Facility = use;
                }
            Heritage.Furnish(g, site, furniture, use, p);
        }
        if (home)
        {
            Build(new Plot(-9, -3, 7, 7, -3, 0), Facility.Tavern);
            lots.Remove(Facility.Tavern);
        }

        // Each district has a public street on both axes. Draw a plot in
        // local quadrant coordinates, set its frontage on one of those two
        // streets and leave the rest as a yard. No two buildings share a wall.
        List<Plot> blocks = [];
        foreach (int dx in new[] { -1, 1 })
            foreach (int dy in new[] { -1, 1 })
                foreach (bool outerX in new[] { false, true })
                    foreach (bool outerY in new[] { false, true })
                    {
                        if (home && dx < 0 && !outerX && !outerY) continue;
                        int streetX = dx < 0 ? west : east, streetY = dy < 0 ? north : south;
                        int corner = cut[(dx > 0 ? 1 : 0) + (dy > 0 ? 2 : 0)];
                        int minX = outerX ? streetX + 1 : outerY ? 1 : 3;
                        int maxX = outerX ? rx - 1 - (outerY ? Math.Max(0, corner - 1) : 0) : streetX - 1;
                        int minY = outerY ? streetY + 1 : 1;
                        int maxY = outerY ? ry - 1 : streetY - 1;
                        int w = plan.Next(5, Math.Min(9, maxX - minX + 1) + 1);
                        int height = plan.Next(5, Math.Min(8, maxY - minY + 1) + 1);
                        bool faceX = plan.Next(2) == 0;
                        int left = faceX ? (outerX ? minX : maxX - w + 1) : plan.Next(minX, maxX - w + 2);
                        int top = !faceX ? (outerY ? minY : maxY - height + 1) : plan.Next(minY, maxY - height + 2);
                        int doorX = faceX ? streetX + (outerX ? 1 : -1) : left + w / 2;
                        int doorY = !faceX ? streetY + (outerY ? 1 : -1) : top + height / 2;
                        blocks.Add(new Plot(dx > 0 ? left : -left - w + 1, dy > 0 ? top : -top - height + 1,
                            w, height, dx * doorX, dy * doorY));
                    }
        // Make the most spacious rooms public. Scatter the rest among homes
        // and leave several lots as open land, especially in smaller villages.
        Fill(blocks);

        void Fill(List<Plot> plots)
        {
            var order = plots.OrderByDescending(p => p.Width * p.Height + plan.Next(12)).ToArray();
            var field = order[lots.Count];
            foreach (var plot in order.Take(lots.Count))
            {
                int index = lots[0] == Facility.Barracks ? 0 : plan.Next(lots.Count);
                Build(plot, lots[index]);
                lots.RemoveAt(index);
            }
            if (site.Primitive && site.Shape == SettlementShape.Grid) EncloseVillage(g, site, h);
            Farming.VillageField(g, site, sx + field.Left, sy + field.Top, field.Width, field.Height);
        }
    }

    // Four rows of lots between cross streets. A branch contains two extra
    // lots on the outside of the spine. The E has a narrow middle promenade.
    static List<Plot> BranchStreets(Game g, Site site, int height, Random plan)
    {
        int sx = site.X, sy = site.Y, rx = site.RadiusX, ry = site.RadiusY;
        const int inner = 3; // the two innermost lanes flank a clear 5x5 plaza
        int outer = (rx + inner) / 2, cross = ry / 2;
        bool leftSpine = site.Shape is SettlementShape.L or SettlementShape.E;
        bool Branch(int y) => site.Shape switch
        {
            SettlementShape.T => y <= 1,
            SettlementShape.L => y >= -1,
            _ => Math.Abs(y) >= cross - 1
        };
        bool Within(int x, int y) => Math.Abs(x) <= rx && Math.Abs(y) <= ry &&
            (Branch(y) || (leftSpine ? x <= inner : Math.Abs(x) <= outer) ||
             site.Shape == SettlementShape.E && Math.Abs(y) <= 2 && x <= rx - 2);
        for (int y = -ry; y <= ry; ++y)
            for (int x = -rx; x <= rx; ++x)
            {
                bool axis = x == 0 || y == 0;
                if (!axis && !Within(x, y)) continue;
                var tile = g.At(sx + x, sy + y);
                tile.Height = height;
                tile.SiteId = site.Id;
                tile.BridgeMaterial = null;
                tile.UnderBridge = default;
                // Include concave corners so a diagonal step cannot cut a fence.
                bool edge = !Within(x - 1, y - 1) || !Within(x + 1, y - 1) ||
                            !Within(x - 1, y + 1) || !Within(x + 1, y + 1);
                tile.WoodFence = site.Primitive && edge && !axis;
                if (axis) tile.Terrain = Terrain.Road;
                else if (edge && (site.Kind == SiteKind.Town || site.Primitive)) tile.Terrain = Terrain.Wall;
                else if (!edge && (Math.Abs(x) == inner || Math.Abs(x) == outer || Math.Abs(y) == cross))
                    tile.Terrain = site.Primitive ? Terrain.Ground : Terrain.Road;
                else if (Math.Abs(x) < inner && Math.Abs(y) < inner)
                    tile.Terrain = !site.Primitive ? Terrain.Floor :
                        Math.Abs(x) == 2 && Math.Abs(y) == 2 ? Terrain.Berry : Terrain.Ground;
                else tile.Terrain = plan.Next(12) switch { 0 => Terrain.Tree, <= 4 => Terrain.Grass, _ => Terrain.Ground };
            }

        List<PatrolPoint> route = [new(sx, sy)];
        List<Plot> blocks = [];
        foreach (int dy in new[] { -1, 1 })
        {
            route.Add(new(sx, sy + dy * cross));
            foreach (int dx in new[] { -1, 1 })
            {
                if (dx > 0 && leftSpine && !Branch(dy * cross)) continue;
                int lane = Branch(dy * cross) || leftSpine ? outer : inner;
                route.Add(new(sx + dx * lane, sy + dy * cross));
                route.Add(new(sx, sy + dy * cross));
            }
            foreach (bool far in new[] { false, true })
            {
                int start = far ? cross + 1 : 1, end = (far ? ry : cross) - 1;
                int doorY = dy * ((start + end) / 2);
                bool wide = Branch(doorY);
                foreach (int dx in new[] { -1, 1 })
                {
                    if (!wide && leftSpine && dx > 0) continue;
                    Add(inner, outer);
                    if (wide || leftSpine) Add(outer, rx);

                    void Add(int street, int limit)
                    {
                        int width = limit - street - 1;
                        blocks.Add(new(dx < 0 ? 1 - limit : street + 1, dy < 0 ? -end : start,
                            width, end - start + 1, dx * (street + 1), doorY));
                    }
                }
            }
        }
        site.Patrol = route.ToArray();
        return blocks;
    }

    // Keep the plots, doors, furnishings and patrol circuit from the survey.
    // Fill in cut corners too: a diagonal step must not bypass the palisade.
    static void EncloseVillage(Game g, Site village, int height)
    {
        int rx = village.RadiusX, ry = village.RadiusY;
        for (int dy = -ry; dy <= ry; ++dy)
            for (int dx = -rx; dx <= rx; ++dx)
            {
                var tile = g.At(village.X + dx, village.Y + dy);
                if (Math.Abs(dx) == rx || Math.Abs(dy) == ry)
                {
                    tile.SiteId = village.Id;
                    tile.Height = height;
                    tile.BridgeMaterial = null;
                    tile.UnderBridge = default;
                    tile.WoodFence = dx != 0 && dy != 0;
                    tile.Terrain = tile.WoodFence ? Terrain.Wall : Terrain.Road;
                }
                else if (dx != 0 && dy != 0 && tile.Facility == Facility.None)
                {
                    // Packed earth around the huts, with berry bushes marking
                    // the four corners of the clearing. Keep both main roads.
                    if (Math.Abs(dx) == 2 && Math.Abs(dy) == 2) tile.Terrain = Terrain.Berry;
                    else if (tile.Terrain is Terrain.Road or Terrain.Floor) tile.Terrain = Terrain.Ground;
                }
            }
    }

    static readonly (int X, int Y)[] Directions = [(1, 0), (-1, 0), (0, 1), (0, -1)];

    // Projects are commissioned inside the yearly simulation. Their patrons,
    // motives, positions and histories survive later changes of sovereignty.
    static int LandmarkCount(Game g) => g.Sites.Count(s => !s.IsTown && s.Kind != SiteKind.Ruin && s.StrongholdId == "" && s.Project != Project.Survey);
    static readonly (int Year, Project Work)[] Milestones = [
        (1, Project.Refuge),
        (6, Project.Prospect), (12, Project.Prospect), (18, Project.Prospect),
        (24, Project.Prospect), (30, Project.Prospect), (36, Project.Prospect),
        (42, Project.Tower), (48, Project.Labyrinth), (54, Project.Observatory)
    ];
    static int LandmarkQuota(Game g) => Math.Max(Milestones.Length, g.StructureCount(StructureCatalog.Quota));

    static void PublicWorks(Game g)
    {
        Project work = Milestones.FirstOrDefault(m => m.Year == g.Year).Work;
        int count = 1;
        if (work == Project.None)
        {
            // Military and memorial works use the same historical budget as
            // civil engineering. After embarkation there is no fixed quota.
            if (g.Year <= g.HistoryYears)
            {
                count = g.Year * LandmarkQuota(g) / g.HistoryYears - LandmarkCount(g);
                if (count <= 0) return;
            }
            else if (g.Roll(8) != 0) return;
            work = Project.Charter;
        }
        var settled = g.Sites.Where(s => s.IsTown).ToList();
        for (int i = 0; i < count; i++)
        {
            Site patron = work is Project.Refuge or Project.Tower || g.Year == 6 ? g.Sites[0] : g.Pick(settled);
            Commission(g, patron, work);
        }
    }

    static void Commission(Game g, Site seat, Project project, string cause = "", bool playerAction = false, string pack = "")
    {
        if (g.Year <= g.HistoryYears && project is Project.Charter or Project.Frontier or Project.Memorial &&
            LandmarkCount(g) >= LandmarkQuota(g) - Milestones.Count(m => m.Year >= g.Year)) return;
        bool lair = project == Project.Refuge;
        if (FindSpace(g, false, seat, lair) is not (int x, int y)) return;
        var state = Owner(g, seat);
        int family = 0;
        string origin;

        switch (project)
        {
            case Project.Refuge:
                origin = "不老不死の竜が人里を避け、遠い地に巣を構えた。";

                break;
            case Project.Prospect:
                origin = $"{seat.Name}の採掘隊が地下に続く空洞を発見した。";
                family = (int)Layout.Cave;
                break;
            case Project.Tower:
                origin = $"{state.Name}は竜の伝承を調べるため、{seat.Name}の魔術師に研究所を与えた。";

                break;
            case Project.Observatory:
                origin = $"{seat.Name}の天文学者が諸島を巡る船のために星を観測する塔を築いた。";

                break;
            case Project.Labyrinth:
                origin = $"{state.Name}の宝を守るため、{seat.Name}の石工が地下の迷路を封じた。";

                break;
            case Project.Frontier:
                origin = $"{cause}に備え、{state.Name}が{seat.Name}の守りを固めた。";

                break;
            case Project.Memorial:
                origin = $"{seat.Name}の生存者が{cause}の犠牲者を弔うため、石を積んだ。";
                family = (int)Layout.Hall;
                break;
            default:
                int purpose = seat.Kind switch
                {
                    SiteKind.Slum => g.Pick(new[] { 3, 4, 5 }),
                    SiteKind.Tribe => g.Pick(new[] { 2, 3, 6 }),
                    _ => g.Roll(8)
                };
                origin = purpose switch
                {
                    0 => $"{state.Name}が{seat.Name}の交易路に守備隊を派遣した。",
                    1 => $"{seat.Name}の学士たちが{state.Name}の援助で観測拠点を築いた。",
                    2 => $"{seat.Name}の職人が{state.Name}の建国をたたえる大伽藍を造った。",
                    3 => $"{seat.Name}の水探しの一行が地中に古い岩室を発見した。",
                    4 => $"{state.Name}が{seat.Name}の石工に地下施設を掘らせた。",
                    5 => $"{seat.Name}の鍛冶組合が{state.Name}から採掘権を得た。",
                    6 => $"{seat.Name}の人々が秋の祭典のために広場を拓いた。",
                    _ => $"{state.Name}が{seat.Name}の交易税を投じて石造りの建物を築いた。"
                };
                family = purpose;
                break;
        }
        int type = StructureCatalog.Pick(g, project, family, ref x, ref y, d => FindSpace(g, false, seat, lair, d), pack);
        if (type >= 0) BuildLandmark(g, seat, project, type, x, y, origin, playerAction);
    }

    static void BuildLandmark(Game g, Site seat, Project project, int type, int x, int y, string origin, bool playerAction)
    {
        var state = Owner(g, seat);
        bool lair = project == Project.Refuge;
        var design = StructureCatalog.Definition(type);
        var plan = StructureCatalog.At(type);
        var kind = lair ? SiteKind.Lair : design.Kind;
        string title = lair ? "不老不死の竜の住処" : (kind == SiteKind.Fort ? state.Name : Name(g)) + "の" + plan.Title;
        string name = title;
        for (int n = 2; g.Sites.Any(s => s.Name == name); n++) name = $"{title}〈{n}〉";

        var site = new Site
        {
            Id = g.Id(),
            X = x,
            Y = y,
            Name = name,
            Kind = kind,
            Project = project,
            Type = type,
            DesignId = design.Id,
            StrongholdId = design.Pack,
            Generator = design.Generator,
            Wizard = design.Wizard,
            MinLevel = design.Min,
            MaxLevel = design.Max,
            Difficulty = lair ? 5 : plan.Difficulty,
            Founded = g.Year,
            NationId = lair ? 0 : state.Id,
            Origin = origin,
            Discovered = playerAction,
            Description = lair ? "石の間から青い霧が立ちのぼる。" : $"{plan.Title}。{StructureCatalog.Hint(type)}に注意。"
        };
        g.Sites.Add(site);
        BuildKeep(g, site, plan);
        BuildLevels(g, site);
        string entry = lair ? "Dragon" : project == Project.Memorial ? "Memorial" : "Building";
        Record(g, "", HistoryStories.Compose(g, g.Year, entry, name, origin), site.Id);
        if (project == Project.Survey) return;
        Heritage.Commission(g, seat, site);
        if (g.Year <= g.HistoryYears || g.Catalog.Count > 0) Society.CommissionRelic(g, site);
        if (g.Year > g.HistoryYears)
        {
            g.CommitTerrain();
            if (playerAction) g.Log(Loc.T("Log.WorldStructures.Commission.01", site.Name));
            if (g.Catalog.Count > 0)
            {
                Society.PopulateLandmark(g, site);
                Sim.SpawnLandmark(g, site);
                DungeonDoors(g, site);
                Society.NewReports(g, site);
            }
        }
    }

    static void BuildKeep(Game g, Site s, StructurePlan plan)
    {
        var design = StructureCatalog.Definition(s.Type);
        if (design.Mountainside != MountainDen.None)
        {
            BuildMountainMouth(g, s, design);
            return;
        }
        if (design.Small)
        {
            BuildOutpost(g, s, design);
            return;
        }
        int h = g.At(s.X, s.Y).Height;
        int north = g.Roll(-2, 3), south = g.Roll(-2, 3);
        int bend = g.Roll(-1, 2), sign = g.Roll(2) == 0 ? -1 : 1;
        int[] cuts = Enumerable.Range(0, 4).Select(_ => g.Roll(4)).ToArray();
        bool Within(int x, int y) => Math.Abs(x) <= KeepX && Math.Abs(y) <= KeepY &&
            KeepX - Math.Abs(x) + KeepY - Math.Abs(y) >= cuts[(x > 0 ? 1 : 0) + (y > 0 ? 2 : 0)];
        for (int y = -KeepY; y <= KeepY; y++)
            for (int x = -KeepX; x <= KeepX; x++)
            {
                if (!Within(x, y)) continue;
                var t = g.At(s.X + x, s.Y + y);
                t.SiteId = s.Id;
                t.BridgeMaterial = null;
                t.UnderBridge = default;
                t.Height = h;
                int u = Math.Abs(x), v = Math.Abs(y);
                bool rim = !Within(x + 1, y) || !Within(x - 1, y) || !Within(x, y + 1) || !Within(x, y - 1);
                bool wall = plan.Layout switch
                {
                    0 => (v == 3 && u >= 3 + bend) || (u == 3 + bend && v >= 3) || (v == 2 && u == 2 + plan.Motif % 3),
                    1 => (u == 3 + bend && v <= 2) || (v == 2 && u <= 3 + bend),
                    2 => u == 2 + plan.Motif % 3 && (v + plan.Motif) % 2 == 0,
                    3 => x * x + 2 * y * y > 43 || g.Roll(5) == 0,
                    4 => v is 2 or 4 && x != sign * (y % 4 == 0 ? 4 : -4),
                    5 => u >= 2 && (y + 6 + plan.Motif) % 3 == 1,
                    6 => u * u + v * v is >= 13 and <= 18,
                    _ => u != 0 && v != 0 && (u == 2 || v == 2)
                };
                bool center = u <= 1 && v <= 1;
                bool entrance = v == KeepY && x == (y > 0 ? south : north);
                bool passage = !rim && v >= 2 && x == (y > 0 ? south : north);
                bool safe = center || passage || u <= 2 && v == 1;
                if (entrance) t.Terrain = Terrain.Door;
                else if (rim) t.Terrain = Terrain.Wall;
                else if (safe) t.Terrain = passage && v == 3 ? Terrain.Stairs : Terrain.Floor;
                else if (wall ? g.Roll(7) != 0 : g.Roll(12) == 0) t.Terrain = plan.Layout == 3 ? Terrain.Rock : Terrain.Wall;
                else
                {
                    t.Terrain = Terrain.Floor;
                    if (g.Roll(10) > plan.Severity + 1) continue;
                    switch (plan.Hazard)
                    {
                        case 0: t.Terrain = Terrain.Rock; break;
                        case 1: t.Terrain = Terrain.Water; break;
                        case 2: t.Terrain = g.Roll(2) == 0 ? Terrain.Berry : Terrain.Tree; break;
                        case 3: t.Height += 3 + plan.Severity; break;
                        case 4: t.Terrain = Terrain.Lava; break;
                    }
                }
            }
        // Clear a landing on either side even when the cliff itself contains rock.
        foreach (int side in new[] { -1, 1 })
        {
            int y = s.Y + side * (KeepY + 1);
            for (int x = s.X - 3; x <= s.X + 3; x++)
                g.Pin(x, y).Terrain = Terrain.Stairs;
        }
    }

    static void BuildOutpost(Game g, Site s, Design design)
    {
        uint shape = Sample(g.Seed, s.X, s.Y);
        int rx = s.RadiusX = 3 + (int)(shape & 1);
        int ry = s.RadiusY = s.Kind == SiteKind.Tower ? rx : 3 + (int)((shape >> 1) & 1);
        int h = g.At(s.X, s.Y).Height;
        for (int y = -ry; y <= ry; ++y)
            for (int x = -rx; x <= rx; ++x)
            {
                var t = g.At(s.X + x, s.Y + y);
                t.SiteId = s.Id;
                t.Height = h;
                t.BridgeMaterial = null;
                t.UnderBridge = default;
                int u = Math.Abs(x), v = Math.Abs(y);
                bool edge = u == rx || v == ry;
                bool broken = design.Id == "relicRuin" && edge && !(u == rx && v == ry) &&
                    Sample(g.Seed ^ 0x23AE, s.X + x, s.Y + y) % 3 == 0;
                t.Terrain = !edge ? Terrain.Floor : x == 0 ? Terrain.Door :
                    broken ? Terrain.Ground : Terrain.Wall;
                if (u == rx - 1 && v == ry - 1)
                {
                    if (s.Kind == SiteKind.Tower) t.Pillar = "oak";
                    else if (design.Id == "hillShrine") t.Pillar = "granite";
                    else t.Terrain = Terrain.Rock;
                }
            }

        // Reserve a level approach to both doors, including on rocky hills.
        foreach (int side in new[] { -1, 1 })
            for (int x = -1; x <= 1; ++x)
            {
                var landing = g.Pin(s.X + x, s.Y + side * (ry + 1));
                landing.Terrain = Terrain.Road;
                landing.Height = h;
                landing.BridgeMaterial = null;
                landing.UnderBridge = default;
            }
    }
}









