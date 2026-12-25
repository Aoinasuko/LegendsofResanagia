namespace Resanagia;

internal sealed partial class Adventure
{
    sealed record RecallRequest(Item? Scroll, Action Cancel);
    RecallRequest? recallRequest;
    IEnumerable<Site> MapSites() => recallRequest == null ? Known() :
        g.Sites.Where(s => g.VisitedSites.Contains(s.Id));

    void OpenRecall(Item? scroll, Action cancel)
    {
        var first = g.Sites.Where(s => g.VisitedSites.Contains(s.Id))
            .OrderBy(s => P.Distance(s.X, s.Y)).FirstOrDefault();
        if (first == null || P.Bag.Any(Markets.Unpaid))
        {
            CloseMenu();
            g.Log(first == null ? Loc.T("Recall.None") : UnpaidWarning);
            return;
        }
        Atlas(first.X, first.Y);
        recallRequest = new(scroll, cancel);
    }

    void SelectRecall(RecallRequest request)
    {
        var destination = g.Site(g.At(lookX, lookY).SiteId);
        if (destination == null || !g.VisitedSites.Contains(destination.Id))
        {
            notice = Loc.T("Recall.Unvisited");
            return;
        }
        Act(() => Recall.Invoke(g, destination, request.Scroll), tick: false);
    }
}
