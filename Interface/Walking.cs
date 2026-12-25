namespace Resanagia;

internal sealed partial class Adventure
{
    const int RunLimit = 20;
    const string UnpaidWarning = "未払いの品あり。[T] で店主に支払うか、[I] で返品しよう。";
    bool running;
    int walkZ;
    long walkHits;
    (int X, int Y)? departure, unknown, approach, nextLeg;
    string WalkingHint => (running ? "連続歩行中" : "目的地へ移動中") + "    任意のキーで停止    [Esc] 一時停止メニュー";

    void BeginWalk(bool straight)
    {
        route.Clear();
        running = straight;
        departure = (P.X, P.Y);
        walkZ = P.Z;
        walkHits = g.PlayerHits;
        unknown = approach = nextLeg = null;
    }

    void StartRun(int dx, int dy)
    {
        if (page != Page.Play || Math.Max(Math.Abs(dx), Math.Abs(dy)) != 1) return;
        BeginWalk(true);
        // Freeze the limit of known terrain now. A step reveals fresh cells
        // but must not silently extend the player's order into that area.
        for (int i = 1; i <= RunLimit; i++)
        {
            int x = P.X + dx * i, y = P.Y + dy * i;
            route.Enqueue((x, y));
            if (!g.Inside(x, y, walkZ)) break;
            if (!g.At(x, y, walkZ).Seen && !Sim.CanSee(g, x, y))
            {
                unknown = (x, y);
                break;
            }
        }
    }

    void WalkReport(string text)
    {
        string progress = departure is { } start && P.Distance(start.X, start.Y) > 0
            ? "  出発点から" + Game.BearingFrom(start.X, start.Y, P.X, P.Y) : "";
        g.Log($"{(running ? "連続歩行" : "自動移動")}  {Whereabouts(P)}{progress}  {text}");
    }

    public void StopWalking(string reason)
    {
        if (!Walking) return;
        route.Clear();
        WalkReport("停止。 " + reason);
    }

    // Shared by the path search and the just-in-time check before each step.
    string? WalkHazard(int x, int y)
    {
        int z = P.Z;
        if (g.At(x, y, z).Trap is { Found: true } trap) return trap.Name;
        if (g.Clouds.Count > 0 && Sim.CloudAt(g, x, y, z) is { } cloud) return cloud;
        if (g.Fields.Count > 0)
            foreach (var field in Discipline.Covering(g, x, y, z))
            {
                if (!field.Formula.Spell) return "薬液";
                if (!Discipline.Affects(g, field.Formula, field.Party, field.Hostile, P)) continue;
                if (field.Armed) return "罠";
                if (field.Formula.Effects.Any(d => Discipline.Harmful(d.Effect))) return "危険な魔法";
            }
        if (Farming.At(g, x, y, z) is { Dangerous: true } plant && plant.Mature(g)) return "危険な植物";
        return null;
    }

    // Count separate paths around a junction, not every direction that
    // happens to be open. A meadow or an open room is not an intersection.
    static readonly (int Dx, int Dy)[] AroundStep =
        [(0, -1), (1, -1), (1, 0), (1, 1), (0, 1), (-1, 1), (-1, 0), (-1, -1)];

    bool Junction(int x, int y, Tile center)
    {
        int roads = 0, paths = 0;
        bool previous = false, previousRoad = false;
        for (int i = 0; i <= AroundStep.Length; i++)
        {
            var (dx, dy) = AroundStep[i % AroundStep.Length];
            var t = g.At(x + dx, y + dy, P.Z);
            bool known = t.Seen || Sim.CanSee(g, x + dx, y + dy);
            bool road = known && Road(t);
            if (i != 0 && !previousRoad && road) roads++;
            bool open = known && SafeStep(t);
            if (i != 0 && !previous && open) paths++;
            (previous, previousRoad) = (open, road);
        }
        return Road(center) && roads >= 3 || paths >= 3;
    }

    string? WalkInterruption()
    {
        if (P.Z != walkZ) return "階が変わった。";
        if (P.Confusion > 0) return "混乱して道をたどれない。";
        if (g.PlayerHits != walkHits) return "負傷した。[h] で体調を確認しよう。";
        if (Sim.Immobilized(P) || P.Sleep > 0) return "体を動かせない。";
        if (P.Hunger <= 15) return "空腹だ。[I] で食料を確認しよう。";
        if (Here.Aquatic && P.Z < 0) return "水中では [PgUp] で浮上しよう。";
        if (Visible(8).FirstOrDefault(a => a.Hostile) is { } enemy)
            return $"{Bearing(enemy.X, enemy.Y)}に敵がいる。";
        return null;
    }

    string? BlockedStep(int x, int y)
    {
        if (P.Distance(x, y) != 1) return "予定した道から外れた。";
        if (!g.Inside(x, y, P.Z)) return "この先に足場がない。";
        string ahead = Bearing(x, y);
        if (unknown == (x, y)) return $"{ahead}は歩き始めた時に見えていなかった。";
        if (g.Occupant(x, y, P.Z) != null) return $"{ahead}に生き物がいる。";
        var to = g.At(x, y, P.Z);
        if (to.Open) return $"{ahead}に落下の危険がある。";
        if (!to.Walkable) return $"{ahead}は通れない。";
        if (to.Terrain == Terrain.Lava) return $"{ahead}に溶岩。";
        if (!SafeStep(to)) return to.Flood != null ? $"{ahead}は浸水している。" : $"{ahead}は水中に沈む危険がある。";
        if (Steep(Here, to)) return $"{ahead}に危険な落差がある。";
        if (WalkHazard(x, y) is { } hazard) return $"{ahead}に{hazard}。[;] で確認しよう。";
        foreach (var item in P.Bag)
        {
            if (!Markets.Unpaid(item)) continue;
            var owner = g.Actors.Find(a => a.Id == item.ShopId);
            if (owner is not { Alive: true } || !Markets.InsideShop(g, owner, x, y, P.Z)) return UnpaidWarning;
        }
        if (running && Junction(x, y, to)) return $"{ahead}に分岐がある。";
        return null;
    }

    public void StepRoute()
    {
        if (!Walking) return;
        if (page != Page.Play || !P.Alive) { route.Clear(); return; }
        var (x, y) = route.Peek();
        if ((WalkInterruption() ?? BlockedStep(x, y)) is { } reason)
        {
            StopWalking(reason);
            return;
        }
        // The normal action handles speed, fractional time, followers and
        // encounters. Death and victory cancel the route there as well.
        Act(() => Sim.Move(g, x - P.X, y - P.Y));
        if (!Walking) return;
        if (WalkInterruption() is { } interruption) { StopWalking(interruption); return; }
        if (P.Distance(x, y) != 0) { StopWalking("予定した道から外れた。"); return; }
        route.Dequeue();
        if (!Walking && nextLeg is { } goal) PlanWalk(goal.X, goal.Y);
        else if (!Walking) ReportArrival();
    }

    void ReportArrival()
    {
        if (approach is { } goal)
            WalkReport("目的地の隣で停止。 " + BlockedStep(goal.X, goal.Y));
        else WalkReport(running ? $"同じ方向に{RunLimit}歩進んだ。" : "目的地に着いた。");
    }
}
