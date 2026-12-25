using static Resanagia.Ink;

namespace Resanagia;

internal sealed partial class Adventure
{
    static string Workshops(IEnumerable<Facility> shops) => string.Join(Loc.T("UI.Crafting.Workshops.01"), shops.Select(x => Facilities[(int)x]));

    string Workbench(WorkshopPart bench) =>
        Loc.T("UI.Crafting.Workbench.03", bench.Name, (Smithing.Available(g, bench) ? Loc.T("UI.Crafting.Workbench.01") : Loc.T("UI.Crafting.Workbench.02")), Workshops(bench.Shops!));

    void CraftMenu()
    {
        string level(Talent t) => $"Lv {Talents.Level(P, t),2}";
        string gathering = Loc.T("UI.Crafting.CraftMenu.01");
        string forge = Loc.T("UI.Crafting.CraftMenu.02") + gathering;
        string bind = Loc.T("UI.Crafting.CraftMenu.03");
        var benches = Workshop.Benches.Values.Where(b => Smithing.Available(g, b)).Select(b => b.Name).ToArray();
        Open(Loc.T("UI.Crafting.CraftMenu.04") + (benches.Length == 0 ? Loc.T("UI.Crafting.CraftMenu.05") : string.Join(Loc.T("UI.Crafting.CraftMenu.06"), benches)), [
            new(Loc.T("UI.Crafting.CraftMenu.07", level(Talent.料理)), Loc.T("UI.Crafting.CraftMenu.08"), CookingMenu, Sun),
            new(Loc.T("UI.Crafting.CraftMenu.09", level(Talent.農業)), Loc.T("UI.Crafting.CraftMenu.10"), FarmingMenu, Moss),
            new(Loc.T("UI.Crafting.CraftMenu.11"), Loc.T("UI.Crafting.CraftMenu.12"), GatherLiquids, Aqua),
            new(Loc.T("UI.Crafting.CraftMenu.13"), Loc.T("UI.Crafting.CraftMenu.14"), () => Herbarium(), Moss),
            new(Loc.T("UI.Crafting.CraftMenu.15", level(Talent.武器鍛冶)), forge, () => Patterns(Kind.Weapon), Gold),
            new(Loc.T("UI.Crafting.CraftMenu.16", level(Talent.防具鍛冶)), forge, () => Patterns(Kind.Armor), Gold),
            new(Loc.T("UI.Crafting.CraftMenu.17", level(Talent.製薬)), Loc.T("UI.Crafting.CraftMenu.18") + gathering, () => Plans(Kind.Potion), Moss),
            new(Loc.T("UI.Crafting.CraftMenu.19", level(Talent.道具製作)), Loc.T("UI.Crafting.CraftMenu.20") + gathering, () => Plans(Kind.Tool), Moss),
            new(Loc.T("UI.Crafting.CraftMenu.21", level(Talent.製本)), bind + Loc.T("UI.Crafting.CraftMenu.22") + gathering, () => Plans(Kind.Book), Aqua),
            new(Loc.T("UI.Crafting.CraftMenu.23", level(Talent.製本)), bind + Loc.T("UI.Crafting.CraftMenu.24") + gathering, () => Plans(Kind.Scroll), Aqua),
            new(Loc.T("UI.Crafting.CraftMenu.25"), Loc.T("UI.Crafting.CraftMenu.26"), StartDig, Gold),
            new(Loc.T("UI.Crafting.CraftMenu.27"), Loc.T("UI.Crafting.CraftMenu.28"), MiningMenu, Gold),
            new(Loc.T("UI.Crafting.CraftMenu.29"), Loc.T("UI.Crafting.CraftMenu.30"), ConstructionMenu, Gold),
            new(Loc.T("UI.Crafting.CraftMenu.31"), Loc.T("UI.Crafting.CraftMenu.32"), SalvageMenu),
            new(Loc.T("UI.Crafting.CraftMenu.33"), Loc.T("UI.Crafting.CraftMenu.34"), StationMenu)
        ]);
    }

    void StationMenu() => Open(Loc.T("UI.Crafting.StationMenu.01"), Workshop.Benches.Values.Select(bench =>
    {
        var owned = P.Bag.Find(i => i.BaseId == bench.BaseId && !Markets.Unpaid(i) && i.Durability > 0);
        var active = Smithing.Available(g, bench);
        string use = owned != null ? Loc.T("UI.Crafting.StationMenu.02") : active ? Loc.T("UI.Crafting.StationMenu.03") : Loc.T("UI.Crafting.StationMenu.04");
        return new Row(Column(bench.Name, 18) + use, Workbench(bench) + Loc.T("UI.Crafting.StationMenu.05", Facilities[(int)bench.Shops![0]]) +
            Loc.T("UI.Crafting.StationMenu.06"),
            owned == null ? null : () => Act(() => Workstations.Place(g, owned, P.X, P.Y)), active ? Moss : owned != null ? Gold : Dim);
    }), CraftMenu);

    void SmithingLesson(Actor a, List<Row> menu)
    {
        if (!Smithing.Teacher(g, a)) return;
        if (a.Facility == Facility.Smith)
        {
            foreach (var kind in new[] { Kind.Weapon, Kind.Armor })
            {
                string label = kind == Kind.Weapon ? Loc.T("UI.Crafting.SmithingLesson.01") : Loc.T("UI.Crafting.SmithingLesson.02");
                var lessons = Smithing.Patterns(g, kind).Where(i => !P.Blueprints.Contains(i.BaseId)).ToList();
                if (lessons.Count == 0) continue;
                menu.Add(new(Loc.T("UI.Crafting.SmithingLesson.03", label, lessons.Count), Loc.T("UI.Crafting.SmithingLesson.04"), () =>
                    Open(a.Name + "    /    " + label + Loc.T("UI.Crafting.SmithingLesson.05"), lessons.Select(i =>
                        new Row(ItemDefinitions.All[i.BaseId].Name, PatternNotes(i),
                            () => Act(() => Smithing.Learn(g, a, i.BaseId)), Gold)), () => Meet(a)), Gold));
            }
        }
        foreach (var skill in new[] { Talent.製薬, Talent.道具製作, Talent.製本 })
        {
            var choices = Discipline.Plans(g).Where(r => r.Skill == skill && Smithing.Teaches(a, r) &&
                !Smithing.Knows(P, r)).DistinctBy(r => r.Lesson).OrderByDescending(HasHerb).ToArray();
            if (choices.Length == 0) continue;
            string hint = skill == Talent.製本 ? Loc.T("UI.Crafting.SmithingLesson.06") :
                Loc.T("UI.Crafting.SmithingLesson.07");
            menu.Add(new(Loc.T("UI.Crafting.SmithingLesson.08", skill, choices.Length), hint, () =>
                Open(a.Name + "    /    " + skill, choices.Select(r =>
                    new Row(r.Binding ? r.Spell + Loc.T("UI.Crafting.SmithingLesson.09") : r.Name, hint + "\n\n" + PlanNotes(r),
                        () => Act(() => Smithing.Learn(g, a, r.Id)), Aqua)), () => Meet(a)), Aqua));
        }
    }

    string PatternNotes(Item pattern)
    {
        var def = ItemDefinitions.All[pattern.BaseId];
        string stations = string.Join(Loc.T("UI.Crafting.PatternNotes.01"), def.Materials.Select(m => Workshop.Benches[Workshop.Parts[m.Id].Bench].Name).Distinct());
        return Loc.T("UI.Crafting.PatternNotes.02", pattern.Year, pattern.Label, pattern.Recipe) +
            Loc.T("UI.Crafting.PatternNotes.03", def.Effect, def.Power, Smithing.Units(def), stations) +
            (P.Blueprints.Contains(def.Id) ? Loc.T("UI.Crafting.PatternNotes.04") : Loc.T("UI.Crafting.PatternNotes.05"));
    }

    void Patterns(Kind kind)
    {
        string title = kind == Kind.Weapon ? Loc.T("UI.Crafting.Patterns.01") : Loc.T("UI.Crafting.Patterns.02");
        Open(title + Loc.T("UI.Crafting.Patterns.03"), Smithing.Patterns(g, kind).OrderByDescending(i => P.Blueprints.Contains(i.BaseId)).Select(i =>
        {
            bool known = P.Blueprints.Contains(i.BaseId);
            return new Row(Column(ItemDefinitions.All[i.BaseId].Name, 24) + (known ? Loc.T("UI.Crafting.Patterns.04") : Loc.T("UI.Crafting.Patterns.05")),
                PatternNotes(i), () => ForgeMenu(i), known ? Gold : Dim);
        }), CraftMenu);
    }

    void ForgeMenu(Item pattern, int selected = 0)
    {
        var def = ItemDefinitions.All[pattern.BaseId];
        var skill = pattern.Kind == Kind.Weapon ? Talent.武器鍛冶 : Talent.防具鍛冶;
        int level = Talents.Level(P, skill);
        int need = Smithing.Units(def);
        bool known = P.Blueprints.Contains(def.Id);
        var entries = def.Materials.Select(mat =>
        {
            var part = Workshop.Parts[mat.Id];
            var bench = Workshop.Benches[part.Bench];
            int count = Smithing.Supply(P, part).Count();
            bool enough = count >= need;
            bool ready = known && enough && Smithing.Available(g, bench);
            string info = Workbench(bench) + Loc.T("UI.Crafting.ForgeMenu.01", part.Name, count, need) +
                Loc.T("UI.Crafting.ForgeMenu.02", def.Effect, def.Power, Signed(def.Modifier(mat)), mat.Properties) +
                ForgeEffect(level) + Loc.T("UI.Crafting.ForgeMenu.03", pattern.Year, pattern.Label) +
                (!known ? Loc.T("UI.Crafting.ForgeMenu.04") : !enough ? Loc.T("UI.Crafting.ForgeMenu.05") :
                    ready ? Loc.T("UI.Crafting.ForgeMenu.06") : Loc.T("UI.Crafting.ForgeMenu.07"));
            return (Count: count, Ready: ready, Text: info, Mat: mat);
        }).OrderByDescending(e => e.Count).ThenByDescending(e => e.Ready);
        Open(Loc.T("UI.Crafting.ForgeMenu.08", skill, level, def.Name), entries.Select((e, n) =>
            new Row(Column(def.FullName(e.Mat, 0), 30) + $"{e.Count,2} / {need}", e.Text,
                !e.Ready ? null : () => Confirm(Loc.T("UI.Crafting.ForgeMenu.09") + def.FullName(e.Mat, 0), e.Text,
                    () => Act(() => Smithing.Forge(g, pattern, e.Mat)), () => ForgeMenu(pattern, n)),
                e.Ready ? Gold : e.Count > 0 ? Paper : Dim)), () => Patterns(pattern.Kind));
    }

    bool HasHerb(CraftPlan plan) => plan.Research is { Spell: false } &&
        Smithing.Supply(P, plan.Costs[0].Part).Any();

    string PlanNotes(CraftPlan r)
    {
        string costs = string.Join("\n", r.Costs.Select(c =>
            Column(c.Label, 19) + $"{c.Supply(P).Count(),2} / {c.Amount}    " +
            string.Join("/", c.Choices.Select(SupplyPlace).Distinct())));
        if (r.RequiredLevel > 1) costs += "\n" + Loc.T("Extension.NeedSkill", r.Skill, r.RequiredLevel);
        var result = Smithing.Product(P, r, g.Year);
        string effect = result.Kind == Kind.Container ? Loc.T("UI.Crafting.PlanNotes.01", result.Power) + (result.Waterproof ? Loc.T("UI.Crafting.PlanNotes.02") : "") :
            Society.Describe(result);
        string source = P.Blueprints.Contains(r.Lesson) ? Loc.T("UI.Crafting.PlanNotes.03") :
            r.Spell.Length == 0 ? Loc.T("UI.Crafting.PlanNotes.04", Workshops(r.Teachers)) :
            KnowsSpell(r.Spell) ? Loc.T("UI.Crafting.PlanNotes.05", r.Spell) : Loc.T("UI.Crafting.PlanNotes.07", (r.Binding ? Loc.T("UI.Crafting.PlanNotes.06") : Workshops(r.Teachers)), r.Spell);
        if (r.Research is { } f) source = Loc.T("UI.Crafting.PlanNotes.08", f.Year, g.Site(f.SiteId)?.Name) + source;
        return Loc.T("UI.Crafting.PlanNotes.09", source, Workbench(r.Bench), costs, result.Level, effect);
    }

    void Plans(Kind kind, int selected = 0)
    {
        bool Include(CraftPlan p) => kind == Kind.Tool ? p.Skill == Talent.道具製作 : p.Kind == kind;
        var choices = Discipline.Plans(g, kind == Kind.Tool ? null : kind).Where(Include)
            .OrderByDescending(p => Smithing.Knows(P, p)).ThenByDescending(HasHerb).ToArray();
        string label = kind == Kind.Tool ? Loc.T("UI.Crafting.Plans.01") : kind == Kind.Book ? Loc.T("UI.Crafting.Plans.02") : kind == Kind.Scroll ? Loc.T("UI.Crafting.Plans.03") : Loc.T("UI.Crafting.Plans.04");
        Open(label + Loc.T("UI.Crafting.Plans.05"), choices.Select((plan, index) =>
        {
            bool known = Smithing.Knows(P, plan);
            bool station = Smithing.Available(g, plan.Bench);
            bool supplies = plan.Costs.All(c => c.Supply(P).Count() >= c.Amount);
            bool skilled = Talents.Level(P, plan.Skill) >= plan.RequiredLevel;
            bool ready = known && station && supplies && skilled;
            string tag = !known ? Loc.T("UI.Crafting.Plans.06") : !skilled ? $"Lv {plan.RequiredLevel}" : !station ? Loc.T("UI.Crafting.Plans.07") : !supplies ? Loc.T("UI.Crafting.Plans.08") : Loc.T("UI.Crafting.Plans.09");
            string text = PlanNotes(plan);
            return new Row(Column(plan.Name + (plan.Count > 1 ? $" × {plan.Count}" : ""), 34) + tag, text, !ready ? null :
                () => Confirm(plan.Name + Loc.T("UI.Crafting.Plans.10"), text, () => Act(() => Smithing.Craft(g, plan.Id)), () => Plans(kind, index)),
                ready ? Moss : known ? Paper : Dim);
        }), CraftMenu, selected);
    }

    void SalvageMenu()
    {
        var items = P.Bag.Where(Smithing.Salvageable);
        Open(Loc.T("UI.Crafting.SalvageMenu.01"), items.Select(i =>
        {
            var part = Workshop.Parts[i.MaterialId];
            var bench = Workshop.Benches[part.Bench];
            string text = Workbench(bench) + Loc.T("UI.Crafting.SalvageMenu.02", part.Name, Smithing.Yield(i)) + ItemText(i);
            return new Row(i.Label, text, Smithing.Available(g, bench) ?
                () => Confirm(Loc.T("UI.Crafting.SalvageMenu.03") + i.Label, text, () => Act(() => Smithing.Salvage(g, i)), SalvageMenu) : null, Hue(i));
        }), CraftMenu);
    }
}
