namespace Resanagia;

public static partial class WorldGen
{
    // A frontier settlement has a real founding, a generation of inhabitants
    // and a downfall. If war has already destroyed it, keep that history.
    // Clans later choose from all ruins, including the older towns.
    static void FrontierHistory(Game g, int n, List<(Site Village, int Year)> frontier)
    {
        const int first = 2;
        int span = g.HistoryYears - 65; // keep 63 years for the final colony's downfall
        if (n == 0) return;
        int By(int year) => Math.Clamp(year - first + 1, 0, span) * n / span;
        for (int i = By(g.Year - 1); i < By(g.Year); i++)
        {
            var seat = g.Pick(g.Sites.Where(s => s.IsTown).ToList());
            if (FindSpace(g, true, seat) is not (int x, int y))
                throw new InvalidDataException("開拓村を置ける土地が足りません。");
            var village = Settle(g, x, y, SiteKind.Village, Owner(g, seat));
            frontier.Add((village, g.Year + g.Roll(12, 64)));
        }
        for (int i = frontier.Count - 1; i >= 0; --i)
        {
            var (village, year) = frontier[i];
            if (year != g.Year) continue;
            frontier.RemoveAt(i);
            if (village.IsTown) Ruin(g, village, Loc.T("Survey.Ruin." + g.Roll(6)), memorial: false);
        }
    }

    // Spread discoveries over the history. Each milestone counts public works
    // of the same form, so the last one only fills the remaining shortfall.
    static ILookup<int, (int Form, int Ordinal)> SurveySchedule(Game g)
    {
        var random = new Random(g.Seed ^ 0x416ca7);
        var plans = new List<(int Year, int Form, int Ordinal)>();
        int start = Milestones[^1].Year;
        for (int i = 0; i < StructureCatalog.Forms.Count; i++)
        {
            var d = StructureCatalog.Forms[i];
            if (d.Flasia != FlasiaKind.None) continue;
            int count = g.StructureCount(random.Next(d.MinCount, d.MaxCount + 1));
            for (int n = 1; n <= count; n++)
                plans.Add((start + (g.HistoryYears - start) * n / count, i, n));
        }
        return plans.ToLookup(p => p.Year, p => (p.Form, p.Ordinal));
    }

    static void Survey(Game g, int form, int ordinal)
    {
        var design = StructureCatalog.Forms[form];
        if (g.Sites.Count(s => s.Kind == design.Kind && s.DesignId == design.Id) >= ordinal) return;

        var existing = g.Sites.Where(s => s.DesignId == design.Id).Select(s => s.Type);
        var variants = StructureCatalog.Available(g, StructureCatalog.Variants(form), existing).ToList();
        var seat = g.Pick(g.Sites.Where(s => s.IsTown).ToList());
        // Expeditions can discover remote sites away from settled valleys.
        var near = ordinal % 4 == 0 ? null : seat;
        if (variants.Count == 0 || FindSpace(g, false, near, design: design) is not (int x, int y))
            throw new InvalidDataException($"建設できる場所または種類が不足しています。「{design.Id}」");
        string origin = Loc.T(design.Mountainside == MountainDen.None ? "Survey." + design.Layout :
            "Mountain." + design.Mountainside, seat.Name);
        BuildLandmark(g, seat, Project.Survey, g.Pick(variants), x, y, origin, false);
    }
}
