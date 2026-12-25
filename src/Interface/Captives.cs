using static Resanagia.Ink;

namespace Resanagia;

internal sealed partial class Adventure
{
    void PrisonMenu()
    {
        var people = g.Actors.Where(a => a.Alive && !Perception.Hidden(g, a) && (a.Detained || a.Distance(P) <= 1 && Detention.Eligible(a) && !a.Companion))
            .OrderByDescending(a => a.Detained).ThenBy(a => a.Distance(P));
        var rows = people.Select(a =>
        {
            bool near = a.Distance(P) <= 1;
            string state = a.Detained ? Detention.Label(a) : Detention.Vulnerable(a) ? Loc.T("UI.Captives.PrisonMenu.01") : Loc.T("UI.Captives.PrisonMenu.02");
            string location = a.Z == P.Z ? Bearing(a.X, a.Y) : Game.LevelName(a.Z);
            return new Row($"[{state}]  {a.Name}  {location}", Profile(a) +
                (near ? Loc.T("UI.Captives.PrisonMenu.03") : Loc.T("UI.Captives.PrisonMenu.04", Whereabouts(a))),
                near ? () => { if (a.Detained) CaptiveMenu(a); else Meet(a); }
            : null, a.Unrest >= 70 ? Coral : Paper);
        }).ToList();
        rows.Add(new(Loc.T("UI.Captives.PrisonMenu.05"), Loc.T("UI.Captives.PrisonMenu.06"), null, Dim));
        Open(Loc.T("UI.Captives.PrisonMenu.07"), rows);
    }

    void CaptureOptions(Actor a, List<Row> menu)
    {
        if (!Detention.Eligible(a) || a.Companion) return;
        if (Detention.Vulnerable(a))
            menu.Add(new(Loc.T("UI.Captives.CaptureOptions.01"), Loc.T("UI.Captives.CaptureOptions.02"), () =>
                Act(() => Detention.Capture(g, a)), Gold));
        else if (a.HasVitality)
        {
            bool known = CreatureLore.Certain(g, a);
            string chance = known ? $"{Detention.SubdueChance(g, a)}%" : Loc.T("UI.Captives.CaptureOptions.03");
            string wake = known ? Loc.T("UI.Captives.CaptureOptions.04", a.WakeHp) : Loc.T("UI.Captives.CaptureOptions.05");
            menu.Add(new(Loc.T("UI.Captives.CaptureOptions.06"), Loc.T("UI.Captives.CaptureOptions.07", Talents.Level(P, Talent.制圧), chance, wake), () =>
                Confirm(Loc.T("UI.Captives.CaptureOptions.06"), Loc.T("UI.Captives.CaptureOptions.08"), () => Act(() => Detention.Subdue(g, a))), Coral));
        }
    }

    void CaptiveMenu(Actor a)
    {
        var rows = new List<Row>();
        string status = Profile(a);
        if (a.CustodyState == Custody.Escort)
        {
            foreach (var cage in Detention.Cages(g))
                rows.Add(new(Loc.T("UI.Captives.CaptiveMenu.01") + Bearing(cage.X, cage.Y), status, () =>
                    Act(() => Detention.Confine(g, a, cage)), Gold));
            rows.Add(new(Loc.T("UI.Captives.CaptiveMenu.02"), Loc.T("UI.Captives.CaptiveMenu.03"), () =>
                Act(() => Detention.Confine(g, a))));
        }
        if (a.CustodyState is Custody.Cage or Custody.Cell)
        {
            string timing = g.Turn < a.NextAudience ? Loc.T("UI.Captives.CaptiveMenu.04", (a.NextAudience - g.Turn) * Game.MinutesPerTurn) : Loc.T("UI.Captives.CaptiveMenu.05");
            if (a.Unconscious) rows.Add(new(Loc.T("UI.Captives.CaptiveMenu.06"), status + Loc.T("UI.Captives.CaptiveMenu.07"), null, Dim));
            else if (a.Will > 0)
            {
                rows.Add(new(Loc.T("UI.Captives.CaptiveMenu.08"), status + "\n\n" + timing + Loc.T("UI.Captives.CaptiveMenu.09"), () => Act(() => Detention.Speak(g, a, false)), Aqua));
                rows.Add(new(Loc.T("UI.Captives.CaptiveMenu.10"), status + "\n\n" + timing + Loc.T("UI.Captives.CaptiveMenu.11"), () =>
                    Confirm(Loc.T("UI.Captives.CaptiveMenu.10"), Loc.T("UI.Captives.CaptiveMenu.12"), () => Act(() => Detention.Speak(g, a, true))), Coral));
            }
            else rows.Add(new(Loc.T("UI.Captives.CaptiveMenu.13"), status + Loc.T("UI.Captives.CaptiveMenu.14"),
                () => Act(() => Detention.Enslave(g, a)), Gold));
        }
        string care = status + Loc.T("UI.Captives.CaptiveMenu.15", Math.Max(0, a.CaredUntil - g.Turn) * Game.MinutesPerTurn);
        rows.Add(new(Loc.T("UI.Captives.CaptiveMenu.16"), care + Loc.T("UI.Captives.CaptiveMenu.17"), () => Act(() => Detention.Care(g, a, false))));
        rows.Add(new(Loc.T("UI.Captives.CaptiveMenu.18"), care + Loc.T("UI.Captives.CaptiveMenu.19"), () => Act(() => Detention.Care(g, a, true))));
        rows.Add(new(Loc.T("UI.Captives.CaptiveMenu.20"), Loc.T("UI.Captives.CaptiveMenu.21"), () => Act(() => Detention.Release(g, a)), Aqua));
        Open(a.Name + "    /    " + Detention.Label(a), rows, PrisonMenu);
    }
}
