using static Resanagia.Ink;
namespace Resanagia;

internal sealed partial class Adventure
{
    void Journal(bool old = false, int selected = 0)
    {
        var records = g.Rumors.Where(r => r.Obsolete == old && (r.Level > 0 || r.Obsolete)).Select((r, j) =>
        {
            if (old && r.ItemId != 0)
                return new Row(Loc.T("UI.Records.Journal.01", r.Name), Loc.T("UI.Records.Journal.02", Society.HistoryDate(r.EventYear), r.Detail),
                    () => History(itemId: r.ItemId, cancel: () => Journal(true, j)), Gold);
            var people = g.Actors.Where(a => r.Sources.Contains(a.Id)).Select(a => a.DisplayName(g));
            string degree = new[] { Loc.T("UI.Records.Journal.03"), Loc.T("UI.Records.Journal.04"), Loc.T("UI.Records.Journal.05"), Loc.T("UI.Records.Journal.06") }[r.Level];
            return new Row($"[{degree}]  {(r.Level > 0 ? r.DisplayName(g) : Perception.Hidden(g, r.ActorId) ? Loc.T("UI.Records.Journal.07") : r.Subject)}", Society.RumorText(g, r) +
                Loc.T("UI.Records.Journal.08") + string.Join("\n", people) + (r.Level == 3 ? Loc.T("UI.Records.Journal.09") :
                    r.IsDragon ? "\n\n" + Loc.T("Talk.Journal." + r.Level) :
                    r.IsLocation ? "\n\n" + Loc.T("Rumor.Place.Follow", g.Site(r.LocationAnchorId)!.Name) : Loc.T("UI.Records.Journal.10")),
                r.Level == 3 ? () => { if (r.Z != 0 && g.Site(r.SiteId) is { } home) Atlas(home.X, home.Y); else Atlas(r.X, r.Y); }
            : null, old ? Dim : r.Level == 3 ? Aqua : r.Level == 2 ? Gold : Paper);
        }).ToList();
        if (records.Count == 0) records.Add(new(Loc.T("UI.Records.Journal.11"), old ? Loc.T("UI.Records.Journal.12") :
            Loc.T("UI.Records.Journal.13")));
        Open(old ? Loc.T("UI.Records.Journal.14") : Loc.T("UI.Records.Journal.15"), records, null, selected, JournalTabs, () =>
        {
            if (!old && TabStep < 0) CreatureBook();
            else if (old && TabStep > 0) Notes();
            else Journal(!old);
        });
    }
    void History(int tab = 0, int itemId = 0, Action? cancel = null)
    {
        var names = new[] { Loc.T("UI.Records.History.01"), Loc.T("UI.Records.History.02"), Loc.T("UI.Records.History.03"), Loc.T("UI.Records.History.04"), Loc.T("UI.Records.History.05"), Loc.T("UI.Records.History.06"), Loc.T("UI.Records.History.07") };
        var known = Known().ToHashSet();
        IEnumerable<Row> records = tab switch
        {
            0 => g.History.AsEnumerable().Reverse().Select(e =>
            {
                var site = g.Site(e.SiteId);
                bool located = site != null && known.Contains(site);
                if (e.DecorId != 0) return DecorRecord(g.Decor[e.DecorId - 1], located);
                string summary = e.Text.Contains("根城") ? RecordText(e.Text) : e.Text;
                string body = summary;
                int line = summary.IndexOf('\n');
                if (e.ItemId != 0 && line > 0)
                {
                    body = summary[(line + 1)..];
                    summary = summary[..line];
                }
                string detail = site == null ? body : body + "\n\n" + (e.ItemId == 0 ? "" : site.Name + "\n") +
                    SiteInfo(site, !e.Text.Contains(site.Origin)) + (located ? Loc.T("UI.Records.History.08") : Loc.T("UI.Records.History.09"));
                return new Row(Loc.T("UI.Records.History.10", Society.HistoryDate(e.Year), summary), detail, located ? () => Atlas(site!.X, site.Y) : null,
                    e.ItemId != 0 ? Coral : site != null ? Aqua : e.Text.StartsWith('〈') ? Gold : Paper);
            }),
            1 => g.Nations.Select(n => new Row(n.Name, Loc.T("UI.Records.History.13", n.Founded, (n.Ruined == 0 ? Loc.T("UI.Records.History.11") : n.Ruined + Loc.T("UI.Records.History.12"))) +
                Family.Crown(n) + "\n" + Technology.Summary(g, n.Id, true) + Loc.T("UI.Records.History.14") + string.Join("\n", g.Nations.Where(t => n.Wars.Contains(t.Id)).Select(t => t.Name)) +
                Loc.T("UI.Records.History.15") + string.Join("\n", g.Sites.Where(s => s.IsTown && s.NationId == n.Id).Select(s => s.Name)), null, n.Ruined == 0 ? Aqua : Dim)),
            2 => g.Catalog.OrderBy(i => i.Year).Select(i => new Row(Loc.T("UI.Records.History.16", i.Year, i.Label), ItemText(i), null, Hue(i))),
            6 => g.Decor.AsEnumerable().Reverse().Select(d => DecorRecord(d, known.Contains(g.Site(d.SiteId)!))),
            5 => g.Formulas.AsEnumerable().Reverse().Select((f, n) =>
                ResearchRecord(f, () => { History(5, itemId, cancel); cursor = n; })),
            4 => g.Discoveries.AsEnumerable().Reverse().Select(d => new Row(
                Loc.T("UI.Records.History.16", d.Product.Year, d.Product.Label), ResearchDetails(d), () => Lineage(d, itemId, cancel),
                d.Product.Kind == Kind.Potion ? Moss : Sky)),
            _ => known.OrderBy(s => s.Founded).Select(s => new Row(s.Name, SiteInfo(s) +
                (s.Origin.Length == 0 ? Loc.T("UI.Records.History.17", s.Founded) : "") + Loc.T("UI.Records.History.08"), () => Atlas(s.X, s.Y)))
        };
        int selected = tab == 0 && itemId != 0 ? g.History.Count - 1 - g.History.FindIndex(e => e.ItemId == itemId) : 0;
        Open(Loc.T("UI.Records.History.18", g.Name, names[tab]), records.Select(r => r with { Section = names[tab] }), cancel, selected,
            Loc.T("UI.Records.History.19"), () => History(Cycle(tab + TabStep, names.Length), itemId, cancel));
    }
    string ResearchDetails(Discovery d)
    {
        var item = d.Product;
        var previous = Technology.Parent(g, d);
        string markets = string.Join("\n", d.Learned.Select(pair =>
        {
            var town = g.Site(pair.Key)!;
            var seller = g.Actors.Find(a => a.Alive && a.Role == Role.Merchant && a.SiteId == town.Id &&
                Markets.Stock(g, a).Any(i => i.DiscoveryId == item.Id));
            string stock = !town.IsTown ? Loc.T("UI.Records.ResearchDetails.01") : seller == null ? Loc.T("UI.Records.ResearchDetails.02") : Facilities[(int)seller.Facility] + Loc.T("UI.Records.ResearchDetails.03");
            return Loc.T("UI.Records.ResearchDetails.04", pair.Value, town.Name, stock);
        }));
        return $"{g.Nations.Single(n => n.Id == d.NationId).Name}   {g.Site(d.SiteId)!.Name}\n" +
            Loc.T("UI.Records.ResearchDetails.07", (item.Kind == Kind.Potion ? Loc.T("UI.Records.ResearchDetails.05") : Loc.T("UI.Records.ResearchDetails.06")), d.Stage) +
            Loc.T("UI.Records.ResearchDetails.08", previous.Label, item.Effect, previous.Power, item.Power) +
            (item.Kind == Kind.Armor ? Loc.T("UI.Records.ResearchDetails.09", Inventory.Kg(previous.Weight), Inventory.Kg(item.Weight)) : "") +
            Loc.T("UI.Records.ResearchDetails.10", item.Recipe, markets);
    }

    void Lineage(Discovery d, int itemId, Action? cancel)
    {
        int index = cursor;
        List<Row> entries = [];
        var item = d.Product;
        while (true)
        {
            entries.Add(new(Loc.T("UI.Records.Lineage.01", item.Year, item.Label), ItemText(item), null, Hue(item)));
            var source = g.Discoveries.Find(r => r.Product.Id == item.Id);
            if (source == null) break;
            item = Technology.Parent(g, source);
        }
        Open(Loc.T("UI.Records.Lineage.02", d.Product.Label), entries, () => { History(4, itemId, cancel); cursor = index; });
    }
    static string Service(Facility f) => f switch
    {
        Facility.Tavern => Loc.T("UI.Records.Service.01"),
        Facility.Smith => Loc.T("UI.Records.Service.02"),
        Facility.Magic => Loc.T("UI.Records.Service.03"),
        Facility.Market => Loc.T("UI.Records.Service.04"),
        Facility.Inn => Loc.T("UI.Records.Service.05"),
        Facility.Hall => Loc.T("UI.Records.Service.06"),
        Facility.Temple => Loc.T("UI.Records.Service.07", FacilityMark(Facility.Church).Glyph),
        Facility.Church => Loc.T("UI.Records.Service.08", Restoration.Fee),
        Facility.Home => Loc.T("UI.Records.Service.09"),
        _ => Loc.T("UI.Records.Service.10")
    };
    IEnumerable<(int X, int Y, Facility Type)> Doors(Site town)
    {
        foreach (var (x, y, tile) in g.Cells(town, 0))
        {
            if (tile.Terrain != Terrain.Door) continue;
            foreach (var (dx, dy) in new[] { (0, -1), (0, 1), (1, 0), (-1, 0) })
            {
                var f = g.At(x + dx, y + dy).Facility;
                if (f != Facility.None) { yield return (x, y, f); break; }
            }
        }
    }
    void Guide()
    {
        if (HasLevels) { OpenFloors(); return; }
        if (Local is not { IsTown: true } s) { Atlas(P.X, P.Y); return; }
        var records = Doors(s).OrderBy(d => d.Type == Facility.Tavern ? 0 : (int)d.Type).Select(d =>
            new Row($"{Facilities[(int)d.Type]}   {FacilityMark(d.Type).Glyph}   {Bearing(d.X, d.Y)}", Service(d.Type) +
                Loc.T("UI.Records.Guide.01") + SiteInfo(s),
                () => Travel(d.X, d.Y), FacilityMark(d.Type).Color));
        Open(s.Name + Loc.T("UI.Records.Guide.02"), records.Append(BoardGuide(s)).Append(
            new Row(Loc.T("UI.Records.Guide.03"), Loc.T("UI.Records.Guide.04"), () => LocalDecor(s), Lilac)));
    }
    Row DecorRecord(DecorDesign d, bool located)
    {
        var town = g.Site(d.SiteId)!;
        return new(Loc.T("UI.Records.DecorRecord.01", d.Year, d.Glyph, d.Name), Heritage.Describe(g, d) +
            (located ? Loc.T("UI.Records.DecorRecord.02") : Loc.T("UI.Records.DecorRecord.03")),
            located ? () => Atlas(town.X, town.Y) : null, d.Color);
    }
    void LocalDecor(Site town)
    {
        var furnishings = g.Cells(town, 0).GroupBy(c => Heritage.At(g, c.X, c.Y, 0))
            .Where(group => group.Key != null).OrderByDescending(group => group.Key!.Year);
        Open(town.Name + Loc.T("UI.Records.LocalDecor.01"), furnishings.Select(group =>
        {
            var d = group.Key!;
            var sample = group.MinBy(c => P.Distance(c.X, c.Y));
            return new Row($"{d.Glyph}   {d.Name}", Heritage.Describe(g, d) +
                Loc.T("UI.Records.LocalDecor.02", group.Count(), Facilities[(int)sample.Tile.Facility], Bearing(sample.X, sample.Y)),
                () => Mark(sample.X, sample.Y, d.Name), d.Color);
        }), Guide);
    }
    void Civic(Facility facility = Facility.None)
    {
        if (CampMenu()) return;
        if (P.Z != 0 || Local is { EndZ: not 0 }) { Guide(); return; }
        if (Local is not { IsTown: true } town)
        {
            var settlers = g.Actors.Where(a => a.Alive && a.Companion && !Perception.Hidden(P, a) && !a.Detained && !Family.Child(a) && a.Z == 0 && a.Role != Role.Animal);
            if (!settlers.Any()) { g.Log(Loc.T("Log.Records.Civic.01")); return; }
            Open(Loc.T("UI.Records.Civic.01"), settlers.Select(a => new Row(TargetName(a), Profile(a) + Loc.T("UI.Records.Civic.02"),
                () => Confirm(Loc.T("UI.Records.Civic.03"), TargetName(a) + Loc.T("UI.Records.Civic.04"), () => Act(() => WorldGen.Found(g, a))))));
            return;
        }
        if (facility == Facility.None) facility = Here.Facility;
        if (facility == Facility.None) facility = Doors(town).FirstOrDefault(d => P.Distance(d.X, d.Y) == 0).Type;
        var opts = new List<Row>();
        if (Justice.Wanted(g, town.Id))
        {
            opts.Add(new(Loc.T("UI.Records.Civic.05"), SiteInfo(town), null, Coral));
            facility = Facility.None;
        }
        else if (Guilds.Branches(g, town).Any()) opts.Add(new(Loc.T("UI.Records.Civic.06"), Loc.T("UI.Records.Civic.07"), GuildMenu, Gold));
        if (facility is Facility.Smith or Facility.Tavern or Facility.Market or Facility.Magic)
            opts.Add(new(Loc.T("UI.Records.Civic.08"), Loc.T("UI.Records.Civic.09"), CraftMenu, Gold));
        if (facility == Facility.Inn) opts.Add(new(Loc.T("UI.Records.Civic.10"), Service(facility), () => RestOptions(true), Gold));
        if (facility == Facility.Church) opts.Insert(0, ChurchService(town));
        if (facility == Facility.Temple) opts.Add(new(Loc.T("UI.Records.Civic.11"), Service(facility), () => Healing(() => Act(() =>
        {
            if (P.Gold < 12) { g.Log(Loc.T("Log.Records.Civic.02")); return false; }
            P.Gold -= 12; Sim.Detox(P, 10000); Sim.Heal(g, P, 10000); g.Log(Loc.T("Log.Records.Civic.03")); return true;
        }), () => Civic(facility)), Aqua));
        if (facility == Facility.Hall)
        {
            opts.Add(new(Loc.T("UI.Records.Civic.12"), Loc.T("UI.Records.Civic.13"), () => Act(() =>
            {
                var nearby = g.Sites.Where(s => !s.Discovered && !s.IsTown && s.Kind != SiteKind.Lair)
                    .OrderBy(s => P.Distance(s.X, s.Y)).Take(3).ToArray();
                if (nearby.Length == 0 || P.Gold < 3) { g.Log(Loc.T("Log.Records.Civic.04")); return false; }
                P.Gold -= 3; foreach (var s in nearby) s.Discovered = true;
                g.Log(Loc.T("Log.Records.Civic.05") + string.Join("、", nearby.Select(s => s.Name))); return true;
            }), Gold));
            opts.Add(new(Loc.T("UI.Records.Civic.14"), Loc.T("UI.Records.Civic.15"), () =>
                Open(Loc.T("UI.Records.Civic.16"), g.Sites.Where(s => s.IsTown && s.NationId != town.NationId).Select(s => new Row(s.Name,
                    SiteInfo(s), () => Confirm(Loc.T("UI.Records.Civic.17"), s.Name + Loc.T("UI.Records.Civic.18"), () => Act(() => WorldGen.War(g, town, s)))))), Coral));
        }
        foreach (var a in Visible(1).Where(a => !a.Hostile)) opts.Add(new(TargetName(a) + Loc.T("UI.Records.Civic.19"), Profile(a), () => Meet(a)));
        opts.Add(new(Loc.T("UI.Records.Civic.20"), SiteInfo(town), Guide));
        Open(town.Name + "    /    " + Facilities[(int)facility], opts);
    }
    string ControlGuide()
    {
        string Entry(int i)
        {
            if (i >= Shortcuts.Actions.Length) return "";
            var (name, command) = Shortcuts.Actions[i];
            string key = Shortcuts.Label(Settings.Bindings.GetValueOrDefault(command, command));
            return $"{key,-8} {name}";
        }
        var lines = new List<string>
        {
            Loc.T("UI.Records.ControlGuide.01")
        };
        int half = (Shortcuts.Actions.Length + 1) / 2;
        for (int i = 0; i < half; i++)
        {
            string left = Entry(i);
            lines.Add(left + new string(' ', Math.Max(1, 28 - Grid.Width(left))) + Entry(i + half));
        }
        lines.Add(Loc.T(Settings.Bindings.Count == 0 ? "UI.Records.ControlGuide.03" : "UI.Records.ControlGuide.04"));
        return string.Join('\n', lines);
    }
    void Help()
    {
        var prior = page; int selected = cursor;
        Open(Loc.T("UI.Records.Help.01"), [
            new(Loc.T("UI.Records.Help.02"), ControlGuide(), null, Aqua),
            new(Loc.T("UI.Records.Help.03"), Loc.T("UI.Records.Help.04")),
            new(Loc.T("UI.Records.Help.05"), Loc.T("UI.Records.Help.06") + SearchHint + Loc.T("UI.Records.Help.07")),
            new(Loc.T("UI.Records.Help.08"), Loc.T("UI.Records.Help.09")),
            new(Loc.T("UI.Records.Help.10"), Loc.T("UI.Records.Help.11")),
            new(Loc.T("UI.Records.Help.12"),Loc.T("UI.Records.Help.13", Loc.T("UI.Victory")),null,Gold),
            new(Loc.T("UI.Records.Help.14"),Loc.T("UI.Records.Help.15")),
            new(Loc.T("UI.Records.Help.16"),Loc.T("UI.Records.Help.17")),
            new(Loc.T("UI.Records.Help.18"),Loc.T("UI.Records.Help.19")),
            new(Loc.T("UI.Records.Help.20"),Loc.T("UI.Records.Help.21")),
            new(Loc.T("UI.Records.Help.22"), Loc.T("Rest.Help") + "\n\n" + Loc.T("UI.Records.Help.23")),
            new(Loc.T("UI.Records.Help.24"),
                Loc.T("UI.Records.Help.25") +
                Loc.T("UI.Records.Help.26") +
                Loc.T("UI.Records.Help.27") +
                Loc.T("UI.Records.Help.28") +
                Loc.T("UI.Records.Help.29") +
                Loc.T("UI.Records.Help.30", FacilityMark(Facility.Market).Glyph, FacilityMark(Facility.Temple).Glyph, FacilityMark(Facility.Church).Glyph, FacilityMark(Facility.Inn).Glyph) +
                Loc.T("UI.Records.Help.31") +
                Loc.T("UI.Records.Help.32") +
                Loc.T("UI.Records.Help.33", DisplayRules.Symbols[Kind.Weapon], DisplayRules.Symbols[Kind.Armor], DisplayRules.Symbols[Kind.Potion], DisplayRules.Symbols[Kind.Book], DisplayRules.Symbols[Kind.Wand], DisplayRules.Symbols[Kind.Scroll], DisplayRules.Symbols[Kind.Food], DisplayRules.Symbols[Kind.Torch], DisplayRules.Symbols[Kind.Material], DisplayRules.Symbols[Kind.Arrow]) +
                Loc.T("UI.Records.Help.34", DisplayRules.Symbols[Kind.Corpse], DisplayRules.Symbols[Kind.Ingredient], DisplayRules.Symbols[Kind.Resource], DisplayRules.Symbols[Kind.Seed], DisplayRules.Symbols[Kind.Tool], DisplayRules.Symbols[Kind.Container], DisplayRules.Symbols[Kind.Sign], DisplayRules.Symbols[Kind.Cage]) +
                Loc.T("Manual.Legend", DisplayRules.Symbols[Kind.Manual]) +
                Loc.T("Gold.Legend", DisplayRules.Symbols[Kind.Gold], DisplayRules.Symbols[Kind.Journal]) +
                Loc.T("UI.Records.Help.35") +
                Loc.T("UI.Records.Help.36")),
            new(Loc.T("UI.Records.Help.37"),Loc.T("UI.Records.Help.38")),
            new(Loc.T("UI.Records.Help.39"),Loc.T("UI.Records.Help.40")),
            new(Loc.T("UI.Records.Help.41"),Loc.T("UI.Records.Help.42")),
            new(Loc.T("UI.Records.Help.43"),Loc.T("UI.Records.Help.44")),
            new(Loc.T("UI.Records.Help.45"),Loc.T("UI.Records.Help.46")),
            new(Loc.T("UI.Records.Help.47"),Loc.T("UI.Records.Help.48", Inventory.Limit, Inventory.Kg(Sim.FreeLoad))),
            new(Loc.T("UI.Records.Help.49"),Loc.T("UI.Records.Help.50")),
            new(Loc.T("UI.Records.Help.51"),Loc.T("UI.Records.Help.52")),
            new(Loc.T("UI.Records.Help.53"),Loc.T("UI.Records.Help.54")),
            new(Loc.T("UI.Records.Help.55"),Loc.T("UI.Records.Help.56")),
            new(Loc.T("UI.Records.Help.57"),Loc.T("UI.Records.Help.58")),
            new(Loc.T("UI.Records.Help.59"),Loc.T("UI.Records.Help.60")),
            new(Loc.T("UI.Records.Help.61"),Loc.T("UI.Records.Help.62")),
            new(Loc.T("UI.Records.Help.63"),Loc.T("UI.Records.Help.64")),
            new(Loc.T("Faith.Action"), Loc.T("Faith.Help") + "\n" + Loc.T("Faith.Warning", Faiths.WrathDuration)),
            new(Loc.T("UI.Records.Help.65"),Loc.T("UI.Records.Help.66")),
            new(Loc.T("UI.Records.Help.67"),Loc.T("UI.Records.Help.68")),
            new(Loc.T("UI.Records.Help.69"),Loc.T("UI.Records.Help.70")),
            new(Loc.T("UI.Records.Help.71"),Loc.T("UI.Records.Help.72")),
            new(Loc.T("UI.Records.Help.73"), Loc.T("UI.Records.Help.74")),
            new(Loc.T("UI.Records.Help.75"), Loc.T("UI.Records.Help.76")),
            new(Loc.T("UI.Records.Help.77"), Loc.T("UI.Records.Help.78")),
            new(Loc.T("UI.Records.Help.79"), Loc.T("UI.Records.Help.80")),
            new(Loc.T("UI.Records.Help.81"), Loc.T("UI.Records.Help.82")),
            new(Loc.T("UI.Records.Help.83"), Loc.T("UI.Records.Help.84")),
            new(Loc.T("UI.Records.Help.85"), Loc.T("UI.Records.Help.86")),
            new(Loc.T("UI.Records.Help.87"), Loc.T("UI.Records.Help.88")),
            new(Loc.T("UI.Records.Help.89"), Loc.T("UI.Records.Help.90")),
            new(Loc.T("UI.Records.Help.91"), Loc.T("UI.Records.Help.92")),
            new(Loc.T("UI.Records.Help.93"), Loc.T("UI.Records.Help.94")),
            new(Loc.T("UI.Records.Help.95"), Loc.T("UI.Records.Help.96")),
            new(Loc.T("UI.Records.Help.97"), Loc.T("UI.Records.Help.98")),
            new(Loc.T("UI.Records.Help.99"), Loc.T("UI.Records.Help.100")),
            new(Loc.T("UI.Records.Help.101"), Loc.T("UI.Records.Help.102")),
            new(Loc.T("UI.Records.Help.103"), Loc.T("UI.Records.Help.104")),
            new(Loc.T("UI.Records.Help.105"), Loc.T("UI.Records.Help.106")),
            new(Loc.T("UI.Records.Help.107"), Loc.T("UI.Records.Help.108")),
            new(Loc.T("UI.Records.Help.109"), Loc.T("UI.Records.Help.110", Stability.Radius)),
            new(Loc.T("UI.Records.Help.111"), Loc.T("UI.Records.Help.112")),
            new(Loc.T("UI.Records.Help.113"), Loc.T("UI.Records.Help.114")),
            new(Loc.T("Guide.Legacy"), Loc.T("Guide.Legacy.Text")),
            new(Loc.T("Guide.Design"), Loc.T("Guide.Design.Text"))
        ], () => { page = prior; cursor = selected; });
    }
}

