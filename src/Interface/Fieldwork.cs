namespace Resanagia;

internal sealed partial class Adventure
{
    // Non-extended keys from the numeric keypad when Num Lock is off.
    internal static Keys KeypadKey(Keys key) => key switch
    {
        Keys.Home => Keys.NumPad7,
        Keys.PageUp => Keys.NumPad9,
        Keys.End => Keys.NumPad1,
        Keys.PageDown => Keys.NumPad3,
        Keys.Clear => Keys.NumPad5,
        Keys.Delete => Keys.Decimal,
        _ => key
    };

    void StartDig() => BeginWork(Page.DigDirection);
    void StartBuild() => BeginWork(Page.BuildDirection);

    void BeginWork(Page direction)
    {
        back = ResumeItemMenu();
        page = direction;
    }

    void WorkDirection(Keys k)
    {
        if (k == Keys.Escape) { (back ?? CloseMenu)(); return; }
        if (k == Keys.D1) { MiningMenu(); return; }
        if (k == Keys.D2) { ConstructionMenu(); return; }
        var (dx, dy) = Direction(k);
        if (dx == 0 && dy == 0 && k is not (Keys.NumPad5 or Keys.D5 or Keys.OemPeriod or Keys.Decimal)) return;
        if (page == Page.DigDirection) DigAt(dx, dy);
        else BuildAt(P.X + dx, P.Y + dy);
    }

    string WorkSite(int x, int y, int z) => $"{Game.LevelName(z)}   {Bearing(x, y)}\n";

    // A new passage can be fed from the sides or by a pool overhead.
    string FlowRisk(int x, int y, int z)
    {
        bool water = false, lava = false;
        for (int level = z; level <= Math.Min(Game.MaxZ, z + 1); level++)
            for (int dx = -1; dx <= 1; dx++)
                for (int dy = -1; dy <= 1; dy++)
                {
                    if (Math.Abs(dx) + Math.Abs(dy) > 1) continue;
                    var t = g.At(x + dx, y + dy, level);
                    if (t.BridgeMaterial != null) continue;
                    water |= t.Terrain is Terrain.Water or Terrain.Sea or Terrain.Oasis or Terrain.Fall;
                    lava |= t.Terrain == Terrain.Lava;
                }
        return (water ? Loc.T("UI.Fieldwork.FlowRisk.01") : "") +
            (lava ? Loc.T("UI.Fieldwork.FlowRisk.02") : "");
    }

    void DigAt(int dx, int dy)
    {
        void Dig() => Act(() => Fieldwork.Dig(g, dx, dy), false);
        Action? parent = back;
        void Retry() { back = parent; page = Page.DigDirection; }
        int x = P.X + dx, y = P.Y + dy, z = P.Z;
        bool down = dx == 0 && dy == 0;
        if (!g.Inside(x, y) || down && z == Game.MinZ) { Dig(); return; }
        var t = g.At(x, y, z);
        if (!down && Construction.At(g, x, y, z) is { } made)
        {
            if (made.Plan.Bearing || made.Plan.Kind is BuildingKind.Wall or BuildingKind.Pillar)
            {
                ConfirmDismantle(made, Retry);
                return;
            }
            if (made.Support != null) { FurnitureOptions(made); return; }
        }
        if (!down && t.Terrain == Terrain.Wall)
        {
            if (dx != 0 && dy != 0)
            {
                g.Log(Loc.T("Log.Fieldwork.DigAt.01"));
                CloseMenu();
            }
            else ConfirmBreach(dx, dy, Retry);
            return;
        }
        if (!down && t.Pillar is { } material)
        {
            var tool = MaterialDefinitions.All[material].Group == "wood" ? Mining.Axe : Mining.Pick;
            if (Mining.BestTool(g, tool, material, out _) == null) { Dig(); return; }
            string risk = WorkSite(x, y, z) + Loc.T("UI.Fieldwork.DigAt.01") + FlowRisk(x, y, z);
            if (g.Site(t.SiteId) is { } site && (site.IsTown || site.Kind == SiteKind.Tower))
                risk += Loc.T("UI.Fieldwork.DigAt.02");
            Confirm(Stability.PillarName(material, z) + Loc.T("UI.Fieldwork.DigAt.03"), risk, Dig, Retry);
            return;
        }
        int face = down ? z - 1 : z;
        var work = Mining.Inspect(g, x, y, face);
        if (work.Error != "") { Dig(); return; }
        string warning = face < 0 ? FlowRisk(x, y, face) : "";
        if (Stability.RisksCollapse(g, x, y, face))
            warning += Loc.T("UI.Fieldwork.DigAt.04");
        if (work.Retreat is { } step)
            warning += Loc.T("UI.Fieldwork.DigAt.05", Game.LevelName(face), Bearing(x + step.Dx, y + step.Dy));
        if (warning == "") { Dig(); return; }
        Confirm(down ? Loc.T("UI.Fieldwork.DigAt.06") : work.Tool == Mining.Axe ? Loc.T("UI.Fieldwork.DigAt.07") : Loc.T("UI.Fieldwork.DigAt.08"),
            WorkSite(x, y, z) + warning, Dig, Retry);
    }
}
