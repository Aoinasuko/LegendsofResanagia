using static Resanagia.Ink;
namespace Resanagia;

internal sealed partial class Adventure
{
    int lookX, lookY;
    bool overview;
    (int X, int Y, string Name)? atlasGuide;
    readonly Queue<(int X, int Y)> route = new();
    public bool Walking => route.Count > 0;
    IEnumerable<Site> Known()
    {
        var confirmed = g.Rumors.Where(r => r.Level >= 3 && r.SiteId != 0).Select(r => r.SiteId).ToHashSet();
        return g.Sites.Where(s => s.Discovered || confirmed.Contains(s.Id) || s.IsTown && g.ChartedAt(s.X, s.Y));
    }
    // A guide gives a single destination, never the neighbouring terrain.
    string? GuideAt(int x, int y) =>
        (page == Page.Atlas && atlasGuide is { } point && point.X == x && point.Y == y ? point.Name : null) ??
        Known().FirstOrDefault(s => s.X == x && s.Y == y)?.Name ??
        g.Rumors.FirstOrDefault(r => r.Level >= 3 && r.Z == 0 && r.X == x && r.Y == y)?.DisplayName(g) ??
        (g.MarkGuided && g.MarkX == x && g.MarkY == y ? g.MarkName : null);
    void Atlas(int x, int y, string? guide = null)
    {
        overviewSamples = null;
        atlasGuide = guide == null ? null : (x, y, guide);
        lookX = x; lookY = y; overview = false; page = Page.Atlas;
    }
    static int ClampX(int x) => Math.Clamp(x, 0, Game.W - 1);
    static int ClampY(int y) => Math.Clamp(y, 0, Game.H - 1);
    static string TravelLayer(Tile t, int z) => t.Aquatic && t.Flood == null
        ? z == 0 ? Loc.T("UI.Travel.TravelLayer.01") : Loc.T("UI.Travel.TravelLayer.02", -z) : Game.LevelName(z);
    string Whereabouts(Actor a)
    {
        var t = g.At(a.X, a.Y, a.Z);
        string area = g.ChartedAt(a.X, a.Y) ? g.Site(t.SiteId)?.Name ?? Biomes[(int)t.Biome] : Loc.T("UI.Travel.Whereabouts.01");
        string direction = g.AwaitingHeir || P.Distance(a.X, a.Y) == 0 ? "" : "   " + Bearing(a.X, a.Y);
        return $"{area}   {TravelLayer(t, a.Z)}{direction}";
    }
    string DestinationName(int x, int y)
    {
        if (!g.ChartedAt(x, y)) return GuideAt(x, y) ?? Loc.T("UI.Travel.DestinationName.01");
        var t = g.At(x, y);
        return Known().FirstOrDefault(s => s.Id == t.SiteId)?.Name ?? Biomes[(int)t.Biome] + Loc.T("UI.Travel.DestinationName.02");
    }
    internal static char SiteGlyph(Site s) => s.Kind switch
    {
        SiteKind.Town => 'O',
        SiteKind.Village => 'o',
        SiteKind.Tribe => 't',
        SiteKind.Slum => 's',
        SiteKind.Lair => 'D',
        SiteKind.Fort => 'F',
        SiteKind.Tower => '!',
        SiteKind.Ruin => 'x',
        _ => '>'
    };
    string SiteInfo(Site s, bool includeOrigin = true)
    {
        var n = g.Nations.Find(n => n.Id == s.NationId);
        string limit = s.IsTown ? "" : $"    Lv {s.MinLevel} ～ {s.MaxLevel}";
        string extent = s.EndZ == 0 ? "" : "  /  " + Game.LevelName(s.EndZ) + Loc.T("UI.Travel.SiteInfo.01");
        return Justice.Notice(g, s) + $"{Places[(int)s.Kind]}{extent}{limit}   {n?.Name}\n" + Strongholds.Note(s) +
            s.Description + (s.Tribute == "" ? "" : Loc.T("UI.Travel.SiteInfo.02", s.Tribute)) +
            (!includeOrigin || s.Origin.Length == 0 ? "" : Loc.T("UI.Travel.SiteInfo.03", s.Founded, s.Origin)) +
            (s.IsTown ? "\n" + Technology.Summary(g, s.Id, false) : "");
    }
    string InspectCreature(Actor a)
    {
        if (Illusion(a) is { } image) return image.Hint + "\n";
        string name = a.DisplayName(g), species = a.SpeciesLabel;
        string label = a.IsBoss ? Loc.T("Creature.BossName", name) : name;
        string knowledge = CreatureLore.Label(g, a);
        return name == species
            ? Loc.T("Creature.Inspect", label, knowledge)
            : Loc.T("UI.Travel.InspectText.18", label, species, knowledge);
    }
    string InspectText()
    {
        if (!Sim.CanSee(g, lookX, lookY)) return Loc.T("UI.Travel.InspectText.01");
        Tile t = g.At(lookX, lookY, P.Z);
        var a = g.Occupant(lookX, lookY, P.Z);
        if (a != null && Perception.Hidden(P, a)) a = null;
        var i = g.Ground.FirstOrDefault(i => i.X == lookX && i.Y == lookY && i.Z == P.Z);
        int depth = g.DropDepth(lookX, lookY, P.Z);
        string feature = t.Aquatic ? Loc.T("UI.Travel.InspectText.02", t.Depth, t.Depth + P.Z) : t.Open ? Loc.T("UI.Travel.InspectText.03", depth, Game.LevelName(P.Z - depth)) : t.Up ? Loc.T("UI.Travel.InspectText.04") : t.Down ? Loc.T("UI.Travel.InspectText.05") : t.Facility != Facility.None ? Facilities[(int)t.Facility] : P.Z == 0 ? Loc.T("UI.Travel.InspectText.06") : "";
        if (t.Flood != null && t.BridgeMaterial == null)
            feature = (t.Terrain == Terrain.Lava ? Loc.T("UI.Travel.InspectText.07") : Loc.T("UI.Travel.InspectText.08")) + (t.Up ? Loc.T("UI.Travel.InspectText.09") : "");
        if (Sim.FlowHint(g, lookX, lookY, P.Z) is { Length: > 0 } flow) feature += "\n" + flow;
        string altitude = P.Z == 0 ? Loc.T("UI.Travel.InspectText.10", t.Height) : TravelLayer(t, P.Z);
        string warnings = t.Trap is { Found: true } trap ? Loc.T("UI.Travel.InspectText.11", trap.Name) : "";
        if (g.Ground.Any(box => box.X == lookX && box.Y == lookY && box.Z == P.Z && box.Trap is { Found: true }))
            warnings += Loc.T("UI.Travel.InspectText.12");
        return $"{TileName(t)}   {altitude}\n" + (feature.Length == 0 ? "" : feature + "\n") +
            warnings +
            (Discipline.At(g, lookX, lookY, P.Z) is { } field ? Loc.T("UI.Travel.InspectText.13", field.Symbol, field.Formula.Name, field.End - g.Turn) : "") +
            (Errands.Board(g, t) != null ? Loc.T("UI.Travel.InspectText.14") : "") +
            (t.BridgeMaterial != null ? Bridges.Name(t) + Loc.T("UI.Travel.InspectText.15") : "") +
            (Construction.At(g, lookX, lookY, P.Z) is { } work ? work.Name + Loc.T("UI.Travel.InspectText.16") : "") +
            (Heritage.At(g, lookX, lookY, P.Z) is { } decor ? Loc.T("UI.Travel.InspectText.17", decor.Name, decor.Year) : "") +
            (t.BuiltLevel ? Storeys.Name(t) + Loc.T("UI.Travel.InspectText.15") : "") +
            Stability.Summary(g, lookX, lookY, P.Z) +
            Mining.Summary(g, lookX, lookY, P.Z) +
            PlantSummary(lookX, lookY) +
            (Sim.CloudAt(g, lookX, lookY, P.Z) is { } cloud ? cloud + "\n" : "") +
            (a == null ? "" : InspectCreature(a)) +
            (t.ShelfId != 0 ? Loc.T("UI.Travel.InspectText.19") : i == null ? "" :
                Illusion(i)?.Hint ?? (i.Kind == Kind.Sign ? i.Inscription : Loc.T("UI.Travel.InspectText.20") + i.Label));
    }
    bool inspectingDetails;
    void StartInspect(int x, int y)
    {
        (lookX, lookY) = (x, y);
        inspectingDetails = false;
        page = Page.Inspect;
    }

    void LookKey(Keys k, bool shift, Item? focus = null)
    {
        var (dx, dy) = Direction(k);
        lookX = ClampX(Math.Clamp(lookX + dx * (shift ? 5 : 1), P.X - 20, P.X + 20));
        lookY = ClampY(Math.Clamp(lookY + dy * (shift ? 5 : 1), P.Y - 20, P.Y + 20));
        if (k == Keys.Escape || !shift && InspectKey(k)) { CloseMenu(); return; }
        if (k == Keys.Home) (lookX, lookY) = (P.X, P.Y);
        if (k == Keys.Enter && !Sim.CanSee(g, lookX, lookY)) { notice = Loc.T("UI.Travel.LookKey.01"); return; }
        if (k == Keys.Enter && Sim.CanSee(g, lookX, lookY))
        {
            List<Row> detail = [new(Loc.T("UI.Travel.LookKey.02") + TileName(g.At(lookX, lookY, P.Z)), InspectText())];
            if (g.At(lookX, lookY, P.Z).Trap is { Found: true } trap)
                detail.Insert(0, new("^  " + trap.Name, TrapInfo(trap), null, Coral));
            if (g.At(lookX, lookY, P.Z).BuiltLevel) detail.Insert(0, StoreyRow(lookX, lookY));
            if (g.At(lookX, lookY, P.Z).BridgeMaterial != null) detail.Insert(0, BridgeRow(lookX, lookY));
            if (Heritage.At(g, lookX, lookY, P.Z) is { } decor)
                detail.Insert(0, new(decor.Name, Heritage.Describe(g, decor), null, decor.Color));
            if (Construction.At(g, lookX, lookY, P.Z) is { } furnishing) detail.Insert(0, BuildingRow(furnishing));
            if (Errands.Board(g, g.At(lookX, lookY, P.Z)) is { } town) detail.Insert(0, BoardGuide(town));
            if (Farming.At(g, lookX, lookY, P.Z) is { } stand)
                detail.Insert(0, PlantRow(stand, () => page = Page.Inspect));
            if (g.Camps.Find(c => !c.Destroyed && c.X == lookX && c.Y == lookY && P.Z == 0) is { } camp)
                detail.Insert(0, new(camp.Name + Loc.T("UI.Travel.LookKey.03"), camp.Origin + Loc.T("UI.Travel.LookKey.04"), null, Coral));
            foreach (var corpse in g.Corpses.Where(b => b.X == lookX && b.Y == lookY && b.Z == P.Z))
            {
                var gear = g.Ground.Where(i => i.X == lookX && i.Y == lookY && i.Z == P.Z && corpse.Items.Contains(i.Id)).ToArray();
                if (gear.Length > 0)
                    detail.Add(new(corpse.Name + Loc.T("UI.Travel.LookKey.05"), Loc.T("UI.Travel.LookKey.06") + string.Join("\n", gear.Select(i => Illusion(i)?.Name ?? i.Label)) +
                        Loc.T("UI.Travel.LookKey.07"), null, Dim));
            }
            foreach (var a in g.Actors.Where(a => a.Alive && a.Distance(lookX, lookY, P.Z) == 0 && !Perception.Hidden(P, a)))
                detail.Insert(0, Illusion(a)?.InspectRow() ?? new Row($"{a.Glyph}  {a.DisplayName(g)}", Profile(a), null, a.Color));
            foreach (var field in Discipline.Covering(g, lookX, lookY, P.Z))
            {
                var f = field.Formula;
                string state = field.Armed ? Loc.T("UI.Travel.LookKey.08") : Loc.T("UI.Travel.LookKey.09");
                string targets = !f.Spell ? Loc.T("UI.Travel.LookKey.10") :
                    Discipline.Affects(g, f, field.Party, field.Hostile, P) ? Loc.T("UI.Travel.LookKey.11") : Loc.T("UI.Travel.LookKey.12");
                string dwell = "";
                if (f.Effects.Any(d => d.When == Trigger.滞在) && field.Entered.TryGetValue(P.Id, out long entered))
                    dwell = entered < 0 ? Loc.T("UI.Travel.LookKey.13") :
                        Loc.T("UI.Travel.LookKey.14", Math.Max(0, 2 - (g.Turn - entered)));
                detail.Insert(0, new($"{field.Symbol}  {f.Name}", Loc.T("UI.Travel.LookKey.15", state, field.End - g.Turn, targets, dwell) +
                    Discipline.Describe(f, field.Bonus), null, f.Effects.Any(d => Discipline.Harmful(d.Effect)) ? Coral : Aqua));
            }
            if (g.Site(g.At(lookX, lookY, P.Z).SiteId) is { } s) detail.Add(new(s.Name, SiteInfo(s)));
            if (P.X == lookX && P.Y == lookY) detail.Add(new("@  " + P.Name, Profile(P), null, Sun));
            var items = g.Ground.Where(i => i.X == lookX && i.Y == lookY && i.Z == P.Z).ToList();
            detail.InsertRange(0, items.Select(i => Illusion(i)?.InspectRow() ?? new Row($"{Symbol(i)}  {i.Label}",
                i.Kind == Kind.Sign ? (i.Inscription == "" ? Loc.T("UI.Travel.LookKey.16") : i.Inscription) : ItemText(i), null, Hue(i))));
            // A survey is read-only. Do not forward the original construction or harvesting callbacks.
            inspectingDetails = true;
            void ListTargets(int index)
            {
                Open(Loc.T("UI.Travel.ListTargets.01", Bearing(lookX, lookY)), detail.Select((entry, n) =>
                {
                    string description = entry.Choose == null ? entry.Text :
                        string.Join('\n', entry.Text.Split('\n').Where(line => !line.Contains("[Enter]"))).Trim();
                    var view = entry with { Text = description, Choose = null };
                    return view with
                    {
                        Choose = () => Open(Loc.T("UI.Travel.ListTargets.02") + entry.Name, [view],
                        () => ListTargets(n), 0, Loc.T("UI.Travel.ListTargets.03"))
                    };
                }), () => StartInspect(lookX, lookY), index, Loc.T("UI.Travel.ListTargets.04"));
            }
            ListTargets(focus == null ? 0 : Math.Max(0, items.IndexOf(focus)));
        }
    }


    void Mark(int x, int y, string name, bool guided = true)
    {
        g.MarkX = x; g.MarkY = y; g.MarkName = name; g.MarkGuided = guided; CloseMenu();
        string action = P.Z != 0 ? Loc.T("UI.Travel.Mark.01") : P.Distance(x, y) <= WalkLimit ? Loc.T("UI.Travel.Mark.02")
            : !guided && !g.ChartedAt(x, y) ? Loc.T("UI.Travel.Mark.03") : Loc.T("UI.Travel.Mark.04");
        g.Log(Loc.T("Log.Travel.Mark.01", name, Bearing(x, y), action));
    }

    const int WalkLimit = 400;
    bool SafeStep(Tile t) => t.Walkable && t.Terrain != Terrain.Lava &&
        (t.Flood == null || t.BridgeMaterial != null) && (!t.Aquatic || P.Z == 0 && Sim.CanFloat(P));
    static bool Road(Tile t) => t.BridgeMaterial != null || t.Terrain is Terrain.Road or Terrain.Bridge or Terrain.Stairs;
    bool Steep(Tile from, Tile to) => from.Height - to.Height > 2 && !Road(from) && !Road(to) &&
        !from.Aquatic && !to.Aquatic && !Sim.CanFly(P);

    // Bounded local search: never allocate a grid proportional to the world dimensions.
    void Travel(int tx, int ty)
    {
        CloseMenu(); BeginWalk(false);
        if (P.Z == 0 && P.Distance(tx, ty) > WalkLimit) { OfferPassage(tx, ty); return; }
        if (Here.Aquatic && P.Z < 0) { WalkReport(Loc.T("UI.Travel.Travel.01")); return; }
        PlanWalk(tx, ty);
    }

    void PlanWalk(int tx, int ty)
    {
        // A blind order may walk towards the fog, but route finding must not
        // probe its terrain. Stop the search at a square that will reveal the
        // first unknown sector, then plan again only after actually arriving.
        nextLeg = null;
        if (P.Z == 0)
            foreach (var (x, y) in Sim.Line(P.X, P.Y, tx, ty))
                if (!g.ChartedAt(x, y))
                {
                    nextLeg = (tx, ty);
                    (tx, ty) = (x, y);
                    break;
                }
        var start = (P.X, P.Y);
        var occupied = g.Actors.Where(a => a.Alive && a.Z == P.Z && P.Distance(a) <= WalkLimit + 20)
            .Select(a => (a.X, a.Y)).ToHashSet();
        var queue = new PriorityQueue<(int X, int Y), int>();
        Dictionary<(int, int), int> costs = new() { [start] = 0 };
        Dictionary<(int, int), (int, int)> from = [];
        queue.Enqueue(start, 0);
        bool Dangerous(int x, int y) => WalkHazard(x, y) != null;
        int reach = nextLeg == null && (occupied.Contains((tx, ty)) || !SafeStep(g.At(tx, ty, P.Z)) || Dangerous(tx, ty)) ? 1 : 0;
        if (reach == 1 && P.Distance(tx, ty) > 0) approach = (tx, ty);
        while (queue.TryDequeue(out var cell, out _) && costs.Count < 48_000)
        {
            bool arrived = nextLeg == null ? Math.Max(Math.Abs(cell.X - tx), Math.Abs(cell.Y - ty)) <= reach
                : Math.Abs(cell.X / AtlasScale - tx / AtlasScale) <= 1 && Math.Abs(cell.Y / AtlasScale - ty / AtlasScale) <= 1;
            if (arrived)
            {
                if (cell == start) { ReportArrival(); return; }
                var steps = new Stack<(int X, int Y)>();
                for (var k = cell; k != start; k = from[k]) steps.Push(k);
                foreach (var step in steps) route.Enqueue(step);
                return;
            }
            Tile prev = g.At(cell.X, cell.Y, P.Z);
            for (int dx = -1; dx <= 1; dx++) for (int dy = -1; dy <= 1; dy++)
            {
                int x = cell.X + dx, y = cell.Y + dy;
                if ((dx == 0 && dy == 0) || !g.Inside(x, y, P.Z) || P.Z == 0 && !g.ChartedAt(x, y) || occupied.Contains((x, y))) continue;
                Tile t = g.At(x, y, P.Z);
                if (!SafeStep(t) || P.Z != 0 && !t.Seen && !Sim.CanSee(g, x, y) || Dangerous(x, y)) continue;
                if (Steep(prev, t)) continue;
                int cost = costs[cell] + (Road(t) ? 10 : 13) + (dx * dy == 0 ? 0 : 3);
                if (cost >= costs.GetValueOrDefault((x, y), int.MaxValue)) continue;
                costs[(x, y)] = cost; from[(x, y)] = cell;
                int distance = Math.Max(Math.Abs(x - tx), Math.Abs(y - ty));
                queue.Enqueue((x, y), cost + 16 * distance);
            }
        }
        WalkReport(Loc.T("UI.Travel.PlanWalk.01"));
    }

    // Long voyages use the same clock as sleep. The ritual takes place at the
    // departure point and cannot be used to escape combat or enter a building.
    void OfferPassage(int x, int y)
    {
        bool onMap = page == Page.Atlas;
        void Cancel() { page = onMap ? Page.Atlas : Page.Play; }
        void Reject(string text) { notice = text; if (!onMap) g.Log(text); }
        if (!g.ChartedAt(x, y) && GuideAt(x, y) == null)
        {
            Reject(Loc.T("Log.Travel.OfferPassage.01"));
            return;
        }
        if (P.Bag.Any(Markets.Unpaid)) { Reject(UnpaidWarning); return; }
        if (P.Z != 0 || Here.Aquatic || Visible(12).Any(a => a.Hostile))
        { Reject(Loc.T("Log.Travel.OfferPassage.02")); return; }
        int cost = Talents.Cost(P, "渡りの術");
        if (P.Silenced > 0) { Reject(Loc.T("Log.Travel.OfferPassage.03")); return; }
        if (!Mana.CanPay(g, P, cost)) { Reject(Loc.T("Log.Travel.OfferPassage.04", cost)); return; }
        if (g.At(x, y).Aquatic) { Reject(Loc.T("Log.Travel.OfferPassage.05")); return; }
        int range = Talents.TravelRange(P);
        int turns = Math.Max(1, (P.Distance(x, y) + range - 1) / range);
        string name = DestinationName(x, y);
        int penalty = Mana.VitalCost(P, cost);
        string price = penalty == 0 ? $"{cost} MP" : Loc.T("UI.Travel.OfferPassage.01", P.Mp, penalty);
        string warning = penalty == 0 ? "" : $"\n{Sim.VitalStatus(P)}" +
            (penalty >= P.VitalHp ? Loc.T("UI.Travel.OfferPassage.02") : "") + Loc.T("UI.Travel.OfferPassage.03");
        Confirm(Loc.T("UI.Travel.OfferPassage.04", name, Bearing(x, y)), Loc.T("UI.Travel.OfferPassage.05", Talents.SpellLevel(P, "渡りの術"), range, price, turns * Game.MinutesPerTurn, warning), () => Act(() =>
        {
            int loss = Mana.Reserve(g, P, "渡りの術", cost);
            for (int i = 0; i < turns; i++)
            {
                int hp = P.Hp.Sum();
                Sim.Tick(g);
                if (!P.Alive || P.Sleep > 0 || Sim.Immobilized(P) || Sim.Controlled(P) || P.Hp.Sum() < hp || Visible(12).Any(a => a.Hostile))
                { if (P.Alive) g.Log(Loc.T("Log.Travel.OfferPassage.06")); return Mana.Complete(g, loss); }
            }
            var party = g.Actors.Where(a => a.Alive && a.Companion && P.Distance(a) <= 5).Prepend(P).ToArray();
            var spots = new List<(int X, int Y)>();
            var occupied = g.Actors.Where(a => a.Alive && a.Z == 0).Select(a => (a.X, a.Y)).ToHashSet();
            // Prefer the north/south entrance on a main street.
            for (int r = 0; r <= 24 && spots.Count < party.Length; r++)
            {
                for (int i = 0; i <= 2 * r; i++)
                {
                    int d = i % 2 == 0 ? i / 2 : -(i + 1) / 2;
                    foreach (var p in new[] { (x + d, y - r), (x + d, y + r), (x - r, y + d), (x + r, y + d) })
                    {
                        var tile = g.At(p.Item1, p.Item2);
                        if (tile.SiteId != 0 || !tile.Walkable || tile.Aquatic || tile.Terrain == Terrain.Lava || !occupied.Add(p)) continue;
                        spots.Add(p);
                    }
                }
            }
            if (spots.Count < party.Length) { g.Log(Loc.T("Log.Travel.OfferPassage.07")); return Mana.Complete(g, loss); }
            for (int i = 0; i < party.Length; i++) (party[i].X, party[i].Y) = spots[i];
            foreach (var traveler in party) Sim.Arrive(g, traveler);
            Talents.TrainSpell(g, P, "渡りの術");
            g.MarkX = x; g.MarkY = y; g.MarkName = name; g.MarkGuided = true;
            g.Log(Loc.T("Log.Travel.OfferPassage.08", name));
            return Mana.Complete(g, loss);
        }, false), Cancel);
    }
}

