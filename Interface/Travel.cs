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
        ? z == 0 ? "水面" : $"水面下{-z}層" : Game.LevelName(z);
    string Whereabouts(Actor a)
    {
        var t = g.At(a.X, a.Y, a.Z);
        string area = g.ChartedAt(a.X, a.Y) ? g.Site(t.SiteId)?.Name ?? Biomes[(int)t.Biome] : "未踏の地";
        string direction = g.AwaitingHeir || P.Distance(a.X, a.Y) == 0 ? "" : "   " + Bearing(a.X, a.Y);
        return $"{area}   {TravelLayer(t, a.Z)}{direction}";
    }
    string DestinationName(int x, int y)
    {
        if (!g.ChartedAt(x, y)) return GuideAt(x, y) ?? "未踏の地";
        var t = g.At(x, y);
        return Known().FirstOrDefault(s => s.Id == t.SiteId)?.Name ?? Biomes[(int)t.Biome] + "の目的地";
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
        string extent = s.EndZ == 0 ? "" : "  /  " + Game.LevelName(s.EndZ) + "まで";
        return Justice.Notice(g, s) + $"{Places[(int)s.Kind]}{extent}{limit}   {n?.Name}\n{s.Description}" + (s.Tribute == "" ? "" : $"\n交換品  {s.Tribute}") +
            (!includeOrigin || s.Origin.Length == 0 ? "" : $"\n{s.Founded}年  {s.Origin}") +
            (s.IsTown ? "\n" + Technology.Summary(g, s.Id, false) : "");
    }
    string InspectText()
    {
        if (!Sim.CanSee(g, lookX, lookY)) return "見えない。";
        Tile t = g.At(lookX, lookY, P.Z);
        var a = g.Occupant(lookX, lookY, P.Z);
        if (a != null && Perception.Hidden(P, a)) a = null;
        var i = g.Ground.FirstOrDefault(i => i.X == lookX && i.Y == lookY && i.Z == P.Z);
        int depth = g.DropDepth(lookX, lookY, P.Z);
        string feature = t.Aquatic ? $"水深 {t.Depth} 層  /  水底まで {t.Depth + P.Z} 層" : t.Open ? $"落差 {depth}階分  {Game.LevelName(P.Z - depth)}へ落下" : t.Up ? "[PgUp] 上る" : t.Down ? "[PgDn] 下りる" : t.Facility != Facility.None ? Facilities[(int)t.Facility] : P.Z == 0 ? "地表" : "";
        if (t.Flood != null && t.BridgeMaterial == null)
            feature = (t.Terrain == Terrain.Lava ? "流れ込んだ溶岩" : "浸水した場所") + (t.Up ? "  [PgUp] 上る" : "");
        if (Sim.FlowHint(g, lookX, lookY, P.Z) is { Length: > 0 } flow) feature += "\n" + flow;
        string altitude = P.Z == 0 ? $"標高 {t.Height}" : TravelLayer(t, P.Z);
        string warnings = t.Trap is { Found: true } trap ? $"^  {trap.Name}  [c] 解除\n" : "";
        if (g.Ground.Any(box => box.X == lookX && box.Y == lookY && box.Z == P.Z && box.Trap is { Found: true }))
            warnings += "=  容器に罠  [c] 解除\n";
        return $"{TileName(t)}   {altitude}\n" + (feature.Length == 0 ? "" : feature + "\n") +
            warnings +
            (Discipline.At(g, lookX, lookY, P.Z) is { } field ? $"{field.Symbol}  {field.Formula.Name}\n残り {field.End - g.Turn} ターン\n" : "") +
            (Errands.Board(g, t) != null ? "?  依頼掲示板  [Shift+J]\n" : "") +
            (t.BridgeMaterial != null ? Bridges.Name(t) + "  [Enter] 詳細\n" : "") +
            (Construction.At(g, lookX, lookY, P.Z) is { } work ? work.Name + "  [2] 建築と家具\n" : "") +
            (Heritage.At(g, lookX, lookY, P.Z) is { } decor ? $"{decor.Name}\n{decor.Year}年   [Enter] 家具の来歴\n" : "") +
            (t.BuiltLevel ? Storeys.Name(t) + "  [Enter] 詳細\n" : "") +
            Stability.Summary(g, lookX, lookY, P.Z) +
            Mining.Summary(g, lookX, lookY, P.Z) +
            PlantSummary(lookX, lookY) +
            (Sim.CloudAt(g, lookX, lookY, P.Z) is { } cloud ? cloud + "\n" : "") +
            (a == null ? "" : $"{a.Name}  {a.Species}\n知識  {CreatureLore.Label(g, a)}\n") +
            (t.ShelfId != 0 ? "商品棚  [G] 品を取る" : i == null ? "" : i.Kind == Kind.Sign ? i.Inscription : "地面  " + i.Label);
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
        if (k == Keys.Enter && !Sim.CanSee(g, lookX, lookY)) { notice = "視界外のため調査できません。"; return; }
        if (k == Keys.Enter && Sim.CanSee(g, lookX, lookY))
        {
            List<Row> detail = [new("地形    " + TileName(g.At(lookX, lookY, P.Z)), InspectText())];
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
                detail.Insert(0, new(camp.Name + "の旗", camp.Origin + "\n\n周囲の賊を倒し、旗の隣で [Shift+B] を押すと根城を壊せる。", null, Coral));
            foreach (var corpse in g.Corpses.Where(b => b.X == lookX && b.Y == lookY && b.Z == P.Z))
            {
                var gear = g.Ground.Where(i => i.X == lookX && i.Y == lookY && i.Z == P.Z && corpse.Items.Contains(i.Id)).ToArray();
                if (gear.Length > 0)
                    detail.Add(new(corpse.Name + "の遺品", "地面に残る装備\n" + string.Join("\n", gear.Select(i => i.Label)) +
                        "\n\n賊は遺品を奪い、根城に持ち帰る。", null, Dim));
            }
            foreach (var a in g.Actors.Where(a => a.Alive && a.Distance(lookX, lookY, P.Z) == 0 && !Perception.Hidden(P, a)))
                detail.Insert(0, new($"{a.Glyph}  {a.Name}", Profile(a), null, a.Color));
            foreach (var field in Discipline.Covering(g, lookX, lookY, P.Z))
            {
                var f = field.Formula;
                string state = field.Armed ? "作動待ち" : "残留中";
                string targets = !f.Spell ? "誰にでも作用" :
                    Discipline.Affects(g, f, field.Party, field.Hostile, P) ? "あなたも対象" : "あなたは対象外";
                string dwell = "";
                if (f.Effects.Any(d => d.When == Trigger.滞在) && field.Entered.TryGetValue(P.Id, out long entered))
                    dwell = entered < 0 ? "\n今回の滞在は判定済み。" :
                        $"\nあなたの滞在判定まで あと {Math.Max(0, 2 - (g.Turn - entered))} ターン。";
                detail.Insert(0, new($"{field.Symbol}  {f.Name}", $"{state}    残り {field.End - g.Turn} ターン\n{targets}{dwell}\n\n" +
                    Discipline.Describe(f, field.Bonus), null, f.Effects.Any(d => Discipline.Harmful(d.Effect)) ? Coral : Aqua));
            }
            if (g.Site(g.At(lookX, lookY, P.Z).SiteId) is { } s) detail.Add(new(s.Name, SiteInfo(s)));
            if (P.X == lookX && P.Y == lookY) detail.Add(new("@  " + P.Name, Profile(P), null, Sun));
            var items = g.Ground.Where(i => i.X == lookX && i.Y == lookY && i.Z == P.Z).ToList();
            detail.InsertRange(0, items.Select(i => new Row($"{Symbol(i)}  {i.Label}",
                i.Kind == Kind.Sign ? (i.Inscription == "" ? "何も書かれていない。" : i.Inscription) : ItemText(i), null, Hue(i))));
            // A survey is read-only. Do not forward the original construction or harvesting callbacks.
            inspectingDetails = true;
            void ListTargets(int index)
            {
                Open($"調査   {Bearing(lookX, lookY)}    /    対象を選ぶ", detail.Select((entry, n) =>
                {
                    string description = entry.Choose == null ? entry.Text :
                        string.Join('\n', entry.Text.Split('\n').Where(line => !line.Contains("[Enter]"))).Trim();
                    var view = entry with { Text = description, Choose = null };
                    return view with
                    {
                        Choose = () => Open("調査    /    " + entry.Name, [view],
                        () => ListTargets(n), 0, "[;] 調査を終える")
                    };
                }), () => StartInspect(lookX, lookY), index, "[Enter] 詳細    [;] 調査を終える");
            }
            ListTargets(focus == null ? 0 : Math.Max(0, items.IndexOf(focus)));
        }
    }


    void Mark(int x, int y, string name, bool guided = true)
    {
        g.MarkX = x; g.MarkY = y; g.MarkName = name; g.MarkGuided = guided; CloseMenu();
        string action = P.Z != 0 ? "地表へ戻る" : P.Distance(x, y) <= WalkLimit ? "歩いて向かう"
            : !guided && !g.ChartedAt(x, y) ? "400歩以内で探索" : "渡りの術を確認";
        g.Log($"「{name}」に目印を付けた。 {Bearing(x, y)}   [U] {action}");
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
        if (Here.Aquatic && P.Z < 0) { WalkReport("水中では [PgUp] で浮上しよう。"); return; }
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
        WalkReport("安全に歩ける道が見つからない。水を渡るなら [Y] で筏を用意しよう。");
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
            Reject("未踏の地には案内が必要だ。400歩以内なら [U] で歩いて探索できる。");
            return;
        }
        if (P.Bag.Any(Markets.Unpaid)) { Reject(UnpaidWarning); return; }
        if (P.Z != 0 || Here.Aquatic || Visible(12).Any(a => a.Hostile))
        { Reject("渡りの術は地表の陸地で唱えよう。敵の近くでは使えない。"); return; }
        int cost = Talents.Cost(P, "渡りの術");
        if (P.Silenced > 0) { Reject("沈黙しているため渡りの術を唱えられない。"); return; }
        if (!Mana.CanPay(g, P, cost)) { Reject($"渡りの術には {cost} MP が必要だ。"); return; }
        if (g.At(x, y).Aquatic) { Reject("水面には着地できない。陸地を選ぼう。"); return; }
        int range = Talents.TravelRange(P);
        int turns = Math.Max(1, (P.Distance(x, y) + range - 1) / range);
        string name = DestinationName(x, y);
        int penalty = Mana.VitalCost(P, cost);
        string price = penalty == 0 ? $"{cost} MP" : $"{P.Mp} MP と全体HP {penalty}";
        string warning = penalty == 0 ? "" : $"\n{Sim.VitalStatus(P)}" +
            (penalty >= P.VitalHp ? "   意識を失うおそれがある。" : "") + "\n中断しても代償は戻らない。";
        Confirm($"渡りの術   /   {name}   {Bearing(x, y)}", $"渡りの術  Lv {Talents.SpellLevel(P, "渡りの術")}    5 分ごとに {range} 歩\n{price} を使って {turns * 5} 分間詠唱する。{warning}\nその間も世界は動き、敵が近づくと中断する。\n\n近くの仲間と一緒に陸地へ渡る。遺跡や街には外から歩いて入る。", () => Act(() =>
        {
            int loss = Mana.Reserve(g, P, "渡りの術", cost);
            for (int i = 0; i < turns; i++)
            {
                int hp = P.Hp.Sum();
                Sim.Tick(g);
                if (!P.Alive || Sim.Immobilized(P) || P.Hp.Sum() < hp || Visible(12).Any(a => a.Hostile))
                { if (P.Alive) g.Log("危険を感じて詠唱を中断した。"); return Mana.Complete(g, loss); }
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
            if (spots.Count < party.Length) { g.Log("安全な着地点がない。"); return Mana.Complete(g, loss); }
            for (int i = 0; i < party.Length; i++) (party[i].X, party[i].Y) = spots[i];
            foreach (var traveler in party) Sim.Arrive(g, traveler);
            Talents.TrainSpell(g, P, "渡りの術");
            g.MarkX = x; g.MarkY = y; g.MarkName = name; g.MarkGuided = true;
            g.Log($"風に乗って{name}付近に降り立った。  [U] 目印へ歩く");
            return Mana.Complete(g, loss);
        }, false), Cancel);
    }
}

