namespace Resanagia;

internal sealed partial class Adventure
{
    const int RunLimit = 20;
    static readonly string UnpaidWarning = Loc.T("UI.Walking.UnpaidWarning.01");
    bool running;
    int walkZ;
    long walkHits;
    int walkWarning;
    (int X, int Y)? departure, unknown, approach, nextLeg;
    string WalkingHint => (running ? Loc.T("UI.Walking.WalkingHint.01") : Loc.T("UI.Walking.WalkingHint.02")) + Loc.T("UI.Walking.WalkingHint.03");

    void BeginWalk(bool straight)
    {
        route.Clear();
        running = straight;
        departure = (P.X, P.Y);
        walkZ = P.Z;
        walkHits = g.PlayerHits;
        walkWarning = g.FlasiaAlerts;
        unknown = approach = nextLeg = null;
    }

    internal bool CanHoldDirection(Keys key) => page == Page.Play && !PendingInput && !Editing &&
        !Walking && Direction(key) != (0, 0);

    // The first press is still a manual move (including a bump attack or a
    // trap prompt). Only subsequent steps are subject to walking safeguards.
    internal bool StepHeld(Keys key, bool first)
    {
        if (!CanHoldDirection(key)) return false;
        var (dx, dy) = Direction(key);
        int x = P.X + dx, y = P.Y + dy;
        if (first) BeginWalk(false);
        else if ((WalkInterruption() ?? BlockedStep(x, y)) is { } reason)
        {
            g.Log(Loc.T("UI.Walking.StopWalking.01") + reason);
            return false;
        }
        Key(key);
        return CanHoldDirection(key) && P.Alive && P.Distance(x, y, walkZ) == 0 &&
            walkWarning == g.FlasiaAlerts && walkHits == g.PlayerHits;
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
            ? Loc.T("UI.Walking.WalkReport.01") + Game.BearingFrom(start.X, start.Y, P.X, P.Y) : "";
        string mode = Loc.T(running ? "Log.Walking.WalkReport.01" : "Log.Walking.WalkReport.02");
        g.Log(Loc.T("Log.Walking.Report", text, mode, Whereabouts(P), progress));
    }

    public void StopWalking(string reason)
    {
        if (!Walking) return;
        route.Clear();
        WalkReport(Loc.T("UI.Walking.StopWalking.01") + reason);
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
                if (!field.Formula.Spell) return Loc.T("UI.Walking.WalkHazard.01");
                if (!Discipline.Affects(g, field.Formula, field.Party, field.Hostile, P)) continue;
                if (field.Armed) return Loc.T("UI.Walking.WalkHazard.02");
                if (field.Formula.Effects.Any(d => Discipline.Harmful(d.Effect))) return Loc.T("UI.Walking.WalkHazard.03");
            }
        if (Farming.At(g, x, y, z) is { Dangerous: true } plant && plant.Mature(g) &&
            PlantKnowledge.KnowsEffect(P, plant.Species)) return Loc.T("UI.Walking.WalkHazard.04");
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
        if (P.Z != walkZ) return Loc.T("UI.Walking.WalkInterruption.01");
        if (P.Confusion > 0) return Loc.T("UI.Walking.WalkInterruption.02");
        if (P.CharmTurns > 0) return Loc.T("Charm.Stop");
        if (g.PlayerHits != walkHits) return Loc.T("UI.Walking.WalkInterruption.03");
        if (Sim.Immobilized(P) || P.Sleep > 0) return Loc.T("UI.Walking.WalkInterruption.04");
        if (P.Hunger <= 15) return Loc.T("UI.Walking.WalkInterruption.05");
        if (P.Rest <= Game.TurnsPerHour) return Loc.T("Fatigue.Stop");
        if (Here.Aquatic && P.Z < 0) return Loc.T("UI.Walking.WalkInterruption.06");
        if (Visible(8).FirstOrDefault(a => a.Hostile) is { } enemy)
            return Loc.T("UI.Walking.WalkInterruption.07", Bearing(enemy.X, enemy.Y));
        return null;
    }

    string? BlockedStep(int x, int y)
    {
        if (P.Distance(x, y) != 1) return Loc.T("UI.Walking.BlockedStep.01");
        if (!g.Inside(x, y, P.Z)) return Loc.T("UI.Walking.BlockedStep.02");
        string ahead = Bearing(x, y);
        if (unknown == (x, y)) return Loc.T("UI.Walking.BlockedStep.03", ahead);
        var to = g.At(x, y, P.Z);
        if (g.Occupant(x, y, P.Z) is { } actor &&
            (!Sim.CanTradePlaces(g, actor, to, Here) || WalkHazard(P.X, P.Y) != null))
            return Loc.T("UI.Walking.BlockedStep.04", ahead);
        if (to.Open) return Loc.T("UI.Walking.BlockedStep.05", ahead);
        if (!to.Passable) return Loc.T("UI.Walking.BlockedStep.06", ahead);
        if (to.Terrain == Terrain.Lava) return Loc.T("UI.Walking.BlockedStep.07", ahead);
        if (!SafeStep(to)) return to.Flood != null ? Loc.T("UI.Walking.BlockedStep.08", ahead) : Loc.T("UI.Walking.BlockedStep.09", ahead);
        if (Steep(Here, to)) return Loc.T("UI.Walking.BlockedStep.10", ahead);
        if (WalkHazard(x, y) is { } hazard) return Loc.T("UI.Walking.BlockedStep.11", ahead, hazard);
        foreach (var item in P.Bag)
        {
            if (!Markets.Unpaid(item)) continue;
            var owner = g.Actors.Find(a => a.Id == item.ShopId);
            if (owner is not { Alive: true } || !Markets.InsideShop(g, owner, x, y, P.Z)) return UnpaidWarning;
        }
        if (running && Junction(x, y, to)) return Loc.T("UI.Walking.BlockedStep.12", ahead);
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
        if (walkWarning != g.FlasiaAlerts) { route.Clear(); return; }
        if (WalkInterruption() is { } interruption) { StopWalking(interruption); return; }
        if (P.Distance(x, y) != 0) { StopWalking(Loc.T("UI.Walking.StepRoute.01")); return; }
        route.Dequeue();
        if (!Walking && nextLeg is { } goal) PlanWalk(goal.X, goal.Y);
        else if (!Walking) ReportArrival();
    }

    void ReportArrival()
    {
        if (approach is { } goal)
            WalkReport(Loc.T("UI.Walking.ReportArrival.01") + BlockedStep(goal.X, goal.Y));
        else WalkReport(running ? Loc.T("UI.Walking.ReportArrival.02", RunLimit) : Loc.T("UI.Walking.ReportArrival.03"));
    }
}
