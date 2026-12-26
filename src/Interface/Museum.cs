using static Resanagia.Ink;

namespace Resanagia;

internal sealed partial class Adventure
{
    List<Exhibit> exhibits = [];
    const int ExhibitPage = ListRows;

    void RegisterItem(Item item)
    {
        try
        {
            notice = store.Museum.Register(g, item, Symbol(item), ItemText(item, true))
                ? Loc.T("UI.Museum.RegisterItem.01") : Loc.T("UI.Museum.RegisterItem.02");
        }
        catch (Exception ex) { notice = Loc.T("UI.Museum.RegisterItem.03") + ex.Message; }
    }

    void VisitMuseum(int index = 0)
    {
        try { exhibits = store.Museum.Read(); }
        catch (Exception ex) { notice = Loc.T("UI.Museum.VisitMuseum.01") + ex.Message; return; }
        page = Page.Museum;
        cursor = Math.Clamp(index, 0, Math.Max(0, exhibits.Count - 1));
        pageVisits.Clear();
        detailPage = 0;
    }

    string[][] ExhibitPages()
    {
        var e = exhibits[cursor];
        string world = Loc.T("UI.Museum.DrawMuseum.08", e.World, e.Seed, e.Year, e.Generation, e.Owner);
        return SplitText(world + "\n" + e.Details + "\f" + Loc.T("UI.Museum.DrawMuseum.09") + "\n" + e.Origin);
    }

    void MuseumKey(Keys k, bool shift)
    {
        if (k == Keys.Escape) { page = Page.Title; cursor = 2; return; }
        if (exhibits.Count == 0) return;
        if (k == Keys.Delete)
        {
            Confirm(Loc.T("UI.Museum.DrawMuseum.12"), exhibits[cursor].Name, () =>
            {
                try { store.Museum.Remove(exhibits[cursor]); VisitMuseum(cursor); }
                catch (Exception ex) { notice = Loc.T("UI.Museum.MuseumKey.01") + ex.Message; }
            }, () => { });
            return;
        }
        int first = MenuLetters.Start(cursor, ExhibitPage);
        int n = Math.Min(exhibits.Count - first, ExhibitPage);
        int before = cursor;
        if (IsTurn(k)) cursor = TurnSimple(cursor, ExhibitPage, exhibits.Count, Step(k, shift));
        else if (k is >= Keys.A and <= Keys.Z)
        {
            int choice = MenuLetters.Index(k, n);
            if (choice >= 0) cursor = first + choice;
        }
        else if (Direction(k).X != 0)
        {
            detailPage = Cycle(detailPage + Direction(k).X, ExhibitPages().Length);
            return;
        }
        else cursor = MoveRow(k, cursor, first, n);
        if (before != cursor) detailPage = 0;
    }

    void DrawMuseum(Grid c)
    {
        int first = MenuLetters.Start(cursor, ExhibitPage);
        int count = Math.Min(ExhibitPage, exhibits.Count - first);
        ListHead(c, Loc.T("UI.Museum.DrawMuseum.01"), Loc.T("UI.Museum.DrawMuseum.02", exhibits.Count),
            first / ExhibitPage + 1, Math.Max(1, (exhibits.Count + ExhibitPage - 1) / ExhibitPage), count == 0 ? 0 : cursor + 1, exhibits.Count);
        if (count == 0)
        {
            c.Print(2, 2, Loc.T("UI.Museum.DrawMuseum.03"), Dim);
            ReadPane(c, Ui("Empty"), SplitText(Loc.T("UI.Museum.DrawMuseum.04") + "\n" + Loc.T("UI.Museum.DrawMuseum.05")));
        }
        else
        {
            for (int j = 0; j < count; j++)
            {
                var e = exhibits[first + j];
                ListLine(c, j, $"{e.Glyph} {e.Name}", cursor == j + first, Coral);
            }
            var pages = ExhibitPages();
            ReadPane(c, exhibits[cursor].Name, pages, detailPage, Coral, detailPage == pages.Length - 1 ? Ui("Origin") : null);
        }
        Guide(c, count, count != 0, exhibits.Count > ExhibitPage, false, extra: count == 0 ? "" : Ui("Delete"));
    }
}
