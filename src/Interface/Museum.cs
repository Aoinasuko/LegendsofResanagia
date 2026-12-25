using static Resanagia.Ink;

namespace Resanagia;

internal sealed partial class Adventure
{
    List<Exhibit> exhibits = [];
    const int ExhibitPage = 9;
    int exhibitScroll;
    bool showOrigin, removing;

    void RegisterItem(Item item)
    {
        try
        {
            notice = store.Museum.Register(g, item, Symbol(item), ItemText(item, true).Replace("\f", "\n\n"))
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
        showOrigin = removing = false;
        exhibitScroll = 0;
    }

    string[] ExhibitLines() => Grid.Lines(showOrigin ? exhibits[cursor].Origin : exhibits[cursor].Details, 67).ToArray();

    void MuseumKey(Keys k)
    {
        if (removing)
        {
            removing = false;
            if (k == Keys.Y)
            {
                try { store.Museum.Remove(exhibits[cursor]); VisitMuseum(cursor); }
                catch (Exception ex) { notice = Loc.T("UI.Museum.MuseumKey.01") + ex.Message; }
            }
            return;
        }
        if (k == Keys.Escape) { page = Page.Title; cursor = 2; return; }
        if (exhibits.Count == 0) return;
        if (k == Keys.Delete) { removing = true; return; }
        if (k is Keys.PageUp or Keys.PageDown)
        {
            exhibitScroll = Math.Clamp(exhibitScroll + (k == Keys.PageDown ? 20 : -20), 0, Math.Max(0, ExhibitLines().Length - 21));
            return;
        }
        if (k is >= Keys.A and <= Keys.Z)
        {
            int first = MenuLetters.Start(cursor, ExhibitPage);
            int choice = MenuLetters.Index(k, Math.Min(exhibits.Count - first, ExhibitPage));
            if (choice < 0) return;
            cursor = first + choice;
            k = Keys.Enter;
        }
        if (k is Keys.Tab or Keys.Enter or Keys.Left or Keys.Right) showOrigin = !showOrigin;
        else if (k is Keys.NumPad4 or Keys.NumPad6)
            cursor = Math.Clamp(cursor + (k == Keys.NumPad4 ? -ExhibitPage : ExhibitPage), 0, exhibits.Count - 1);
        else if (k == Keys.Home) cursor = 0;
        else if (k == Keys.End) cursor = exhibits.Count - 1;
        else cursor = Cycle(cursor + Direction(k).Y, exhibits.Count);
        exhibitScroll = 0;
    }

    void DrawMuseum(Grid c)
    {
        c.Clear();
        c.Print(8, 3, Loc.T("UI.Museum.DrawMuseum.01"), Gold);
        c.Print(110, 3, Loc.T("UI.Museum.DrawMuseum.02", exhibits.Count), Dim);
        if (exhibits.Count == 0)
        {
            c.Print(8, 8, Loc.T("UI.Museum.DrawMuseum.03"), Paper);
            c.Print(8, 11, Loc.T("UI.Museum.DrawMuseum.04"), Dim);
            c.Print(8, 13, Loc.T("UI.Museum.DrawMuseum.05"), Dim);
        }
        else
        {
            c.Print(8, 7, Loc.T("UI.Museum.DrawMuseum.06", cursor + 1, exhibits.Count), Gold);
            int first = MenuLetters.Start(cursor, ExhibitPage);
            for (int j = first; j < Math.Min(first + ExhibitPage, exhibits.Count); j++)
            {
                var record = exhibits[j];
                int y = 10 + (j - first) * 3;
                bool selected = j == cursor;
                if (!removing) MenuLetters.Mark(c, 6, y, j - first, selected);
                else if (selected) c.Print(6, y, ">", Aqua);
                c.Put(12, y, record.Glyph, Coral);
                c.Print(14, y, Grid.Cut(record.Name, 41), selected ? Aqua : Paper);
                c.Print(14, y + 1, Grid.Cut(Loc.T("UI.Museum.DrawMuseum.07", record.World, record.Generation, record.Owner), 41), Dim);
            }
            var entry = exhibits[cursor];
            c.Print(60, 7, Grid.Cut(entry.Name, 68), Coral);
            c.Print(60, 9, Grid.Cut(Loc.T("UI.Museum.DrawMuseum.08", entry.World, entry.Seed, entry.Year, entry.Generation, entry.Owner), 68), Dim);
            c.Print(60, 11, showOrigin ? Loc.T("UI.Museum.DrawMuseum.09") : Loc.T("UI.Museum.DrawMuseum.10"), Aqua);
            var lines = ExhibitLines();
            for (int i = 0; i < 21 && i + exhibitScroll < lines.Length; i++)
            {
                string line = lines[i + exhibitScroll];
                c.Print(60, 13 + i, line, IsGearHeading(line) ? Aqua : i == 0 && exhibitScroll == 0 ? Sun : Paper);
            }
            if (lines.Length > 21) c.Print(60, 35, Loc.T("UI.Museum.DrawMuseum.11", exhibitScroll + 1, Math.Min(exhibitScroll + 21, lines.Length), lines.Length), Dim);
        }
        if (!removing && exhibits.Count > ExhibitPage) c.Print(8, 38, Loc.T("UI.Museum.Pages"), Dim);
        c.Print(8, 40, removing ? Loc.T("UI.Museum.DrawMuseum.12") :
            exhibits.Count == 0 ? Loc.T("UI.Museum.DrawMuseum.13") : Loc.T("UI.Museum.DrawMuseum.14"), removing ? Coral : Aqua);
    }
}
