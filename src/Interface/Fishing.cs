using static Resanagia.Ink;

namespace Resanagia;

internal sealed partial class Adventure
{
    void FishingMenu() => FishingMenu(null);

    void FishingMenu(Item? selected)
    {
        var gear = Fishing.Select(P, selected);
        string title = Loc.T("Fishing.Title", Fishing.Skill.Level(P), gear.BaitCount);
        string guide = Loc.T("Fishing.Guide", Fishing.MinTiles);
        string? reason = Fishing.Problem(P, gear);
        List<Row> options = [];
        if (reason == null)
        {
            for (int y = P.Y - 1; y <= P.Y + 1; ++y)
                for (int x = P.X - 1; x <= P.X + 1; ++x)
                {
                    if (Fishing.Spot(g, x, y) is not { } water) continue;
                    int tx = x, ty = y;
                    int chance = Fishing.Skill.Chance(g, P, Fishing.Chance(P, water, gear));
                    options.Add(new(Loc.T("Fishing.Spot", Loc.T("Fishing." + water), Bearing(x, y), chance),
                        Loc.T("Fishing.Gear", gear.Rod!.Label, gear.Bait!.Label) + "\n\n" + guide,
                        () => Act(() => Fishing.Cast(g, tx, ty, gear)), Aqua));
                }
        }
        if (options.Count == 0)
            options.Add(new(reason ?? Loc.T("Fishing.NoWater", Fishing.MinTiles), guide, null, Dim));
        Open(title, options);
    }
}
