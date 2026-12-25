using static Resanagia.Ink;

namespace Resanagia;

internal sealed partial class Adventure
{
    void FamilyActions(Actor a, List<Row> menu)
    {
        if (a.Hostile || a.Detained || a.Role is not (Role.Merchant or Role.Recruit or Role.Resident or Role.Guard)) return;
        if (Family.Candidate(g, P, a))
        {
            bool willing = a.Affinity >= Family.Marriage;
            menu.Add(new(Loc.T("UI.Family.FamilyActions.01"), Loc.T("UI.Family.FamilyActions.02", a.Affinity, Family.Marriage) +
                (willing ? Loc.T("UI.Family.FamilyActions.03") :
                Loc.T("UI.Family.FamilyActions.04")),
                willing ? () => Confirm(Loc.T("UI.Family.FamilyActions.05", a.Name), Loc.T("UI.Family.FamilyActions.06"),
                    () => Act(() => Family.Marry(g, a)), () => Meet(a)) : null, willing ? Gold : Dim));
        }
        if (P.SpouseId == a.Id)
        {
            string command = a.Companion ? Loc.T("UI.Family.FamilyActions.07") : Loc.T("UI.Family.FamilyActions.08");
            string detail = a.Companion ? Loc.T("UI.Family.FamilyActions.09") :
                Loc.T("UI.Family.FamilyActions.10") +
                (a.Shop != null ? Loc.T("UI.Family.FamilyActions.11") : "");
            menu.Add(new(command, detail, () => Confirm(command, detail,
                () => Act(() => Family.TravelTogether(g, a)), () => Meet(a)), Gold));
        }
        menu.Add(new(Loc.T("UI.Family.FamilyActions.12"), Personality.Summary(a) + Family.Profile(a, g) +
            Loc.T("UI.Family.FamilyActions.13"), () => Relations(a, () => Meet(a)), Aqua));
    }

    void RestOptions(bool inn)
    {
        if (Here.Aquatic || Family.Partner(g) is not { } spouse) { Rest(inn); return; }
        var mother = P.Sex == Sex.Female ? P : spouse;
        string cost = inn ? Loc.T("UI.Family.RestOptions.01") : Loc.T("UI.Family.RestOptions.02");
        Open(inn ? Loc.T("UI.Family.RestOptions.03") : Loc.T("UI.Family.RestOptions.04"), [
            new(Loc.T("UI.Family.RestOptions.05"), Loc.T("UI.Family.RestOptions.06") + cost, () => Rest(inn)),
            new(Loc.T("UI.Family.RestOptions.07"), Loc.T("UI.Family.RestOptions.08", spouse.Name) +
                Loc.T("UI.Family.RestOptions.09", mother.Name, Family.Stages(mother).Gestation) + cost,
                () => Act(() =>
                {
                    if (inn && P.Gold < 5) { g.Log(Loc.T("Log.Family.RestOptions.01")); return false; }
                    if (!Family.Together(g, spouse)) return false;
                    if (inn) { P.Gold -= 5; P.Hunger = 100; }
                    Sim.Sleep(g, 8, inn);
                    return true;
                }, false), Gold)
        ]);
    }

    void FamilyBook() => Relations(P, Party);

    void Relations(Actor subject, Action cancel)
    {
        List<Row> entries = [new(subject.DisplayName(g), Profile(subject), null, Gold)];
        HashSet<int> shown = [subject.Id];
        void Relative(int id, string name, string label, int color = Aqua)
        {
            if (id <= 0 || !shown.Add(id)) return;
            Actor? other = Family.Member(g, id);
            if (other != null && Perception.Hidden(g, other)) { entries.Add(new(Loc.T("UI.Family.Relative.01"), Profile(other), null, Dim)); return; }
            bool alive = other?.Alive == true;
            string relation = subject.Bonds?.TryGetValue(id, out int score) == true ? Loc.T("UI.Family.Relative.02", score) : "";
            string caption = $"{label}    {name}{relation}";
            string detail = alive ? $"\n\n{Whereabouts(other!)}" : Loc.T("UI.Family.Relative.03");
            string comparison = "";
            if (subject != P && other != null && other != P && subject.Traits.Count > 0 && other.Traits.Count > 0)
            {
                int fit = Personality.Compatibility(subject, other);
                bool feud = subject.Bonds?.GetValueOrDefault(id) <= Personality.FeudThreshold;
                string impression = feud ? Loc.T("UI.Family.Relative.04") : fit >= 65 ? Loc.T("UI.Family.Relative.05") : fit <= 35 ? Loc.T("UI.Family.Relative.06") : Loc.T("UI.Family.Relative.07");
                if (relation == "") relation = Loc.T("UI.Family.Relative.08");
                comparison = Loc.T("UI.Family.Relative.09", subject.DisplayName(g), fit, impression, relation);
                caption = Loc.T("UI.Family.Relative.10", Column(feud ? Loc.T("UI.Family.Relative.04") : label, 8), Column(Grid.Cut(name, 26), 30), fit);
            }
            entries.Add(new(caption, other == null ? name + detail : comparison + Profile(other) + detail,
                alive ? () => Atlas(other!.X, other.Y, name) : null, alive ? color : Dim));
        }
        if (subject.Parents is { } line)
        {
            Relative(line.Mother, line.MotherName, Loc.T("UI.Family.Relations.01"));
            Relative(line.Father, line.FatherName, Loc.T("UI.Family.Relations.02"));
        }
        Relative(subject.SpouseId, subject.SpouseName, Loc.T("UI.Family.Relations.03"));
        foreach (Actor child in g.Actors.Append(P).Where(a => Family.SonOrDaughter(subject, a)))
            Relative(child.Id, child.Name, Loc.T("UI.Family.Relations.04"));
        if (subject.Bonds != null)
            foreach (var bond in subject.Bonds.OrderByDescending(pair => pair.Value))
                if (Family.Member(g, bond.Key) is { } friend)
                    Relative(friend.Id, friend.Name, Loc.T("UI.Family.Relations.05"), Paper);
        if (subject != P)
            foreach (var other in g.Actors.Where(a => a.Alive && !a.Hostile && !a.Detained &&
                (subject.Companion && a.Companion || subject.SiteId != 0 && a.SiteId == subject.SiteId) &&
                a.Role is Role.Resident or Role.Guard or Role.Merchant or Role.Recruit))
                Relative(other.Id, other.Name, subject.Companion ? Loc.T("UI.Family.Relations.06") : Loc.T("UI.Family.Relations.07"), Paper);
        string heading = subject == P ? Loc.T("UI.Family.Relations.08") : Loc.T("UI.Family.Relations.09");
        Open($"{heading}    /    {subject.DisplayName(g)}", entries, cancel, 0, Loc.T("UI.Family.Relations.10"));
    }

    static string Inheritance(Actor child)
    {
        var equipment = Society.Equipped(child).Select(i => $"{Gear.SlotLabel(child, i)}   {i.Label}");
        var list = new List<string>();
        void Add(IEnumerable<Item> items, string indent)
        {
            foreach (var (item, count) in Inventory.Stacks(items))
            {
                list.Add(indent + item.Label + (count > 1 ? $" ×{count}" : ""));
                if (item.Contents.Count > 0) Add(item.Contents, indent + "    ");
            }
        }
        Add(child.Bag, "");
        var active = SkillDefinitions.All.Where(s => s.Practiced(child) || s.Level(child) > 1);
        var practice = active.Where(s => s.Kind == SkillKind.Weapon).Select(s => $"{s.Name}  Lv {s.Level(child)}");
        var talents = active.Where(s => s.Kind != SkillKind.Weapon &&
                (s.Kind != SkillKind.Spell || child.Skills.Contains(s.Id) || s.Practiced(child)))
            .Select(s => $"{s.Name}  Lv {s.Level(child)}");
        return Loc.T("UI.Family.Inheritance.01") + string.Join("、", practice.DefaultIfEmpty(Loc.T("UI.Family.Inheritance.02"))) +
            Loc.T("UI.Family.Inheritance.03") + string.Join("、", talents.DefaultIfEmpty(Loc.T("UI.Family.Inheritance.02"))) +
            Loc.T("UI.Family.Inheritance.04") + string.Join("\n", equipment.DefaultIfEmpty(Loc.T("UI.Family.Inheritance.05"))) +
            Loc.T("UI.Family.Inheritance.06") + string.Join("\n", list.DefaultIfEmpty(Loc.T("UI.Family.Inheritance.05")));
    }

    void SelectHeir()
    {
        var children = g.Actors.Where(a => a.Alive && Family.SonOrDaughter(P, a)).ToArray();
        if (children.Length == 0) { Registration(true); return; }
        var rows = children.Select(child => new Row(Loc.T("UI.Family.SelectHeir.01", child.DisplayName(g), child.Age),
            Loc.T("UI.Family.SelectHeir.02") +
            $"{Whereabouts(child)}    {child.Gold} G\n\n" + Profile(child) + Inheritance(child),
            () => Inherit(child), Gold)).ToList();
        rows.Add(new(Loc.T("UI.Family.SelectHeir.03"), Loc.T("UI.Family.SelectHeir.04"),
            () => Registration(true), Paper));
        Open(Loc.T(g.Retired ? "Retire.SelectHeir" : "UI.Family.SelectHeir.05", g.Generation, P.Name, g.Year),
            rows, ToTitle, 0, Loc.T("UI.Family.SelectHeir.06"));
    }

    void Inherit(Actor heir)
    {
        if (!g.AwaitingHeir || !heir.Alive || !Family.SonOrDaughter(P, heir) || !g.Actors.Remove(heir)) return;
        string parent = P.Name;
        // Promote the living actor by identity. No starting kit or duplicate inventory.
        Family.ChangeTraveler(g, heir);
        g.ChartSurroundings();
        heir.Role = Role.Player;
        heir.ReceiveGold(g, heir.NpcGold);
        heir.NpcGold = 0;
        heir.Glyph = '@'; heir.Color = Sun;
        heir.SiteId = 0; heir.Facility = Facility.None;
        heir.Companion = heir.Hostile = false;
        heir.Sleep = 0;
        heir.Rest = Actor.MaxRest;
        foreach (var a in g.Actors)
            if (a.Bonds?.TryGetValue(heir.Id, out int score) == true) a.Affinity = score;
        g.AwaitingHeir = false;
        g.PendingTime = 0;
        succession = false;
        ModHooks.HeroStarted(g);
        BaseKnowledge.Observe(g);
        if (ModHooks.Active) ModHooks.Journey(g, null);
        page = Page.Play;
        active = true;
        string text = Loc.T("UI.Family.Inherit.01", parent, heir.Name, g.Generation);
        g.History.Add(new(g.Year, text));
        g.Log(text);
        SaveAtExit();
    }
}
