namespace Resanagia;

public partial class Actor
{
    public string LastPlan = "", LastMaterial = "";
}

internal static class Fieldwork
{
    // Tasks take whole world ticks. Keep the clock used for
    // fractional movement intact and never spend an extra action on success.
    static int Duration(Actor p, int work, int rate) =>
        Math.Max(1, (int)Math.Ceiling(work * 100.0 / (Math.Max(50, rate) * Sim.Speed(p))));

    public static int ToolRating(Item tool) => (tool.EffectivePower * 30 + tool.Level + (int)tool.Rarity * 10) * ToolUses.Rate(tool) / 100;

    public static int DigTime(Actor p, Mining.Work job, Item tool)
    {
        bool wood = job.Tool == Mining.Axe;
        int difficulty = job.Down(p) ? 960 : wood ? 600 : 740;
        int rate = 25 + (job.Selected == tool ? job.Rating : ToolRating(tool)) + 5 * Stats.Value(p, Stat.筋力) + 3 * Stats.Value(p, Stat.耐久) +
            2 * Talents.Level(p, wood ? Talent.伐採 : Talent.採掘);
        return Duration(p, difficulty, rate);
    }

    public static int BuildTime(Actor p, BuildingPlan plan, WorkshopPart part) => BuildTime(p, plan, part.Material);

    public static int BuildTime(Actor p, BuildingPlan plan, MaterialDef material)
    {
        int effort = material.Group switch
        {
            "wood" => 140,
            "metal" => 260,
            "stone" => 300,
            "gem" => 350,
            _ => 120
        };
        int work = 160 + plan.Units * (effort + material.WeightPercent) +
            90 * plan.Extras.Sum(c => c.Amount);
        int rate = 35 + 6 * Stats.Value(p, Stat.器用) + 4 * Stats.Value(p, Stat.筋力) +
            2 * Talents.Level(p, Talent.道具製作);
        return Duration(p, work, rate);
    }

    internal static bool Complete(Game g, int duration, string task, Func<bool> commit)
    {
        var p = g.Player;
        if (!p.Alive || Sim.Immobilized(p) || p.Sleep > 0) return false;
        var start = (p.X, p.Y, p.Z);
        int health = p.Hp.Sum();
        for (int turn = 1; turn <= duration; turn++)
        {
            Sim.Tick(g);
            if (!p.Alive) return false;
            if (Sim.Immobilized(p) || Sim.Controlled(p) || p.Sleep > 0 || p.Hp.Sum() < health || start != (p.X, p.Y, p.Z))
            {
                g.Log(Loc.T("Log.Fieldwork.Complete.01", task, turn * Game.MinutesPerTurn));
                return false;
            }
            health = p.Hp.Sum();
        }
        // Re-check the cell and supplies at completion. Someone may have
        // stepped onto a building site during the work.
        g.Log(Loc.T("Log.Fieldwork.Complete.02", task, duration * Game.MinutesPerTurn));
        return commit();
    }

    public static bool Dig(Game g, int dx, int dy)
    {
        var p = g.Player;
        int x = p.X + dx, y = p.Y + dy, z = p.Z - (dx == 0 && dy == 0 ? 1 : 0);
        if (!g.Inside(x, y) || z < Game.MinZ) { g.Log(Loc.T("Log.Fieldwork.Dig.01")); return false; }
        if (z == p.Z && g.At(x, y, z).Pillar is { } id)
        {
            var material = MaterialDefinitions.All[id];
            string required = material.Group == "wood" ? Mining.Axe : Mining.Pick;
            if (Mining.BestTool(g, required, id, out int rating) is not { } cutter)
            {
                g.Log(Loc.T("Log.Fieldwork.Dig.02", ItemDefinitions.All[required].Name));
                return false;
            }
            int duration = DigTime(p, new(x, y, z, required, null, 0, "") { Selected = cutter, Rating = rating }, cutter);
            return Complete(g, duration, Loc.T("Log.Fieldwork.Pillar", material.Name), () =>
            {
                var t = z == 0 ? g.Pin(x, y) : g.At(x, y, z);
                if (t.Pillar != id || Mining.BestTool(g, required, id, out _) is not { } used) return false;
                t.Pillar = null;
                ToolUses.Used(g, used, required, x, y, z);
                Talents.Train(g, p, required == Mining.Axe ? Talent.伐採 : Talent.採掘);
                g.Log(Loc.T("Log.Fieldwork.Dig.03", material.Name));
                Markets.BreakPillar(g, t);
                Stability.Changed(g, x, y, z);
                return true;
            });
        }
        var work = Mining.Inspect(g, x, y, z);
        if (work.Error != "") { g.Log(work.Error); return false; }
        var tool = work.Selected!;
        return Complete(g, DigTime(p, work, tool), Loc.T("Log.Fieldwork.Tool", tool.Name),
            () => Mining.Dig(g, x, y, z));
    }

    public static bool Build(Game g, BuildingPlan plan, WorkshopPart part, int x, int y)
    {
        var p = g.Player;
        string reason = Construction.Requirements(g, plan, part, x, y);
        if (reason != "") { g.Log(reason); return false; }
        if (!Complete(g, BuildTime(p, plan, part), Loc.T("Log.Fieldwork.Build", part.Material.Name, plan.Name),
            () => Construction.Build(g, plan.Id, part.Id, x, y))) return false;
        p.LastPlan = plan.Id;
        p.LastMaterial = part.Id;
        p.LastDesign = null;
        return true;
    }
}
