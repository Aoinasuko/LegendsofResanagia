
using static Resanagia.Ink;

namespace Resanagia;

internal sealed partial class Adventure
{
    // Only stable action IDs are saved. Targets and availability are resolved on each visit.
    sealed record Choice(string Id, int Group, string Name, string Key, string Info, Action Run,
        string Reason = "", string SearchTerms = "");
    static readonly string[] Groups = [Loc.T("UI.Actions.Groups.All"), Loc.T("UI.Actions.Groups.Explore"), Loc.T("UI.Actions.Groups.Items"), Loc.T("UI.Actions.Groups.Society"), Loc.T("UI.Actions.Groups.Craft"), Loc.T("UI.Actions.Groups.Records"), Loc.T("UI.Actions.Groups.Favorites")];
    const int ActionRows = 20;
    bool allActions;
    int actionGroup;
    string actionQuery = "";
    List<Choice> choicesHere = [];
    List<Choice> shownActions = [];
    string Shortcut(Keys key) => Shortcuts.Label(Settings.Bindings.GetValueOrDefault(key, key));

    void ActionMenu(bool all)
    {
        page = Page.Actions;
        allActions = all;
        actionGroup = 0;
        actionQuery = "";
        allChoices = AllChoices();
        nearbyChoices = NearbyChoices();
        choicesHere = all ? allChoices : nearbyChoices;
        actionVisits.Clear();
        detailPage = 0;
        FilterActions();
    }

    // Keep action vocabulary searchable without repeating the command as a tutorial.
    string ActionFacts(Keys command) => command switch
    {
        Keys.PageUp => Game.LevelName(P.Z + 1),
        Keys.PageDown => Game.LevelName(P.Z - 1),
        Keys.Space => Loc.T("UI.Actions.AllChoices.09"),
        Keys.S => Loc.T("UI.Actions.SearchRange", Traps.Radius),
        Keys.C => Loc.T("UI.Actions.AllChoices.10"),
        Keys.U => P.Z != 0 ? Game.LevelName(0) : Loc.T("UI.Actions.Marker", g.MarkName, WalkLimit),
        Keys.E => Loc.T("UI.Actions.Hunger", P.Hunger),
        Keys.Shift | Keys.R => Loc.T("Rest.Gauge", P.RestPercent),
        Keys.F or (Keys.Shift | Keys.O) => Arrows.Ready(P) is { } arrows ? arrows.Label + ItemSuffix(arrows) : "",
        Keys.Shift | Keys.Q => Loc.T("UI.Actions.Retire"),
        _ => ""
    };

    List<Choice> NearbyChoices()
    {
        List<Choice> list = [];
        void Add(string name, Keys key, string info, Action run, int x, int y)
        {
            string place = x == P.X && y == P.Y ? Loc.T("UI.Actions.Add.01") : Bearing(x, y);
            list.Add(new("", 0, place + "  " + name, Shortcut(key), info, run));
        }
        void HereAction(string name, Keys command) =>
            Add(name, command, ActionFacts(command), () => ExecuteField(command), P.X, P.Y);

        foreach (var a in Visible(1))
        {
            bool pay = P.Bag.Any(i => i.ShopId == a.Id);
            string intent = pay ? Loc.T("UI.Actions.NearbyChoices.01") : a.Hostile ? Loc.T("UI.Actions.NearbyChoices.02") : Loc.T("UI.Actions.NearbyChoices.03");
            Add(a.DisplayName(g) + intent, Keys.T, (pay ? Loc.T("UI.Actions.NearbyChoices.04") + Society.Total(g, a) + "\n" : "") + Profile(a),
                () => Meet(a), a.X, a.Y);
        }
        if (Here.Up || Here.Aquatic && P.Z < 0)
            HereAction(Loc.T(Here.Aquatic ? "UI.Actions.NearbyChoices.05" :
                Here.Rope?.Connects(P.Z + 1) == true ? "UI.Rope.Ascend" : "UI.Actions.NearbyChoices.06"),
                Keys.PageUp);
        if (Here.Down || Here.Aquatic && Here.Depth + P.Z > 0)
            HereAction(Loc.T(Here.Aquatic ? "UI.Actions.NearbyChoices.08" :
                Here.Rope?.Connects(P.Z - 1) == true ? "UI.Rope.Descend" : "UI.Actions.NearbyChoices.09"),
                Keys.PageDown);
        if (Here.ShelfId != 0 && g.Ground.Any(AtFeet))
            Add(Loc.T("UI.Actions.NearbyChoices.11"), Keys.G, Loc.T("UI.Actions.NearbyChoices.12"),
                () => GroundAt(P.X, P.Y, () => ActionMenu(false)), P.X, P.Y);
        foreach (var item in g.Ground.Where(AtFeet))
        {
            string name = Markets.Unpaid(item) ? Loc.T("UI.Actions.NearbyChoices.13") : item.Kind == Kind.Sign ? Loc.T("UI.Actions.NearbyChoices.14") : item.Kind == Kind.Container ? Loc.T("UI.Actions.NearbyChoices.15") : Loc.T("UI.Actions.NearbyChoices.16");
            Add(name + "  " + item.Label + ItemSuffix(item), Keys.G, ItemText(item), () => GroundItem(item, () => ActionMenu(false)), P.X, P.Y);
        }
        if (Errands.Nearby(g) is { } board)
            Add(Loc.T("UI.Actions.NearbyChoices.17"), Keys.Shift | Keys.J, board.Name, ErrandMenu, board.BoardX, board.BoardY);
        if (g.Camps.Find(c => !c.Destroyed && P.Distance(c.X, c.Y, 0) <= 1) is { } camp)
            Add(camp.Name + Loc.T("UI.Actions.NearbyChoices.19"), Shortcuts.Civic, camp.Origin, () => CampMenu(), camp.X, camp.Y);
        if (Local is { IsTown: true } town)
        {
            string name = Here.Facility != Facility.None ? Facilities[(int)Here.Facility] : town.Name;
            HereAction(name + Loc.T("UI.Actions.NearbyChoices.20"), Shortcuts.Civic);
        }
        for (int y = P.Y - 1; y <= P.Y + 1; y++)
            for (int x = P.X - 1; x <= P.X + 1; x++)
            {
                if (!Sim.CanSee(g, x, y)) continue;
                var entries = new List<Row>();
                PlacedRows(entries, x, y);
                foreach (var row in entries)
                    if (row.Choose != null) Add(row.Name.Replace(Bearing(x, y), "").Trim(), Keys.B, row.Text, row.Choose, x, y);
                if (Farming.At(g, x, y, P.Z) is { } stand)
                {
                    var plant = PlantRow(stand, () => ActionMenu(false));
                    if (plant.Choose != null) Add(plant.Name.Replace(Bearing(x, y), "").Trim(), Keys.G, plant.Text, plant.Choose, x, y);
                }
                int tx = x, ty = y;
                foreach (var sign in g.Ground.Where(i => i.Kind == Kind.Sign && i.X == tx && i.Y == ty && i.Z == P.Z && !AtFeet(i)))
                    Add(Loc.T("UI.Actions.NearbyChoices.22"), Keys.X, sign.Inscription, () => { StartInspect(tx, ty); LookKey(Keys.Enter, false, sign); }, x, y);
            }
        if (Fishing.Select(P).Rod != null) HereAction(Loc.T("Action.Angle"), Keys.Shift | Keys.G);
        if (Visible().Any(a => a.Hostile)) HereAction(Loc.T("Action.Lock"), Keys.Shift | Keys.T);
        if (NearbyGoods() || GatheringRows(CloseMenu).Any())
            HereAction(Loc.T("UI.Shortcuts.Actions.03"), Keys.G);
        if (HasDoorOrTrap())
            HereAction(Loc.T("UI.Actions.NearbyChoices.25"), Keys.C);
        if (P.Z < 0 || g.Ground.Any(i => AtFeet(i) && i.Kind == Kind.Container))
            HereAction(Loc.T("UI.Actions.NearbyChoices.27"), Keys.S);
        HereAction(Loc.T("UI.Actions.NearbyChoices.28"), Keys.X);
        if (HasUsableItem()) HereAction(Loc.T("UI.Actions.NearbyChoices.30"), Keys.A);
        if (CarriedFood().Any() || CanForage()) HereAction(Loc.T("UI.Shortcuts.Actions.06"), Keys.E);
        if (HasDrink()) HereAction(Loc.T("UI.Shortcuts.Drink"), Keys.Q);
        if (P.Bag.Any(Readable)) HereAction(Loc.T("UI.UseItems.UseVerb.01"), Keys.R);
        if (P.Bag.Any(CanDrop)) HereAction(Loc.T("UI.Commands.ItemMenu.23"), Keys.D);
        if (P.Bag.Any(DipSource)) HereAction(Loc.T("Dip.Command"), Keys.Shift | Keys.B);
        AddActions(list, true);
        return list;
    }

    List<Choice> AllChoices()
    {
        List<Choice> result = [];
        bool inTown = Local is { IsTown: true } && P.Z == 0;
        foreach (var (name, cmd) in Shortcuts.Actions)
        {
            if (cmd == Keys.Tab) continue;
            var (group, terms) = cmd switch
            {
                Keys.Enter => (1, Loc.T("UI.Actions.AllChoices.01")),
                Keys.X => (1, Loc.T("UI.Actions.AllChoices.02")),
                Keys.V => (1, Loc.T("UI.Actions.AllChoices.03")),
                Keys.Shift | Keys.M => (1, Loc.T("UI.Actions.AllChoices.04")),
                Keys.U => (1, Loc.T("UI.Actions.AllChoices.05")),
                Keys.Y => (1, Loc.T("UI.Actions.AllChoices.06")),
                Keys.PageUp => (1, Loc.T("UI.Actions.AllChoices.07")),
                Keys.PageDown => (1, Loc.T("UI.Actions.AllChoices.08")),
                Keys.Space => (1, Loc.T("UI.Actions.AllChoices.09")),
                Keys.S => (1, SearchHint),
                Keys.C => (1, Loc.T("UI.Actions.AllChoices.10")),
                Keys.I => (2, Loc.T("UI.Actions.AllChoices.11")),
                Keys.A => (2, Loc.T("UI.Actions.AllChoices.12")),
                Keys.G => (2, Loc.T("Ground.Help")),
                Keys.W => (2, Loc.T("UI.Actions.AllChoices.14")),
                Keys.H => (2, Loc.T("UI.Actions.AllChoices.15")),
                Keys.N => (2, Loc.T("UI.Actions.AllChoices.16")),
                Keys.E => (2, Loc.T("UI.Actions.AllChoices.17")),
                Keys.Q => (2, Loc.T("UI.Actions.Drink")),
                Keys.R => (2, Loc.T("UI.Actions.Read")),
                Keys.Shift | Keys.R => (2, Loc.T("UI.Actions.AllChoices.18")),
                Keys.M => (2, Loc.T("UI.Actions.AllChoices.19")),
                Keys.F => (2, Loc.T("UI.Actions.AllChoices.20")),
                Keys.Shift | Keys.O => (2, Loc.T("UI.Actions.AllChoices.21")),
                Keys.T => (3, Loc.T("UI.Actions.AllChoices.22")),
                Keys.Shift | Keys.I => (3, Loc.T("Interaction.Help")),
                Keys.Shift | Keys.P => (3, Loc.T("UI.Actions.AllChoices.23")),
                Keys.P => (3, Loc.T("Faith.Hint")),
                Shortcuts.Civic => (3, Loc.T("UI.Actions.AllChoices.24")),
                Keys.Shift | Keys.J => (3, Loc.T("UI.Actions.AllChoices.25")),
                Keys.Shift | Keys.D => (4, Loc.T("UI.Actions.AllChoices.26")),
                Keys.Shift | Keys.B => (2, Loc.T("Dip.Help")),
                Keys.D => (2, Loc.T("Drop.Help")),
                Keys.Z => (2, Loc.T("Zap.Help")),
                Keys.B => (4, Loc.T("UI.Actions.AllChoices.27")),
                Keys.D1 => (4, Loc.T("UI.Actions.AllChoices.28")),
                Keys.Shift | Keys.G => (4, Loc.T("Action.Angle.Help")),
                Keys.Shift | Keys.T => (1, Loc.T("Action.Lock.Help")),
                Keys.Shift | Keys.F => (4, Loc.T("UI.Actions.AllChoices.30")),
                Keys.J => (5, Loc.T("UI.Actions.AllChoices.31")),
                Keys.Shift | Keys.H => (5, Loc.T("UI.Actions.AllChoices.32")),
                Keys.L => (5, Loc.T("UI.Actions.AllChoices.33")),
                Keys.Shift | Keys.Q => (5, Loc.T("UI.Actions.Retire")),
                Keys.Shift | Keys.S => (5, Loc.T("UI.Actions.AllChoices.34")),
                _ => throw new InvalidOperationException(name)
            };
            string why = cmd switch
            {
                Keys.C when !HasDoorOrTrap() => Loc.T("UI.Actions.AllChoices.35"),
                Keys.A when !HasUsableItem() => Loc.T("UI.Actions.AllChoices.36"),
                Keys.E when !CarriedFood().Any() && !CanForage() => Loc.T("UI.Eat.Empty"),
                Keys.Shift | Keys.B when !P.Bag.Any(DipSource) => Loc.T("Dip.Empty"),
                Keys.D when !P.Bag.Any(CanDrop) => Loc.T("Drop.Empty"),
                Keys.Z when !P.Bag.Any(ZapSource) => Loc.T("Zap.Empty"),
                Keys.Q when !HasDrink() => Loc.T("UI.Drink.Empty"),
                Keys.R when !P.Bag.Any(Readable) => Loc.T("UI.Read.Empty"),
                Keys.G when !NearbyGoods() && !GatheringRows(CloseMenu).Any() => Loc.T("UI.Actions.AllChoices.37"),
                Keys.U when g.MarkX < 0 && P.Z == 0 => Loc.T("UI.Actions.AllChoices.38"),
                Keys.PageUp when !Here.Up && !(Here.Aquatic && P.Z < 0) => Loc.T("UI.Actions.AllChoices.39"),
                Keys.PageDown when !Here.Down && !(Here.Aquatic && Here.Depth + P.Z > 0) => Loc.T("UI.Actions.AllChoices.40"),
                Keys.F when Gear.Range(P.Weapon) <= 1 => Loc.T("UI.Actions.AllChoices.41"),
                Keys.F or (Keys.Shift | Keys.O) when !Shafts().Any() => Loc.T("UI.Actions.AllChoices.42"),
                _ => ""
            };
            result.Add(new(cmd.ToString(), group, name, Shortcut(cmd), why == "" ? ActionFacts(cmd) : "",
                () => ExecuteField(cmd), why, terms));
        }
        void Extra(string id, int group, string name, string key, string terms, Action run, string why = "")
        {
            string facts = id switch
            {
                "theft" => Loc.T("Theft.Limit", Inventory.Kg(Society.TheftLimit(P))),
                "wait-turn" or "run" => terms,
                _ => ""
            };
            result.Add(new(id, group, name, key, facts, run, why, terms));
        }
        var work = Shortcut(Keys.Shift | Keys.F);
        Extra("theft", 3, Loc.T("Theft.Name"), Shortcut(Keys.M), Loc.T("Theft.Help"), () => TheftMenu(CloseMenu));
        Extra("wait-turn", 1, Loc.T("UI.Actions.AllChoices.45"), ".", Loc.T("UI.Actions.AllChoices.46"), () => ExecuteField(Keys.OemPeriod));
        Extra("run", 1, Loc.T("UI.Actions.AllChoices.47"), Loc.T("UI.Actions.AllChoices.48"), Loc.T("UI.Actions.AllChoices.49"), () => page = Page.RunDirection);
        Extra("guild", 3, Loc.T("UI.Actions.AllChoices.50"), Shortcut(Shortcuts.Civic), Loc.T("UI.Actions.AllChoices.51"), GuildMenu,
            !inTown ? Loc.T("UI.Actions.AllChoices.52") : Justice.Wanted(g, Local!.Id) ? Loc.T("UI.Actions.AllChoices.53") :
            !Guilds.Branches(g, Local).Any() ? Loc.T("UI.Actions.AllChoices.54") : "");
        Extra("custody", 3, Loc.T("UI.Actions.AllChoices.55"), Shortcut(Keys.Shift | Keys.P), Loc.T("UI.Actions.AllChoices.56"), PrisonMenu);
        Extra("cooking", 4, Loc.T("UI.Actions.AllChoices.57"), work, Loc.T("UI.Actions.AllChoices.58"), CookingMenu);
        Extra("garden", 4, Loc.T("UI.Actions.AllChoices.59"), work, Loc.T("UI.Actions.AllChoices.60"), FarmingMenu);
        Extra("liquid", 4, Loc.T("UI.Actions.AllChoices.61"), work, Loc.T("UI.Actions.AllChoices.62"), GatherLiquids);
        Extra("flora", 4, Loc.T("UI.Actions.AllChoices.63"), work, Loc.T("UI.Actions.AllChoices.64"), () => Herbarium());
        Extra("weapon", 4, Loc.T("UI.Actions.AllChoices.65"), work, Loc.T("UI.Actions.AllChoices.66"), () => Patterns(Kind.Weapon));
        Extra("armor", 4, Loc.T("UI.Actions.AllChoices.67"), work, Loc.T("UI.Actions.AllChoices.68"), () => Patterns(Kind.Armor));
        Extra("potion", 4, Loc.T("UI.Actions.AllChoices.69"), work, Loc.T("UI.Actions.AllChoices.70"), () => Plans(Kind.Potion));
        Extra("tools", 4, Loc.T("UI.Actions.AllChoices.71"), work, Loc.T("UI.Actions.AllChoices.72"), () => Plans(Kind.Tool));
        Extra("book", 4, Loc.T("UI.Actions.AllChoices.73"), work, Loc.T("UI.Actions.AllChoices.74"), () => Plans(Kind.Book));
        Extra("scroll", 4, Loc.T("UI.Actions.AllChoices.75"), work, Loc.T("UI.Actions.AllChoices.76"), () => Plans(Kind.Scroll));
        Extra("salvage", 4, Loc.T("UI.Actions.AllChoices.77"), work, Loc.T("UI.Actions.AllChoices.78"), SalvageMenu);
        Extra("station", 4, Loc.T("UI.Actions.AllChoices.79"), work, Loc.T("UI.Actions.AllChoices.80"), StationMenu);
        Extra("save-menu", 5, Loc.T("UI.Actions.AllChoices.81"), "Esc", Loc.T("UI.Actions.AllChoices.82"), Pause);
        Extra("guide", 5, Loc.T("UI.Actions.AllChoices.83"), "F1", Loc.T("UI.Actions.AllChoices.84"), Help);
        AddActions(result, false);
        return result;
    }
}
