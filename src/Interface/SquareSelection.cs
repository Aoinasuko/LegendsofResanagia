namespace Resanagia;

internal sealed partial class Adventure
{
    sealed record SquareRequest(string Title, Action<int, int> Choose, Action Cancel);
    SquareRequest? squareRequest;

    // Keep choosing a square separate from choosing an action on its contents.
    // The callback gets absolute coordinates on the player's current floor.
    void ChooseSquare(string title, Action<int, int> chosen, Action? cancel = null)
    {
        squareRequest = new(title, chosen, cancel ?? ResumeItemMenu());
        inspectingDetails = false;
        page = Page.SquareDirection;
    }

    static bool SquareOffset(Keys key, out int dx, out int dy)
    {
        (dx, dy) = Direction(key);
        return dx != 0 || dy != 0 || key is Keys.NumPad5 or Keys.D5 or Keys.OemPeriod or Keys.Decimal;
    }

    void SquareKey(Keys key)
    {
        if (squareRequest is not { } request) { CloseMenu(); return; }
        if (key == Keys.Escape)
        {
            squareRequest = null;
            request.Cancel();
            return;
        }
        if (!SquareOffset(key, out int dx, out int dy)) return;
        int x = P.X + dx, y = P.Y + dy;
        squareRequest = null;
        CloseMenu();
        if (!g.Inside(x, y, P.Z)) { g.Log(Loc.T("Local.None")); return; }
        request.Choose(x, y);
    }

    void ResolveSquare(string title, IEnumerable<Row> targets, Action cancel)
    {
        var choices = targets.ToList();
        if (choices.Count == 0) { CloseMenu(); g.Log(Loc.T("Local.None")); return; }
        if (choices.Count == 1)
        {
            if (choices[0].Choose is { } select) select();
            else { CloseMenu(); g.Log(Loc.T("Local.Unavailable")); }
            return;
        }
        Open(title, choices, () => { CloseMenu(); cancel(); });
    }
}
