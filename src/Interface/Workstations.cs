using static Resanagia.Ink;

namespace Resanagia;

internal sealed partial class Adventure
{
    void StationOptions(Furnishing f)
    {
        bool active = Workstations.CanUse(g, f);
        var entries = new List<Row>
        {
            new(Loc.T("Station.Use"), f.Description + (active ? "" : "\n" + Loc.T("Station.Closed")),
                active ? CraftMenu : null, active ? Moss : Dim)
        };
        if (f.ShopOwnerId == 0)
            entries.Add(RecoverStation(f));
        else
            entries.Add(new(Loc.T("Theft.Name"), Loc.T("Theft.Help"),
                () => TheftMenu(() => StationOptions(f), focus: f), Coral));
        Open($"{f.Glyph}   {f.Name}    /    {Bearing(f.X, f.Y)}", entries, () => BuildAt(f.X, f.Y));
    }

    Row RecoverStation(Furnishing f) => new(Loc.T("Station.Recover", f.Name), f.Description,
        () => Act(() => Workstations.Recover(g, f)), Gold);

    void StationCreationRows(List<Row> entries, int x, int y)
    {
        foreach (var plan in Workshop.Fixtures.Where(plan => plan.Learned(P)))
        {
            var material = plan.Choices[0];
            string reason = Construction.Requirements(g, plan, material, x, y);
            int minutes = Fieldwork.BuildTime(P, plan, material) * Game.MinutesPerTurn;
            string details = PlanText(plan, material) + Loc.T("UI.Construction.BuildAt.07", minutes) + reason;
            entries.Add(new($"{plan.Glyph}   {plan.Name}", details, reason == "" ?
                () => Act(() => Fieldwork.Build(g, plan, material, x, y), false) : null, reason == "" ? plan.Color : Dim));
        }
    }
}
