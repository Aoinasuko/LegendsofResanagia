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
        return (water ? "水が流れ込み、水没する恐れがある。\n" : "") +
            (lava ? "溶岩が流れ込む恐れがある。\n" : "");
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
            if (made.Plan.Kind is BuildingKind.Wall or BuildingKind.Pillar)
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
                g.Log("壁を壊すには上下左右から近づこう。");
                CloseMenu();
            }
            else ConfirmBreach(dx, dy, Retry);
            return;
        }
        if (!down && t.Pillar is { } material)
        {
            var tool = MaterialDefinitions.All[material].Group == "wood" ? Mining.Axe : Mining.Pick;
            if (Mining.AvailableTool(P, tool) == null) { Dig(); return; }
            string risk = WorkSite(x, y, z) + "支えを失った上階が崩落し、がれきが降る恐れがある。\n" + FlowRisk(x, y, z);
            if (g.Site(t.SiteId) is { } site && (site.IsTown || site.Kind == SiteKind.Tower))
                risk += "持ち主や衛兵が敵対する恐れがある。";
            Confirm(Stability.PillarName(material, z) + "を撤去する", risk, Dig, Retry);
            return;
        }
        int face = down ? z - 1 : z;
        var work = Mining.Inspect(g, x, y, face);
        if (work.Error != "") { Dig(); return; }
        string warning = face < 0 ? FlowRisk(x, y, face) : "";
        if (Stability.RisksCollapse(g, x, y, face))
            warning += "支えを失う場所がある。上階の崩落に注意。\n";
        if (work.Retreat is { } step)
            warning += $"足元に穴が開き、{Game.LevelName(face)}への落下の危険がある。\n退避予定    {Bearing(x + step.Dx, y + step.Dy)}";
        if (warning == "") { Dig(); return; }
        Confirm(down ? "足元に穴を掘る" : work.Tool == Mining.Axe ? "木を伐採する" : "岩を掘る",
            WorkSite(x, y, z) + warning, Dig, Retry);
    }
}
