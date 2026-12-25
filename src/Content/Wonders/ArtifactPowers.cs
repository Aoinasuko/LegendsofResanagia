namespace Resanagia;

internal static partial class Wonders
{
    static ToolType EnhancedTool(Item item, ToolType tool) => item.Enhancement == 0 ? tool : tool with
    {
        Power = tool.Power + item.Enhancement,
        Interval = tool.Interval == 0 ? 0 : Math.Max(1, tool.Interval - item.Enhancement)
    };

    static string DescribeArtifact(Item item, ToolType tool)
    {
        if (EternalLamp(item) || InfiniteWand(item)) return DescribeEternal(item);
        tool = EnhancedTool(item, tool);
        string text = tool.Source switch
        {
            "Transmute" => Loc.T("Artifact.Urn", tool.Power),
            "Prospect" => Loc.T("Artifact.Prospect", tool.Power),
            "Storm" => Loc.T("Artifact.Storm", tool.Power),
            _ => Flora.Amount(tool.Effect!.Value, tool.Power)
        };
        return tool.Interval == 0 ? text : text + "\n" + Loc.T("Artifact.Interval", tool.Interval, item.WonderCharge);
    }

    static bool UseArtifact(Game g, Item item, ToolType tool)
    {
        if (EternalLamp(item) || InfiniteWand(item)) return UseEternal(g, item);
        tool = EnhancedTool(item, tool);
        if (IsUrn(item)) return Society.Fail(g, Loc.T("Artifact.Choose"));
        if (item.WonderCharge > 0) return Society.Fail(g, Loc.T("Artifact.Wait", item.WonderCharge));
        var p = g.Player;
        switch (tool.Source)
        {
            case "Prospect":
                if (!Prospect(g, Math.Min(20, tool.Power))) return Society.Fail(g, Loc.T("Artifact.NoVein"));
                break;
            case "Storm":
                var targets = g.Actors.Where(a => a.Alive && !a.Companion && a.Hostile && a.Distance(p) <= 4 &&
                    Sim.CanSee(g, a)).ToArray();
                if (targets.Length == 0) return Society.Fail(g, Loc.T("Artifact.NoFoe"));
                foreach (var foe in targets) Flora.Apply(g, foe, Essence.Shock, tool.Power, p, true, item.Id);
                break;
            default:
                Flora.Apply(g, p, tool.Effect!.Value, tool.Power, p, true, item.Id);
                break;
        }
        item.WonderCharge = tool.Interval;
        g.Log(Loc.T("Artifact.Activated", item.Label));
        return true;
    }

    static bool Prospect(Game g, int range)
    {
        var p = g.Player;
        if (p.Z > 0) return false;
        for (int r = 1; r <= range; r++)
            for (int dy = -r; dy <= r; dy++)
                for (int dx = -r; dx <= r; dx++)
                {
                    if (Math.Max(Math.Abs(dx), Math.Abs(dy)) != r) continue;
                    if (Mining.Outcrop(g, p.X + dx, p.Y + dy, p.Z) is not { } deposit ||
                        deposit.Part.Material.Group is not ("metal" or "gem")) continue;
                    string direction = (dy < 0 ? "↑" : dy > 0 ? "↓" : "") + (dx < 0 ? "←" : dx > 0 ? "→" : "");
                    g.Log(Loc.T("Artifact.Vein", deposit.Name, direction, r));
                    return true;
                }
        return false;
    }

    // A quote and the final operation inspect the same physical item. Never
    // remove a whole stack or turn an unpaid item or a family record into cash.
    internal static int GoldYield(Item urn, Item target)
    {
        if (Of(urn)?.Tool is not { Source: "Transmute" } power || !target.Identified || Markets.Unpaid(target) ||
            target.Stolen || target.Rarity == Rarity.Unique || target.Kind is Kind.Blood or Kind.Gold or Kind.Cage ||
            target.Contents.Count != 0 || target.Trap != null || target.Entries is { Count: > 0 } ||
            !string.IsNullOrEmpty(target.Inscription) || target.Price <= 0) return 0;
        return (int)Math.Max(1, (long)target.Price * EnhancedTool(urn, power).Power / 100);
    }

    internal static bool Transmute(Game g, Item urn, Item target)
    {
        var p = g.Player;
        int amount = GoldYield(urn, target);
        if (amount == 0 || Markets.Unpaid(urn) || !p.Bag.Contains(urn) || !p.Alive ||
            Sim.Immobilized(p) || amount > int.MaxValue - p.Gold || !p.Bag.Remove(target)) return false;
        if (target.Kind == Kind.Arrow && p.QuiverId == target.Id) p.QuiverId = 0;
        p.ReceiveGold(g, amount);
        ItemKnowledge.Learn(g, urn);
        if (ModHooks.Active) ModHooks.Used(g, p, urn);
        g.Log(Loc.T("Artifact.Gold", target.Label, amount));
        return true;
    }
}
