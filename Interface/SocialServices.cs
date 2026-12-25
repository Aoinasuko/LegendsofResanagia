namespace Resanagia;

internal sealed partial class Adventure
{
    IEnumerable<Row> ServiceRows(Actor? speaker, Branch? branch)
    {
        foreach (var offer in SocialServices.Offers)
        {
            if (!offer.Visible(g, speaker, branch)) continue;
            string price = offer.Gold == 0 ? "" : $"    {offer.Gold} G";
            yield return new(offer.Name + price, offer.Info + Loc.T("UI.Informants.InformantActions.01", P.Gold),
                () => Act(() => offer.Perform(g, speaker, branch)), offer.Gold > P.Gold ? Ink.Dim : Ink.Gold);
        }
    }

    void ServiceHall(Branch branch, GuildRule guild)
    {
        var choices = ServiceRows(null, branch).ToList();
        if (choices.Count == 0) choices.Add(new(Loc.T("Services.Empty"), guild.Name));
        Open(guild.Name, choices, GuildMenu);
    }
}
