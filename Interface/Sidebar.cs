using static Resanagia.Ink;

namespace Resanagia;

internal sealed partial class Adventure
{
    const int SidebarX = 103, SidebarWidth = 30;

    static int Filled(int width, int amount, int max) =>
        (int)Math.Ceiling(width * Math.Clamp(amount / (double)Math.Max(1, max), 0, 1));

    static void SidebarPair(Grid c, int row, string left, int leftColor, string right, int rightColor)
    {
        int room = SidebarWidth - Grid.Width(right);
        c.Print(SidebarX, row, Grid.Cut(left, room - 2), leftColor);
        c.Print(SidebarX + room, row, right, rightColor);
    }

    void DrawSidebar(Grid c, List<Actor> nearby)
    {
        c.Fill(100, 0, Grid.W - 100, MapHeight, Base);
        for (int y = 0; y < MapHeight; y++) c.Put(100, y, '│', Line);

        var tile = Here;
        bool water = tile.Aquatic && tile.Flood == null;
        string level = TravelLayer(tile, P.Z);
        string place = P.Z != 0 && HasLevels ? LevelSite : Location;
        SidebarPair(c, 1, "+  " + g.Name, Gold, $"{Sim.Temperature(g, P.X, P.Y)}℃", Paper);
        c.Print(SidebarX, 3, Date, Aqua);
        SidebarPair(c, 4, place, White, level, P.Z == 0 ? Dim : Gold);
        string terrain = tile.Flood != null && tile.Aquatic ? "浸水中" :
            water ? $"{TileName(tile)}  水深 {tile.Depth}層" :
            tile.Up && tile.Down ? "↕ 上下階段" : tile.Up ? "< 上り階段" : tile.Down ? "> 下り階段" :
            tile.BridgeMaterial != null ? Bridges.Name(tile) :
            tile.Facility != Facility.None ? Facilities[(int)tile.Facility] : TileName(tile);
        if (tile.Trap is { Found: true } floorTrap)
            c.Print(SidebarX, 5, Grid.Cut("^  " + floorTrap.Name, SidebarWidth), Coral);
        else if (g.Ground.FirstOrDefault(i => AtFeet(i) && i.Trap is { Found: true }) is { } chest)
            c.Print(SidebarX, 5, Grid.Cut("=  罠あり  " + chest.Label, SidebarWidth), Coral);
        else if (Discipline.At(g, P.X, P.Y, P.Z) is { } field)
            SidebarPair(c, 5, field.Formula.Name, Lilac, $"残り{field.End - g.Turn}ターン", Dim);
        else if (g.MarkX >= 0 && P.Z == 0)
            SidebarPair(c, 5, terrain, Dim, "* " + Bearing(g.MarkX, g.MarkY), Gold);
        else c.Print(SidebarX, 5, Grid.Cut(terrain, SidebarWidth), Dim);

        c.Rule(SidebarX, 7, SidebarWidth);
        SidebarPair(c, 8, "@  " + P.Name, Sun, $"{P.Gold} G", Gold);
        var hp = GaugeHp(P);
        int hpColor = P.Unconscious || AnatomyRules.Failing(P) || hp.Value * 4 <= hp.Max ? Coral : hp.Value * 2 < hp.Max ? Gold : Moss;
        Meter(10, P.HeadOnly ? "頭部HP" : P.HasVitality ? "全体HP" : "コアHP", hp.Value, hp.Max, hpColor);
        Meter(11, "MP", P.Mp, P.MaxMp, Sky);
        Meter(12, "満腹", P.Hunger, 100, P.Hunger <= 20 ? Coral : Gold);
        if (tile.Aquatic && P.Z < 0)
            Meter(13, "息", P.Air, Talents.Breath(P), P.Air <= (water ? -P.Z : 4) ? Coral : Aqua);

        int load = Society.LoadGrams(P);
        SidebarPair(c, 14, $"速度 {Sim.Speed(P)}", Paper, $"{load / 1000.0:0.0} / {Sim.FreeLoad / 1000} kg", load > Sim.FreeLoad ? Coral : Dim);
        DrawConditions(c);
        c.Rule(SidebarX, 19, SidebarWidth);
        if (page is not (Page.Inspect or Page.Aim)) DrawNearbyHp(c, nearby);

        void Meter(int row, string label, int value, int max, int color)
        {
            string amount = $"{value}/{max}";
            SidebarPair(c, row, label, Paper, amount, color);
            int width = Math.Min(12, SidebarWidth - 9 - Grid.Width(amount));
            int filled = Filled(width, value, max);
            for (int i = 0; i < width; i++)
                c.Put(SidebarX + 8 + i, row, i < filled ? '▄' : '-', i < filled ? color : Line);
        }
    }

    void DrawConditions(Grid c)
    {
        var effects = new List<string>();
        bool failing = AnatomyRules.Failing(P);
        if (failing) effects.Add($"臓器不全  {(P.HasVitality ? "全体HP" : "コアHP")}−{AnatomyRules.LossPerTurn(P)}/ターン");
        else if (P.Unconscious) effects.Add($"意識不明  HP{P.WakeHp}で復帰");
        if (P.Poison > 0) effects.Add($"毒{P.Poison}");
        if (P.Hunger <= 20) effects.Add("飢餓");
        if (P.Exposure > 0)
        {
            var (cold, heat) = Sim.ThermalStress(g, P);
            effects.Add(cold > 0 ? "冷え" : heat > 0 ? "熱気" : "体温回復中");
        }
        if (Sim.Statuses(P, false) is { Length: > 0 } conditions) effects.Add(conditions);
        if (P.Boat) effects.Add(Here.Aquatic ? "乗船" : "筏");
        if (P.Torch > 0) effects.Add($"灯{P.Torch}");
        int y = 16;
        foreach (int i in AnatomyRules.Urgent(P).Take(3))
        {
            int color = PartColor(P, i);
            SidebarPair(c, y, Grid.Cut(Sim.BodyPart(P, i), 10), color, $"{P.Hp[i]}/{P.MaxHp[i]}", color);
            string state = PartState(P, i);
            if (state.Length > 0) c.Print(SidebarX + 12, y, state, color);
            else
            {
                int fill = Filled(8, P.Hp[i], P.MaxHp[i]);
                for (int j = 0; j < 8; j++)
                    c.Put(SidebarX + 12 + j, y, j < fill ? '▄' : '-', j < fill ? color : Line);
            }
            y++;
        }
        if (effects.Count > 0)
            c.Print(SidebarX, y == 16 ? 17 : 15, Grid.Cut(failing ? effects[0] : string.Join("  ", effects), SidebarWidth),
                failing || P.Unconscious || P.Poison > 0 || P.Burning > 0 ? Coral : Aqua);
    }

    // A mobile undead can have a destroyed Core and an intact head.
    static (int Value, int Max) GaugeHp(Actor a) => a.HeadOnly ? (a.Hp[0], a.MaxHp[0]) : a.HasVitality
        ? (a.VitalHp, a.MaxVitalHp) : (a.Hp[1], a.MaxHp[1]);

    void DrawNearbyHp(Grid c, List<Actor> nearby)
    {
        c.Print(SidebarX, 21, "付近の生物", Gold);
        if (nearby.Count == 0)
        {
            c.Print(SidebarX + 2, 23, "見当たらない", Dim);
            return;
        }
        int row = 23;
        foreach (var a in nearby.OrderBy(a => a.Distance(P)).ThenByDescending(a => a.Hostile).Take(5))
        {
            int x = SidebarX + 2;
            c.Put(x, row, a.Glyph, a.Color, a.Hostile ? 0x502129 : a.Companion ? 0x174643 : Base, 2);
            c.Put(x + 3, row, '[', Dim);
            if (CreatureLore.Certain(g, a))
            {
                var (value, max) = GaugeHp(a);
                int filled = Filled(10, value, max);
                int color = filled <= 3 ? Coral : filled <= 6 ? Gold : Moss;
                for (int i = 0; i < filled; i++) c.Put(x + 4 + i * 2, row, '■', color, Base, 2);
            }
            else c.Center(x + 4, row, 20, CreatureLore.Label(g, a), Dim);
            c.Put(x + 24, row, ']', Dim);
            row += 2;
        }
    }
}
