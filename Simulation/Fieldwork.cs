namespace Resanagia;

public partial class Actor
{
    public string LastPlan = "", LastMaterial = "";
}

internal static class Fieldwork
{
    // Tasks take whole five-minute intervals. Keep the clock used for
    // fractional movement intact and never spend an extra action on success.
    static int Duration(Actor p, int work, int rate) =>
        Math.Max(1, (int)Math.Ceiling(work * 100.0 / (Math.Max(50, rate) * Sim.Speed(p))));

    public static int ToolRating(Item tool) => tool.Power * 30 + tool.Level + (int)tool.Rarity * 10;

    public static int DigTime(Actor p, Mining.Work job, Item tool)
    {
        bool wood = job.Tool == Mining.Axe;
        int difficulty = job.Down(p) ? 960 : wood ? 600 : 740;
        int rate = 25 + ToolRating(tool) + 5 * Stats.Value(p, Stat.筋力) + 3 * Stats.Value(p, Stat.耐久) +
            2 * Talents.Level(p, wood ? Talent.伐採 : Talent.採掘);
        return Duration(p, difficulty, rate);
    }

    public static int BuildTime(Actor p, BuildingPlan plan, WorkshopPart part)
    {
        int effort = part.Material.Group switch
        {
            "wood" => 140,
            "metal" => 260,
            "stone" => 300,
            "gem" => 350,
            _ => 120
        };
        int work = 160 + plan.Units * (effort + part.Material.WeightPercent) +
            90 * plan.Extras.Sum(c => c.Amount);
        int rate = 35 + 6 * Stats.Value(p, Stat.器用) + 4 * Stats.Value(p, Stat.筋力) +
            2 * Talents.Level(p, Talent.道具製作);
        return Duration(p, work, rate);
    }

    static bool Complete(Game g, int duration, string task, Func<bool> commit)
    {
        var p = g.Player;
        if (!p.Alive || Sim.Immobilized(p) || p.Sleep > 0) return false;
        var start = (p.X, p.Y, p.Z);
        int health = p.Hp.Sum();
        for (int turn = 1; turn <= duration; turn++)
        {
            Sim.Tick(g);
            if (!p.Alive) return false;
            if (Sim.Immobilized(p) || p.Sleep > 0 || p.Hp.Sum() < health || start != (p.X, p.Y, p.Z))
            {
                g.Log($"{task}を中断した。経過 {turn * 5} 分。");
                return false;
            }
            health = p.Hp.Sum();
        }
        // Re-check the cell and supplies at completion. Someone may have
        // stepped onto a building site during the work.
        g.Log($"{task}に {duration * 5} 分かかった。");
        return commit();
    }

    public static bool Dig(Game g, int dx, int dy)
    {
        var p = g.Player;
        int x = p.X + dx, y = p.Y + dy, z = p.Z - (dx == 0 && dy == 0 ? 1 : 0);
        if (!g.Inside(x, y) || z < Game.MinZ) { g.Log("これ以上は掘れない。"); return false; }
        if (z == p.Z && g.At(x, y, z).Pillar is { } id)
        {
            var material = MaterialDefinitions.All[id];
            string required = material.Group == "wood" ? Mining.Axe : Mining.Pick;
            if (Mining.AvailableTool(p, required) is not { } cutter)
            {
                g.Log($"この柱の撤去には{ItemDefinitions.All[required].Name}が必要。");
                return false;
            }
            int duration = DigTime(p, new(x, y, z, required, null, 0, ""), cutter);
            return Complete(g, duration, $"{material.Name}の柱の撤去", () =>
            {
                var t = z == 0 ? g.Pin(x, y) : g.At(x, y, z);
                if (t.Pillar != id || Mining.AvailableTool(p, required) == null) return false;
                t.Pillar = null;
                Talents.Train(g, p, required == Mining.Axe ? Talent.伐採 : Talent.採掘);
                g.Log($"{material.Name}の柱を取り除いた。");
                Markets.BreakPillar(g, t);
                Stability.Changed(g, x, y, z);
                return true;
            });
        }
        var work = Mining.Inspect(g, x, y, z);
        if (work.Error != "") { g.Log(work.Error); return false; }
        var tool = Mining.AvailableTool(p, work.Tool)!;
        return Complete(g, DigTime(p, work, tool), $"{tool.Name}（Lv {tool.Level}）の作業",
            () => Mining.Dig(g, x, y, z));
    }

    public static bool Build(Game g, BuildingPlan plan, WorkshopPart part, int x, int y)
    {
        var p = g.Player;
        string reason = Construction.Requirements(g, plan, part, x, y);
        if (reason != "") { g.Log(reason); return false; }
        if (!Complete(g, BuildTime(p, plan, part), $"{part.Material.Name}の{plan.Name}の設置",
            () => Construction.Build(g, plan.Id, part.Id, x, y))) return false;
        p.LastPlan = plan.Id;
        p.LastMaterial = part.Id;
        return true;
    }
}
