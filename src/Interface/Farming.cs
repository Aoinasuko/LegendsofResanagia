using static Resanagia.Ink;

namespace Resanagia;

internal sealed partial class Adventure
{
    internal static (char Glyph, int Tint) PlantGlyph(Game g, Farming.Stand stand)
    {
        if (!stand.Mature(g)) return ('v', stand.Plot?.Watered == true ? Aqua : Moss);
        var (glyph, tint) = stand.Plot != null ? ('V', Gold) : stand.Species.Type switch
        {
            "キノコ" => ('m', Lilac),
            "薬草" => ('h', Aqua),
            _ => ('w', Sun)
        };
        return (glyph, stand.Dangerous && PlantKnowledge.KnowsEffect(g.Player, stand.Species) ? Coral : tint);
    }

    string FarmDate(long when)
    {
        if (when <= g.Turn) return Loc.T("UI.Farming.FarmDate.01");
        long future = g.Day * 1440 + g.Minute + Game.MinutesPerTurn * (when - g.Turn);
        long day = future / 1440;
        return Loc.T("UI.Farming.FarmDate.02", g.Year + day / 120, SeasonName((int)(day % 120)), day % 30 + 1, future / 60 % 24, future % 60);
    }

    string PlantSummary(int x, int y)
    {
        if (Farming.At(g, x, y, P.Z) is not { } s) return "";
        string name = (s.Plot == null ? Loc.T("UI.Farming.PlantSummary.01") : Loc.T("UI.Farming.PlantSummary.02")) + s.Species.Name;
        string risk = !s.Mature(g) ? FarmDate(s.Ready) + "\n" :
            !PlantKnowledge.KnowsEffect(P, s.Species) ? Loc.T("Flora.UnknownEffect") + "\n" :
            s.Dangerous ? (s.Species.Touch > 0 ? Loc.T("UI.Farming.PlantSummary.03") : "") + (s.Species.Airborne ? Loc.T("UI.Farming.PlantSummary.04") : "") + "\n" : "";
        if (Farming.HarvestOwner(g, s) is { } owner) name += "  " + Loc.T("Fields.Owned", owner.Name);
        return name + "\n" + risk;
    }

    string FarmDescription(Farming.Stand stand)
    {
        var plant = stand.Species;
        var plot = stand.Plot;
        string location = $"{Biomes[(int)g.At(stand.X, stand.Y).Biome]}  {Bearing(stand.X, stand.Y)}    {Sim.Temperature(g, stand.X, stand.Y, 0)} ℃";
        string state = plot == null ? Loc.T("UI.Farming.FarmDescription.01") :
            Loc.T("UI.Farming.FarmDescription.04", plot.Amount + Faiths.Gift(P).ExtraCrops, (plot.Watered ? Loc.T("UI.Farming.FarmDescription.02") : Loc.T("UI.Farming.FarmDescription.03"))) +
            (stand.Mature(g) ? Loc.T("UI.Farming.FarmDescription.05") : Loc.T("UI.Farming.FarmDescription.06") + FarmDate(plot.Ready));
        if (stand.Patch is { } patch)
            state = (PlantKnowledge.KnowsEcology(P, plant) ? Loc.T("UI.Farming.FarmDescription.07", Game.BearingFrom(stand.X, stand.Y, patch.FromX, patch.FromY)) : "") +
                (stand.Mature(g) ? state : Loc.T("UI.Farming.FarmDescription.08") + FarmDate(patch.Ready));
        if (plot == null) state += "\n" + Loc.T("Faith.Chance", Faiths.GatheringChance(P));
        if (Farming.HarvestOwner(g, stand) is { } owner)
            state += "\n" + Loc.T("Fields.Owned", owner.Name) + "  " + Loc.T("Fields.Theft");
        if (plot != null && g.At(stand.X, stand.Y).Tilled)
            state += "\n" + Loc.T("Fields.Protected");
        else if (plot != null)
            state += plot.ProtectedUntil > g.Turn ? Loc.T("UI.Farming.FarmDescription.09", (plot.ProtectedUntil - g.Turn + Game.TurnsPerHour - 1) / Game.TurnsPerHour) : Loc.T("UI.Farming.FarmDescription.10");
        bool known = PlantKnowledge.KnowsEffect(P, plant);
        string warning = known && plant.Touch > 0 ? Loc.T("UI.Farming.FarmDescription.11") : "";
        if (known && plant.Airborne) warning += Loc.T("UI.Farming.FarmDescription.12");
        return location + "\n" + state + "\n\n" + Flora.Describe(plant, P) + warning;
    }

    Row PlantRow(Farming.Stand stand, Action cancel)
    {
        var plant = stand.Species;
        string title = !stand.Mature(g) ? (stand.Plot != null ? Loc.T("UI.Farming.PlantRow.01") : Loc.T("UI.Farming.PlantRow.02")) : stand.Plot == null ? Loc.T("UI.Farming.PlantRow.03") : Loc.T("UI.Farming.PlantRow.04");
        string note = FarmDescription(stand);
        if (stand.Mature(g) && Farming.HarvestOwner(g, stand) != null) title = Loc.T("Fields.Steal");
        bool canAct = stand.Mature(g) && P.Distance(stand.X, stand.Y, 0) <= 1;
        if (!canAct && stand.Mature(g)) note += Loc.T("UI.Farming.PlantRow.05");
        void Take()
        {
            void Harvest() => Act(() => Farming.Reap(g, stand));
            if (plant.Touch > 0 && PlantKnowledge.KnowsEffect(P, plant))
                Confirm(Loc.T("UI.Farming.Take.01"), Loc.T("UI.Farming.Take.02") + note, Harvest, cancel);
            else Harvest();
        }
        var style = PlantGlyph(g, stand);
        return new Row($"{title}  {Column(plant.Name, 23)}{Bearing(stand.X, stand.Y)}", note, canAct ? Take : null, style.Tint);
    }

    void FarmingMenu()
    {
        int level = Talents.Level(P, Talent.農業);
        var nearby = Farming.Nearby(g).Select(c => Farming.At(g, c.X, c.Y, 0)).OfType<Farming.Stand>().ToList();
        int seeds = P.Bag.Count(i => i.Kind == Kind.Seed && !Markets.Unpaid(i));
        List<Row> entries =
        [
            new(Loc.T("UI.Farming.FarmingMenu.01", seeds),
                Loc.T("UI.Farming.FarmingMenu.02") +
                Loc.T("UI.Farming.FarmingMenu.03") + Loc.T("Fields.Help") + "\n" +
                Loc.T("UI.Farming.FarmingMenu.04", level, (level - 1) / 2, (level - 1) / 25),
                SeedInventory, Moss),
            new(Loc.T("UI.Farming.FarmingMenu.05", g.Plots.Count),
                Loc.T("UI.Farming.FarmingMenu.06"), Gardens, Gold),
            new(Loc.T("UI.Farming.FarmingMenu.07"), Loc.T("UI.Farming.FarmingMenu.08"), WildPlants, Aqua),
            new(Loc.T("UI.Farming.FarmingMenu.09"), Loc.T("UI.Farming.FarmingMenu.10"), WeedMenu, Moss),
            new(Loc.T("UI.Farming.FarmingMenu.11"), Loc.T("UI.Farming.FarmingMenu.12"), SpreadHistory, Dim)
        ];
        foreach (var stand in nearby.OrderByDescending(s => s.Plot != null))
        {
            entries.Add(PlantRow(stand, FarmingMenu));
            if (stand.Plot is not { Watered: false } plot || stand.Mature(g)) continue;
            bool local = Farming.LocalWater(g);
            string cost = local ? Loc.T("UI.Farming.FarmingMenu.13") : Loc.T("UI.Farming.FarmingMenu.14");
            long ready = Farming.Forecast(g, stand.Species, stand.X, stand.Y, plot.Sown, plot.Hours, true);
            bool available = ready < plot.Ready && (local || Farming.Flask(g) != null);
            string effect = ready >= plot.Ready ? Loc.T("UI.Farming.FarmingMenu.15") :
                Loc.T("UI.Farming.FarmingMenu.16", FarmDate(plot.Ready), FarmDate(ready));
            string text = cost + "\n\n" + effect + Loc.T("UI.Farming.FarmingMenu.17");
            void Irrigate() => Act(() => Farming.Water(g, stand));
            entries.Add(new(Loc.T("UI.Farming.FarmingMenu.18", Column(stand.Species.Name, 21), Bearing(stand.X, stand.Y)), text,
                !available ? null : local ? Irrigate : () => Confirm(Loc.T("UI.Farming.FarmingMenu.19"), text, Irrigate, FarmingMenu),
                available ? Sky : Dim));
        }
        if (nearby.Count == 0) entries.Add(new(Loc.T("UI.Farming.FarmingMenu.20"), Loc.T("UI.Farming.FarmingMenu.21"), null, Dim));
        Open(Loc.T("UI.Farming.FarmingMenu.22", level, Location, Sim.Temperature(g, P.X, P.Y)),
            entries, CraftMenu, nearby.Count > 0 ? 5 : 0);
    }

    void WeedMenu()
    {
        List<Row> entries = [
            new(Loc.T("UI.Farming.WeedMenu.01"), Loc.T("UI.Farming.WeedMenu.02"), () => Act(() => Farming.Tend(g)), Moss)
        ];
        foreach (var (x, y) in Farming.Nearby(g))
        {
            if (Farming.At(g, x, y, P.Z) is not { Plot: null } stand) continue;
            string text = Loc.T("UI.Farming.WeedMenu.03") + FarmDescription(stand);
            entries.Add(new(Loc.T("UI.Farming.WeedMenu.04", Column(stand.Species.Name, 24), Bearing(x, y)), text,
                () => Confirm(Loc.T("UI.Farming.WeedMenu.05"), text, () => Act(() => Farming.Weed(g, stand)), WeedMenu), PlantGlyph(g, stand).Tint));
        }
        Open(Loc.T("UI.Farming.WeedMenu.06"), entries, FarmingMenu);
    }

    void SpreadHistory()
    {
        var entries = g.PlantChanges.AsEnumerable().Reverse().Select(c =>
        {
            var plant = g.Plants.First(p => p.Id == c.PlantId);
            string habit = PlantKnowledge.KnowsEcology(P, plant)
                ? Loc.T("Flora.Parent", Game.BearingFrom(c.FromX, c.FromY, c.X, c.Y)) + "\n" + Flora.Habit(plant)
                : Loc.T("Flora.UnknownHabit");
            return new Row(Column(plant.Name, 23) + Bearing(c.X, c.Y), RecordText(c.Text) + "\n" + habit + Loc.T("UI.Farming.SpreadHistory.01"),
                () => Mark(c.X, c.Y, plant.Name + Loc.T("UI.Farming.SpreadHistory.02")), c.Text.Contains("侵食") ? Coral : Moss);
        }).ToList();
        if (entries.Count == 0) entries.Add(new(Loc.T("UI.Farming.SpreadHistory.03"), Loc.T("UI.Farming.SpreadHistory.04"), FarmingMenu, Dim));
        Open(Loc.T("UI.Farming.SpreadHistory.05"), entries, FarmingMenu);
    }

    void WildPlants()
    {
        var list = new List<Farming.Stand>();
        int radius = Sim.Radius(g);
        if (P.Z == 0)
            for (int y = P.Y - radius; y <= P.Y + radius; ++y)
                for (int x = P.X - radius; x <= P.X + radius; ++x)
                    if (Farming.At(g, x, y, 0) is { Plot: null } stand && Sim.CanSee(g, x, y)) list.Add(stand);
        var entries = list.OrderBy(s => P.Distance(s.X, s.Y)).Select(s =>
            new Row(Column(s.Species.Name, 24) + Bearing(s.X, s.Y), FarmDescription(s) + Loc.T("UI.Farming.WildPlants.01"),
                () => Mark(s.X, s.Y, s.Species.Name + Loc.T("UI.Farming.WildPlants.02")), PlantGlyph(g, s).Tint)).ToList();
        if (entries.Count == 0) entries.Add(new(Loc.T("UI.Farming.WildPlants.03"), Loc.T("UI.Farming.WildPlants.04"), FarmingMenu, Dim));
        Open(Loc.T("UI.Farming.WildPlants.05"), entries, FarmingMenu);
    }

    void Gardens()
    {
        var entries = g.Plots.Values.OrderBy(p => p.Ready).Select(plot =>
        {
            var plant = g.Plants.First(p => p.Id == plot.PlantId);
            var stand = new Farming.Stand(plot.X, plot.Y, plant, plot);
            string title = Column(plant.Name, 22) + (stand.Mature(g) ? Loc.T("UI.Farming.Gardens.01") : FarmDate(plot.Ready));
            return new Row(title, FarmDescription(stand) + Loc.T("UI.Farming.Gardens.02"),
                () => Mark(plot.X, plot.Y, plant.Name + Loc.T("UI.Farming.Gardens.03")), PlantGlyph(g, stand).Tint);
        }).ToList();
        if (entries.Count == 0) entries.Add(new(Loc.T("UI.Farming.Gardens.04"), Loc.T("UI.Farming.Gardens.05"), FarmingMenu, Dim));
        Open(Loc.T("UI.Farming.Gardens.06"), entries, FarmingMenu);
    }

    void SeedInventory()
    {
        var entries = Inventory.Stacks(P.Bag.Where(i => Farming.FromSeed(g, i) != null)).Select(s =>
        {
            var seed = s.Item;
            var plant = Farming.FromSeed(g, seed)!;
            string status = plant.Biomes.Contains(Here.Biome) && P.Z == 0 ? Loc.T("UI.Farming.SeedInventory.01") : Loc.T("UI.Farming.SeedInventory.02");
            return new Row(Column(seed.Name, 28) + $"× {s.Count}", Loc.T("UI.Farming.SeedInventory.03", status, Flora.Describe(plant, P)),
                () => PlantSeedMenu(seed, true), Moss);
        }).ToList();
        if (entries.Count == 0)
            entries.Add(new(Loc.T("UI.Farming.SeedInventory.04"), Loc.T("UI.Farming.SeedInventory.05"), FarmingMenu, Dim));
        Open(Loc.T("UI.Farming.SeedInventory.06"), entries, FarmingMenu);
    }

    void PlantSeedMenu(Item seed, bool fromGarden = false)
    {
        if (Farming.FromSeed(g, seed) is not { } plant) return;
        int level = Talents.Level(P, Talent.農業);
        var entries = new List<Row>();
        foreach (var (x, y) in Farming.Nearby(g))
        {
            if (!Farming.Clear(g, x, y)) continue;
            var tile = g.At(x, y);
            bool fits = Farming.CanGrow(g, plant, x, y);
            string label = $"{Column(Bearing(x, y), 14)}{Biomes[(int)tile.Biome]}  {TileName(tile)}  {Sim.Temperature(g, x, y)} ℃";
            string forecast = fits ? Loc.T("UI.Farming.PlantSeedMenu.01") + FarmDate(Farming.Forecast(g, plant, x, y, g.Turn, Farming.GrowthHours(plant, level), false)) +
                Loc.T("UI.Farming.PlantSeedMenu.02", Farming.Yield(plant, level)) : Loc.T("UI.Farming.PlantSeedMenu.03");
            string text = $"{Bearing(x, y)}\n{forecast}\n\n{Flora.Describe(plant, P)}";
            void Sow() => Act(() => Farming.Sow(g, seed, x, y));
            entries.Add(new(label, text, !fits ? null : (plant.Touch > 0 || plant.Airborne) && PlantKnowledge.KnowsEffect(P, plant) ?
                () => Confirm(Loc.T("UI.Farming.PlantSeedMenu.04"), text, Sow, () => PlantSeedMenu(seed, fromGarden)) : Sow,
                fits ? Moss : Dim));
        }
        if (entries.Count == 0)
            entries.Add(new(Loc.T("UI.Farming.PlantSeedMenu.05"), Loc.T("UI.Farming.PlantSeedMenu.06") + Flora.Describe(plant, P), null, Dim));
        Open(seed.Name + Loc.T("UI.Farming.PlantSeedMenu.07"), entries, fromGarden ? SeedInventory : () => Pack());
    }
}
