using static Resanagia.Ink;

namespace Resanagia;

internal sealed partial class Adventure
{
    // No simulation steps occur while selecting. Reuse the spell cursor and
    // its map scrolling, but don't apply any weapon's range until firing.
    List<Actor>? targetChoices;
    Actor? TargetAtCursor => targetChoices?.Find(a => a.X == lookX && a.Y == lookY);

    void TargetMenu()
    {
        var choices = Visible().Where(a => a.Hostile && !a.Companion).ToList();
        if (choices.Count == 0) { g.Log(Loc.T("Target.None")); return; }
        targetChoices = choices;
        var first = g.LockedTarget ?? choices[0];
        (lookX, lookY) = (first.X, first.Y);
        page = Page.Aim;
        TraceTarget();
    }

    void TraceTarget()
    {
        trace = new Arcana.Aim(lookX, lookY);
        if (TargetAtCursor == null) trace.Error = Loc.T("Target.Move");
        else trace.Cells.UnionWith(Sim.Line(P.X, P.Y, lookX, lookY));
    }

    void TargetKey(Keys k, bool shift)
    {
        var choices = targetChoices!;
        if (k is Keys.Enter or Keys.Space or Keys.Delete or Keys.Back or Keys.Escape)
        {
            if (k is Keys.Enter or Keys.Space)
            {
                if (TargetAtCursor is not { } target) return;
                g.LockedTarget = target;
                g.Log(Loc.T("Target.Active", TargetName(target)));
            }
            else if (k != Keys.Escape)
            {
                g.LockedTarget = null;
                g.Log(Loc.T("Target.Clear"));
            }
            targetChoices = null;
            CloseMenu();
            return;
        }
        if (k == Keys.Tab)
        {
            int index = choices.FindIndex(a => a.X == lookX && a.Y == lookY);
            if (index < 0 && shift) index = 0;
            var next = choices[Cycle(index + (shift ? -1 : 1), choices.Count)];
            (lookX, lookY) = (next.X, next.Y);
        }
        else if (k == Keys.Home) (lookX, lookY) = (P.X, P.Y);
        else
        {
            var (dx, dy) = Direction(k);
            if (dx == 0 && dy == 0) return;
            int step = shift ? 5 : 1;
            lookX = ClampX(Math.Clamp(lookX + dx * step, P.X - 20, P.X + 20));
            lookY = ClampY(Math.Clamp(lookY + dy * step, P.Y - 20, P.Y + 20));
        }
        TraceTarget();
    }

    void DrawTarget(Grid c)
    {
        c.Print(SidebarX, 20, Loc.T("Target.Title"), Gold);
        if (TargetAtCursor is { } enemy)
        {
            var image = Illusion(enemy);
            c.Put(SidebarX, 21, image?.Glyph ?? enemy.Glyph, image?.Color ?? enemy.Color);
            c.Print(SidebarX + 3, 21, Grid.Cut(image?.Name ?? enemy.DisplayName(g), SidebarWidth - 3), White);
            c.Print(SidebarX, 22, Loc.T("Target.Distance", P.Distance(enemy)), Paper);
            if (Gear.Range(P.Weapon) > 1)
            {
                bool clear = Sim.ShotClear(g, enemy);
                c.Paragraph(SidebarX, 23, SidebarWidth, Loc.T(clear ? "Target.BowClear" : "Target.BowBlocked"),
                    clear ? Moss : Coral, 3);
            }
        }
        else c.Paragraph(SidebarX, 21, SidebarWidth, trace.Error, Coral, 3);
        c.Print(3, 35, Loc.T("Target.Explain"), Paper);
        c.Print(3, 36, Loc.T("Target.Keys"), Aqua);
    }
}
