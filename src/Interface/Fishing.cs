namespace Resanagia;

internal sealed partial class Adventure
{
    void FishingMenu() => FishingMenu(null);

    void FishingMenu(Item? selected)
    {
        var gear = Fishing.Select(P, selected);
        string title = Loc.T("Fishing.Title", Fishing.Skill.Level(P), gear.BaitCount);
        if (Fishing.Problem(P, gear) is { } reason)
        {
            CloseMenu();
            g.Log(reason);
            return;
        }
        ChooseSquare(title, (x, y) => Act(() => Fishing.Cast(g, x, y, gear)));
    }
}
