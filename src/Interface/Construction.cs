using static Resanagia.Ink;

namespace Resanagia;

internal sealed partial class Adventure
{
    void ConstructionActions(Actor teacher, List<Row> menu)
    {
        if (!Smithing.Teacher(g, teacher)) return;
        var lessons = Construction.Plans.Values.Where(p => p.Teachers.Contains(teacher.Facility) &&
            !p.Learned(P)).ToArray();
        if (lessons.Length == 0) return;
        menu.Add(new(Loc.T("UI.Construction.ConstructionActions.01"), Loc.T("UI.Construction.ConstructionActions.02") +
            string.Join("、", lessons.Select(p => p.Name)), () =>
                Open(teacher.Name + Loc.T("UI.Construction.ConstructionActions.03"), lessons.Select(plan =>
                    new Row($"{plan.Glyph}   {plan.Name}", PlanText(plan) + Loc.T("UI.Construction.ConstructionActions.04"),
                        () => Act(() => Construction.Learn(g, teacher, plan.Id)), plan.Color)), () => Meet(teacher)), Gold));
    }

    static string MaterialsFor(BuildingPlan plan) => string.Join(Loc.T("UI.Construction.MaterialsFor.01"),
        plan.Choices.Select(p => p.Material.Group switch
        {
            "wood" => Loc.T("UI.Construction.MaterialsFor.02"),
            "stone" => Loc.T("UI.Construction.MaterialsFor.03"),
            "metal" => Loc.T("UI.Construction.MaterialsFor.04"),
            "gem" => Loc.T("UI.Construction.MaterialsFor.05"),
            "cloth" => Loc.T("UI.Construction.MaterialsFor.06"),
            "hide" => Loc.T("UI.Construction.MaterialsFor.07"),
            var group => group
        }).Distinct());

    string PlanText(BuildingPlan plan, WorkshopPart? material = null)
    {
        if (plan.Station != null) material ??= plan.Choices[0];
        string costs = material == null ? Loc.T("UI.Construction.PlanText.01", MaterialsFor(plan), plan.Units) :
            Loc.T("UI.Construction.PlanText.02", material.Name, plan.Units, Construction.Stock(P, material).Count());
        foreach (var extra in plan.Extras)
            costs += Loc.T("UI.Construction.PlanText.03", extra.Part.Name, extra.Amount, Construction.Stock(P, extra.Part).Count());
        string lesson = plan.IsStorey ? Loc.T("UI.Construction.PlanText.04") : Loc.T("UI.Construction.PlanText.05", Workshops(plan.Teachers));
        return Loc.T("UI.Construction.PlanText.06", plan.Description, costs, lesson);
    }

    static string BuildSection(bool terrain) => Loc.T(terrain ? "UI.Build.Terrain" : "UI.Build.Furniture");

    void PlacedRows(List<Row> entries, int x, int y)
    {
        var tile = g.At(x, y, P.Z);
        if (Construction.At(g, x, y, P.Z) is { } fixture)
            entries.Add(BuildingRow(fixture) with { Section = BuildSection(fixture.Plan.IsTerrain) });
        if (tile.BuiltLevel) entries.Add(StoreyRow(x, y) with { Section = BuildSection(true) });
        if (tile.BridgeMaterial != null) entries.Add(BridgeRow(x, y) with { Section = BuildSection(true) });
    }

    void BuildList(string title, List<Row> entries, int selected, string footer)
    {
        // Group after picking a target so a bench on a bridge takes priority over the bridge.
        var focus = selected >= 0 ? entries[selected] : entries.Find(r => r.Choose != null);
        string terrain = BuildSection(true);
        var grouped = entries.OrderBy(r => r.Section != terrain).ToList();
        void SwitchSection()
        {
            int next = rows.FindIndex(r => r.Section != rows[cursor].Section);
            if (next >= 0) cursor = next;
        }
        Open(title, grouped, selected: grouped.FindIndex(r => ReferenceEquals(r, focus)), footer: footer, tab: SwitchSection);
    }

    Row PlanRow(BuildingPlan plan, bool catalogue)
    {
        bool learned = plan.Learned(P);
        string text = learned ? string.Join("\n", plan.Choices.Select(m =>
            Loc.T("UI.Construction.ConstructionMenu.03", Column(m.Name, 22), Construction.Stock(P, m).Count(), plan.Units, SupplyPlace(m)))) :
            Loc.T("UI.Construction.ConstructionMenu.04");
        string state = Loc.T(!learned ? "UI.Construction.ConstructionMenu.06" :
            catalogue ? "UI.Construction.ConstructionMenu.05" : "UI.Build.Short");
        return new($"{state}   {plan.Glyph}   {plan.Name}", PlanText(plan) + "\n\n" + text,
            catalogue && learned ? StartBuild : null, catalogue && learned ? Paper : Dim, Section: BuildSection(plan.IsTerrain));
    }

    void ConstructionMenu()
    {
        List<Row> entries = [];
        for (int y = P.Y - 1; y <= P.Y + 1; y++)
            for (int x = P.X - 1; x <= P.X + 1; x++)
                PlacedRows(entries, x, y);
        entries.Add(new(Loc.T("UI.Construction.ConstructionMenu.01"), Loc.T("UI.Construction.ConstructionMenu.02"), StartBuild, Gold,
            Section: BuildSection(true)));
        foreach (var plan in Construction.Plans.Values.OrderByDescending(p => p.Learned(P)))
            entries.Add(PlanRow(plan, catalogue: true));
        BuildList(Loc.T("UI.Construction.ConstructionMenu.07", Game.LevelName(P.Z), Talents.Level(P, Talent.道具製作)),
            entries, 0, Loc.T("UI.Construction.ConstructionMenu.08"));
    }

    void BuildAt(int x, int y)
    {
        var entries = new List<Row>();
        PlacedRows(entries, x, y);
        bool placed = entries.Count > 0;
        int previous = -1;
        var unavailable = new List<Row>();
        BaseKnowledge.Observe(g);
        foreach (var plan in Construction.Plans.Values.OrderByDescending(p => p.Learned(P)))
        {
            if (!plan.Learned(P))
            {
                unavailable.Add(PlanRow(plan, catalogue: false));
                continue;
            }
            int first = entries.Count;
            foreach (var part in plan.Choices)
            {
                bool last = P.LastPlan == plan.Id && P.LastMaterial == part.Id;
                if (!last && !Construction.Stock(P, part).Any()) continue;
                string reason = Construction.Requirements(g, plan, part, x, y);
                int minutes = Fieldwork.BuildTime(P, plan, part) * Game.MinutesPerTurn;
                bool down = plan.Kind == BuildingKind.Stairs && g.At(x, y, P.Z).Open;
                string action = plan.Kind != BuildingKind.Stairs ? Loc.T("UI.Construction.BuildAt.01") :
                    down ? Loc.T("UI.Construction.BuildAt.02") : Loc.T("UI.Construction.BuildAt.03");
                string label = $"{(down ? '>' : plan.Glyph)}   {Column(part.Material.Name + Loc.T("UI.Construction.BuildAt.04") + plan.Name, 27)}" +
                    (reason == "" ? Loc.T("UI.Construction.BuildAt.05", minutes) : Loc.T("UI.Construction.BuildAt.06"));
                if (last) previous = entries.Count;
                entries.Add(new(label, PlanText(plan, part) + Loc.T("UI.Construction.BuildAt.07", minutes) +
                    (reason == "" ? Loc.T("UI.Construction.BuildAt.08", action) : reason),
                    reason == "" ? () => Act(() => Fieldwork.Build(g, plan, part, x, y), false) : null,
                    reason == "" ? plan.Color : Dim, Section: BuildSection(plan.IsTerrain)));
            }
            if (entries.Count == first) unavailable.Add(PlanRow(plan, catalogue: false));
        }
        int creations = entries.Count;
        CreationRows(entries, x, y, ref previous);
        for (int i = creations; i < entries.Count; i++)
            entries[i] = entries[i] with { Section = BuildSection(false) };
        entries.AddRange(unavailable);
        BuildList(Loc.T("UI.Construction.BuildAt.11", Game.LevelName(P.Z), Bearing(x, y)), entries,
            placed ? 0 : previous, Loc.T("UI.Construction.BuildAt.12"));
    }

    Row StoreyRow(int x, int y)
    {
        int z = P.Z;
        var tile = g.At(x, y, z);
        bool near = P.Distance(x, y) <= 1;
        var (glyph, target) = tile.StairAbove != null ? ('<', Loc.T("UI.Construction.StoreyRow.01")) :
            tile.StairBelow != null ? ('>', Loc.T("UI.Construction.StoreyRow.02")) : ('.', Loc.T("UI.Construction.StoreyRow.03"));
        string name = Storeys.Name(tile);
        string warning = WorkSite(x, y, z) + Loc.T("UI.Construction.StoreyRow.04", name) +
            Loc.T("UI.Construction.StoreyRow.05") + FlowRisk(x, y, z);
        string detail = Storeys.Description(tile) + "\n\n" + (near ? Loc.T("UI.Construction.StoreyRow.06", target) : Loc.T("UI.Construction.StoreyRow.07"));
        return new(Loc.T("UI.Construction.StoreyRow.08", glyph, name, Bearing(x, y)), detail, near ?
            () => Confirm(target + Loc.T("UI.Construction.StoreyRow.09"), warning,
                () => Act(() => Storeys.Remove(g, x, y, z)), () => BuildAt(x, y))
            : null, glyph == '.' ? Gold : Aqua);
    }

    Row BridgeRow(int x, int y)
    {
        int z = P.Z;
        var tile = g.At(x, y, z);
        bool near = P.Distance(x, y) <= 1;
        string name = Bridges.Name(tile);
        string warning = WorkSite(x, y, z) + Loc.T("UI.Construction.BridgeRow.01", name);
        if (Construction.At(g, x, y, z) is { } work)
        {
            string above = work.Support == null ? work.Name : Loc.T("UI.Construction.BridgeRow.02", work.Support.Name, work.Name);
            warning += Loc.T("UI.Construction.BridgeRow.03", above) + (work.Suits.Count > 0 ? Loc.T("UI.Construction.BridgeRow.04") : "");
        }
        if (tile.BuiltSteps)
            warning += Loc.T("UI.Construction.BridgeRow.05");
        warning += Loc.T("UI.Construction.BridgeRow.06");
        warning += tile.UnderBridge switch
        {
            Terrain.Lava => Loc.T("UI.Construction.BridgeRow.07"),
            Terrain.Water or Terrain.Sea or Terrain.Fall => Loc.T("UI.Construction.BridgeRow.08"),
            _ => Loc.T("UI.Construction.BridgeRow.09")
        };
        if (near && (P.Distance(x, y) == 0 ? P : g.Occupant(x, y, z)) is { } victim)
            warning += Loc.T("UI.Construction.BridgeRow.10") + (victim == P ? Loc.T("UI.Construction.BridgeRow.11") : victim.DisplayName(g));
        string description = Bridges.Description(tile) + "\n\n" + (near ? Loc.T("UI.Construction.BridgeRow.12") + warning : Loc.T("UI.Construction.BridgeRow.13"));
        return new($"=   {name}  {Bearing(x, y)}", description, near ?
            () => Confirm(Loc.T("UI.Construction.BridgeRow.14"), warning,
                () => Act(() => P.Distance(x, y, z) <= 1 && Bridges.Break(g, x, y, z)), () => BuildAt(x, y))
            : null, Bridges.Color(tile.BridgeMaterial));
    }

    Row BuildingRow(Furnishing f)
    {
        bool near = P.Distance(f.X, f.Y, f.Z) <= 1;
        string hint = near ? Loc.T("UI.Construction.BuildingRow.01") : Loc.T("UI.Construction.BuildingRow.02");
        string detail = f.Plan.Kind == BuildingKind.Rack ? Loc.T("UI.Construction.BuildingRow.03", f.Suits.Count, Sharing.Status(f.Shared)) : "";
        if (f.Support != null) detail += Loc.T("UI.Construction.BuildingRow.04") + f.Support.Name;
        return new(Loc.T("UI.Construction.BuildingRow.05", f.Glyph, f.Name, Bearing(f.X, f.Y)), f.Description + detail + "\n\n" + hint,
            near ? () => FurnitureOptions(f) : null, f.Color);
    }

    void FurnitureOptions(Furnishing f)
    {
        if (f.StationItem != null) { StationOptions(f); return; }
        List<Row> entries = [];
        if (f.Plan.Kind == BuildingKind.Bed)
            entries.Add(new(Loc.T("UI.Construction.FurnitureOptions.01"), f.Description + Loc.T("UI.Construction.FurnitureOptions.02"), () => RestOptions(false), Moss));
        if (f.Plan.Kind == BuildingKind.Rack)
        {
            string outfit = Loc.T("UI.Construction.FurnitureOptions.03") +
                string.Join('\n', Construction.Slots.Select(slot =>
                    $"{Gear.Label(slot)}    {Gear.At(P, slot)?.Name ?? Loc.T("UI.Construction.FurnitureOptions.04")} → {f.Suits.GetValueOrDefault(slot)?.Name ?? Loc.T("UI.Construction.FurnitureOptions.04")}"));
            if (f.Suits.ContainsKey(WearSlot.Shield) && Hands.Restriction(P, WearSlot.Shield) is { } reason)
                entries.Add(new(Loc.T("UI.Construction.FurnitureOptions.05"), reason + Loc.T("UI.Construction.FurnitureOptions.06") + outfit, null, Dim));
            else entries.Add(new(Loc.T("UI.Construction.FurnitureOptions.07"), outfit + Loc.T("UI.Construction.FurnitureOptions.08"),
                () => Act(() => Construction.Swap(g, f)), Moss));
            foreach (var (slot, item) in f.Suits)
                entries.Add(new(Loc.T("UI.Construction.FurnitureOptions.09", Gear.Label(slot), item.Label), Loc.T("UI.Construction.FurnitureOptions.10") + outfit,
                    () => Act(() => Construction.Take(g, f, slot)), Gold));
            foreach (var item in P.Bag.Where(Construction.Wearable))
            {
                var slot = Gear.Slot(item);
                bool empty = !f.Suits.ContainsKey(slot);
                entries.Add(new(Loc.T("UI.Construction.FurnitureOptions.11", Gear.Label(slot), item.Label), (empty ? Loc.T("UI.Construction.FurnitureOptions.12") :
                    Loc.T("UI.Construction.FurnitureOptions.13")) + "\n\n" + outfit,
                    empty ? () => Act(() => Construction.Hang(g, f, item)) : null, empty ? Paper : Dim));
            }
        }
        if (Sharing.Owned(g, f)) entries.Add(SharingRow(f.Shared, () => Sharing.Toggle(g, f)));
        if (f.Plan.Interval > 0)
        {
            bool ready = g.Turn >= f.NextUse;
            entries.Add(new(ready ? Loc.T("UI.Construction.FurnitureOptions.14") : Loc.T("UI.Construction.FurnitureOptions.15", f.NextUse - g.Turn), f.Plan.Description,
                ready ? () => Act(() => Construction.Activate(g, f)) : null, ready ? Aqua : Dim));
        }
        entries.Add(new(Loc.T("UI.Construction.FurnitureOptions.16"), f.Description + "\n\n" + DismantleNote(f), f.Suits.Count == 0 ?
            () => ConfirmDismantle(f, () => FurnitureOptions(f)) : null, Coral));
        Open($"{f.Glyph}   {f.Name}    /    {Bearing(f.X, f.Y)}", entries, () => BuildAt(f.X, f.Y));
    }

    string DismantleNote(Furnishing f)
    {
        int salvage = f.Plan.Units / 2;
        string note = f.Suits.Count > 0 ? Loc.T("UI.Construction.DismantleNote.01") :
            salvage == 0 ? Loc.T("UI.Construction.DismantleNote.02") : Loc.T("UI.Construction.DismantleNote.03", Workshop.Parts[f.MaterialId].Name, salvage);
        if (f.Support != null) note += Loc.T("UI.Construction.DismantleNote.04");
        if (f.Plan.Bearing || f.Plan.Kind == BuildingKind.Wall)
            note += Loc.T("UI.Construction.DismantleNote.05") + FlowRisk(f.X, f.Y, f.Z);
        return WorkSite(f.X, f.Y, f.Z) + note;
    }

    void ConfirmDismantle(Furnishing f, Action cancel) =>
        Confirm(f.Name + Loc.T("UI.Construction.ConfirmDismantle.01"), DismantleNote(f), () => Act(() => Construction.Dismantle(g, f)), cancel);
}
