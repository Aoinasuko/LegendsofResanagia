using static Resanagia.Ink;

namespace Resanagia;

internal sealed partial class Adventure
{
    const int SidebarX = 103, SidebarWidth = 30, NearbyRow = 21;

    static void SidebarPair(Grid c, int row, string left, int leftColor, string right, int rightColor)
    {
        int room = SidebarWidth - Grid.Width(right);
        c.Print(SidebarX, row, Grid.Cut(left, room - 2), leftColor);
        c.Print(SidebarX + room, row, right, rightColor);
    }

    void DrawSidebar(Grid c, List<Actor> nearby)
    {
        var tile = Here;
        bool water = tile.Aquatic && tile.Flood == null;
        string level = TravelLayer(tile, P.Z);
        string place = P.Z != 0 && HasLevels ? LevelSite : Location;
        SidebarPair(c, 1, g.Name, Gold, $"{Sim.Temperature(g, P.X, P.Y)}℃", Paper);
        c.Print(SidebarX, 2, Date, Aqua);
        SidebarPair(c, 3, place, White, level, P.Z == 0 ? Dim : Gold);
        string terrain = tile.FaithAltar is { } altar ? $"{Altars.Glyph} {Altars.Name(g, altar)}" :
            tile.Flood != null && tile.Aquatic ? Loc.T("UI.Sidebar.DrawSidebar.01") :
            water ? Loc.T("UI.Sidebar.DrawSidebar.02", TileName(tile), tile.Depth) :
            tile.Rope != null ? $"{StairGlyph(tile)}  {TileName(tile)}" :
            tile.Up && tile.Down ? Loc.T("UI.Sidebar.DrawSidebar.03") : tile.Up ? Loc.T("UI.Sidebar.DrawSidebar.04") : tile.Down ? Loc.T("UI.Sidebar.DrawSidebar.05") :
            tile.BridgeMaterial != null ? Bridges.Name(tile) :
            tile.Facility != Facility.None ? Facilities[(int)tile.Facility] : TileName(tile);
        int terrainColor = tile.FaithAltar != null ? Gold : tile.Rope != null && !tile.Aquatic ? RopeColor : Dim;
        if (tile.Trap is { Found: true } floorTrap)
            c.Print(SidebarX, 4, Grid.Cut("^  " + floorTrap.Name, SidebarWidth), Coral);
        else if (g.Ground.FirstOrDefault(i => AtFeet(i) && i.Trap is { Found: true }) is { } chest)
            c.Print(SidebarX, 4, Grid.Cut(Loc.T("UI.Sidebar.DrawSidebar.06") + (Illusion(chest)?.Name ?? chest.Label), SidebarWidth), Coral);
        else if (Discipline.At(g, P.X, P.Y, P.Z) is { } field)
            SidebarPair(c, 4, field.Formula.Name, Lilac, Loc.T("UI.Sidebar.DrawSidebar.07", field.End - g.Turn), Dim);
        else if (g.MarkX >= 0 && P.Z == 0)
            SidebarPair(c, 4, terrain, terrainColor, "* " + Bearing(g.MarkX, g.MarkY), Gold);
        else c.Print(SidebarX, 4, Grid.Cut(terrain, SidebarWidth), terrainColor);
        if (tile.Aquatic && P.Z < 0)
            SidebarPair(c, 5, Loc.T("UI.Sidebar.DrawSidebar.12"), Paper, $"{P.Air}/{Talents.Breath(P)}", P.Air <= (water ? -P.Z : 4) ? Coral : Aqua);

        SidebarPair(c, 6, "@  " + P.Name, Gold, $"{P.Gold} G", Gold);
        var hp = DisplayHp(P);
        int hpColor = P.Unconscious || AnatomyRules.Failing(P) || hp.Value * 4 <= hp.Max ? Coral : hp.Value * 2 < hp.Max ? Gold : Moss;
        string hpLabel = P.HeadOnly ? Loc.T("UI.Sidebar.DrawSidebar.08") : P.HasVitality ? Loc.T("UI.Sidebar.DrawSidebar.09") : Loc.T("UI.Sidebar.DrawSidebar.10");
        SidebarPair(c, 7, hpLabel, Paper, $"{hp.Value}/{hp.Max}", hpColor);
        SidebarPair(c, 8, "MP", Paper, $"{P.Mp}/{P.MaxMp}", Sky);
        SidebarPair(c, 9, Loc.T("UI.Sidebar.DrawSidebar.11"), Paper, $"{P.Hunger}/100", P.Hunger <= 20 ? Coral : Gold);
        int rest = P.RestPercent;
        int bars = (rest + 9) / 10;
        string meter = P.Tireless ? Loc.T("Rest.Tireless") : $"[{new string('=', bars)}{new string('.', 10 - bars)}]  {rest,3}%";
        SidebarPair(c, 10, Loc.T("Rest.Label"), Paper, meter, rest <= 25 ? Coral : rest <= 50 ? Gold : Aqua);
        int load = Society.LoadGrams(P);
        SidebarPair(c, 11, Loc.T("UI.Sidebar.Speed"), Paper, Sim.Speed(P).ToString(), load > Sim.FreeLoad ? Coral : Paper);
        SidebarPair(c, 12, Loc.T("UI.Sidebar.Load"), Paper, $"{load / 1000.0:0.0}/{Sim.FreeLoad / 1000.0:0.###} kg", load > Sim.FreeLoad ? Coral : Paper);
        DrawConditions(c);
        if (page is not (Page.Inspect or Page.Aim))
        {
            int row = DrawNearbyHp(c, nearby) + 1;
            foreach (var line in DisplayRules.Lines(g).Take(MapHeight - row))
                c.Print(SidebarX, row++, Grid.Cut(line.Text, SidebarWidth), line.Tint);
        }
    }

    void DrawConditions(Grid c)
    {
        var effects = new List<string>();
        bool failing = AnatomyRules.Failing(P);
        if (failing) effects.Add(Loc.T("UI.Sidebar.DrawConditions.03", (P.HasVitality ? Loc.T("UI.Sidebar.DrawConditions.01") : Loc.T("UI.Sidebar.DrawConditions.02")), AnatomyRules.LossPerTurn(g, P)));
        else if (P.Unconscious) effects.Add(Loc.T("UI.Sidebar.DrawConditions.04", P.WakeHp));
        if (P.Poison > 0) effects.Add(Loc.T("UI.Sidebar.DrawConditions.05", P.Poison));
        if (P.Hunger <= 20) effects.Add(Loc.T("UI.Sidebar.DrawConditions.06"));
        if (P.Exposure > 0)
        {
            var (cold, heat) = Sim.ThermalStress(g, P);
            effects.Add(cold > 0 ? Loc.T("UI.Sidebar.DrawConditions.07") : heat > 0 ? Loc.T("UI.Sidebar.DrawConditions.08") : Loc.T("UI.Sidebar.DrawConditions.09"));
        }
        if (Sim.Statuses(P, false) is { Length: > 0 } conditions) effects.Add(conditions);
        if (P.Boat) effects.Add(Here.Aquatic ? Loc.T("UI.Sidebar.DrawConditions.10") : Loc.T("UI.Sidebar.DrawConditions.11"));
        if (Wonders.EternalRadius(P) > 0) effects.Add(Loc.T("Eternal.Glow"));
        else if (P.Torch > 0) effects.Add(Loc.T("UI.Sidebar.DrawConditions.12", P.Torch));
        if (effects.Count > 0)
        {
            int tint = failing || P.Unconscious || P.Poison > 0 || P.Burning > 0 ? Coral : Aqua;
            int x = SidebarX, row = 13;
            foreach (string effect in effects)
            {
                int width = Grid.Width(effect);
                if (x != SidebarX && x + width > SidebarX + SidebarWidth)
                {
                    if (++row >= 16) break;
                    x = SidebarX;
                }
                c.Print(x, row, Grid.Cut(effect, SidebarWidth), tint);
                x += width + 2;
            }
        }
        int y = 16;
        foreach (int i in AnatomyRules.Urgent(P).Take(3))
        {
            int color = PartColor(P, i);
            string state = PartState(P, i);
            string part = Loc.Label(Sim.BodyPart(P, i));
            SidebarPair(c, y++, state.Length > 0 ? part + "  " + state : part, color, $"{P.Hp[i]}/{P.MaxHp[i]}", color);
        }
    }

    // A mobile undead can have a destroyed Core and an intact head.
    static (int Value, int Max) DisplayHp(Actor a) => a.HeadOnly ? (a.Hp[0], a.MaxHp[0]) : a.HasVitality
        ? (a.VitalHp, a.MaxVitalHp) : (a.Hp[1], a.MaxHp[1]);

    int DrawNearbyHp(Grid c, List<Actor> nearby)
    {
        var target = g.LockedTarget;
        c.Print(SidebarX, NearbyRow - 1, target == null ? Loc.T("UI.Sidebar.DrawNearbyHp.01") :
            Grid.Cut(Loc.T("Target.Active", TargetName(target)), SidebarWidth), target == null ? Gold : Aqua);
        if (nearby.Count == 0)
        {
            c.Print(SidebarX + 2, NearbyRow, Loc.T("UI.Sidebar.DrawNearbyHp.02"), Dim);
            return NearbyRow + 1;
        }
        int row = NearbyRow;
        foreach (var a in nearby.OrderBy(a => a.Distance(P)).ThenByDescending(a => a.Hostile).Take(DisplayRules.Nearby))
        {
            int x = SidebarX + 2;
            if (a == target) c.Put(SidebarX, row, '>', Aqua);
            var image = Illusion(a);
            c.Put(x, row, image?.Glyph ?? a.Glyph, image?.Color ?? a.Color);
            string info = image == null ? CreatureLore.Label(g, a) : Loc.T("Hallucination.Unknown");
            int tint = Dim;
            if (image == null && CreatureLore.Certain(g, a))
            {
                var (value, max) = DisplayHp(a);
                info = $"{value}/{max}";
                tint = value * 10 <= max * 3 ? Coral : value * 10 <= max * 6 ? Gold : Moss;
            }
            int right = SidebarX + SidebarWidth - Grid.Width(info);
            c.Print(x + 3, row, Grid.Cut(image?.Name ?? a.DisplayName(g), right - x - 4), a.Hostile ? Coral : a.Companion ? Aqua : Paper);
            c.Print(right, row++, info, tint);
        }
        return row;
    }
}
