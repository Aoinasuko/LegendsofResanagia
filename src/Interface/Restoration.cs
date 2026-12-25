using static Resanagia.Ink;

namespace Resanagia;

internal sealed partial class Adventure
{
    void ProsthesisActions(Item item, List<Row> actions, string details)
    {
        int before = actions.Count;
        for (int i = 2; i <= 5; i++)
        {
            int slot = i;
            if (!Restoration.Matches(P, item, slot)) continue;
            string limb = Restoration.FittingName(P, slot);
            actions.Add(new(Loc.T("UI.Restoration.ProsthesisActions.01", limb, item.Label), details + Loc.T("UI.Restoration.ProsthesisActions.02"),
                () => Act(() => Restoration.Attach(g, item, slot)), Aqua));
        }
        if (actions.Count == before)
            actions.Add(new(item.Durability <= 0 ? Loc.T("UI.Restoration.ProsthesisActions.03") : Loc.T("UI.Restoration.ProsthesisActions.04"), details, null, Dim));
    }

    Row ChurchService(Site town)
    {
        string label = Loc.T("UI.Restoration.ChurchService.01", Restoration.Fee);
        string text = Service(Facility.Church) + Loc.T("UI.Restoration.ChurchService.02", P.Gold);
        if (!Restoration.WouldHelp(P)) return new(label, text + Loc.T("UI.Restoration.ChurchService.03"), null, Dim);
        if (P.Gold < Restoration.Fee)
            return new(label, text + Loc.T("UI.Restoration.ChurchService.04", Restoration.Fee - P.Gold), null, Dim);
        if (P.Prostheses != 0) text += Loc.T("UI.Restoration.ChurchService.05");
        return new(label, text, () => Confirm(town.Name + Loc.T("UI.Restoration.ChurchService.06"), text + Loc.T("UI.Restoration.ChurchService.07"),
            () => Act(() => Restoration.Miracle(g)), () => Civic(Facility.Church)), Aqua);
    }
}
