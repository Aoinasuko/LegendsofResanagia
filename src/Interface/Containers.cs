using static Resanagia.Ink;
namespace Resanagia;

internal sealed partial class Adventure
{
    Row SharingRow(bool shared, Func<bool> toggle)
    {
        string text = Loc.T("UI.Containers.SharingRow.01") + Sharing.Status(shared);
        return new(shared ? Loc.T("UI.Containers.SharingRow.04") : Loc.T("UI.Containers.SharingRow.05"), text, () => Act(toggle), shared ? Gold : Aqua);
    }

    // A meal, a harvest and a bottle of sap can compete for the same plant.
    // Picking up an object must never automatically consume a field resource.
    IEnumerable<Row> GatheringRows(Action cancel, (int X, int Y)? square = null)
    {
        bool Matches(int x, int y) => (square == null || square == (x, y)) &&
            Society.CanReachGround(g, x, y, P.Z) && Sim.CanSee(g, x, y);
        for (int y = P.Y - 1; y <= P.Y + 1; y++)
        for (int x = P.X - 1; x <= P.X + 1; x++)
        {
            if (!Matches(x, y)) continue;
            if (Construction.At(g, x, y, P.Z) is { ShopOwnerId: 0, StationItem: not null } station)
                yield return RecoverStation(station);
            if (Farming.At(g, x, y, P.Z) is { } stand && stand.Mature(g))
                yield return PlantRow(stand, cancel);
        }
        foreach (var h in Cooking.Nearby(g))
            if (Matches(h.X, h.Y)) yield return GatherFoodRow(h);
        foreach (var spot in Discipline.Nearby(g))
        {
            if (!Matches(spot.X, spot.Y)) continue;
            yield return new(Loc.T("UI.Gather.Liquid", spot.Liquid.Name, Bearing(spot.X, spot.Y)),
                Flora.Amount(spot.Liquid.Effect, spot.Liquid.Power), () => Act(() => Discipline.Collect(g, spot)), Aqua);
        }
    }

    bool NearbyGoods() => g.Ground.Any(i => Society.CanReachGround(g, i.X, i.Y, i.Z));

    void GroundItems()
    {
        var cancel = ResumeItemMenu();
        ChooseSquare(Loc.T("UI.Shortcuts.Actions.03"), (x, y) => GroundAt(x, y, cancel), cancel);
    }

    void GroundAt(int x, int y, Action cancel)
    {
        if (!Society.CanReachGround(g, x, y, P.Z)) { CloseMenu(); g.Log(Loc.T("Local.None")); return; }
        var items = g.Ground.Where(i => i.X == x && i.Y == y && i.Z == P.Z);
        var gathering = GatheringRows(cancel, (x, y)).ToArray();
        var accepted = g.Errands.Where(q => q.State == ErrandState.Accepted && Errands.Valid(g, q)).ToArray();
        var groups = Inventory.Stacks(items).Select(s => (s.Item, s.Count,
            Requested: accepted.Any(q => Errands.Matches(q, s.Item)),
            Arrows: s.Item.Identified && s.Item.Kind == Kind.Arrow,
            Material: s.Item.Identified && s.Item.Kind is Kind.Resource or Kind.Material or Kind.Ingredient))
            .OrderBy(s => s.Requested ? 0 : s.Arrows ? 1 : s.Material ? 2 : 3).ToArray();
        // A chest or sign is one pickup target, even if it has other uses.
        if (groups.Length == 1 && gathering.Length == 0)
        {
            Act(() => Society.Pickup(g, groups[0].Item));
            return;
        }
        string[] tabs = [Loc.T("UI.Containers.GroundItems.01"), Loc.T("UI.Containers.GroundItems.02"), Loc.T("UI.Containers.GroundItems.03"), Loc.T("UI.Containers.GroundItems.04")];
        void Show(int filter, int selected = 0, bool initial = false)
        {
            List<Row> choices = [];
            foreach (var (item, count, requested, arrows, material) in groups)
            {
                if (filter == 1 && !requested || filter == 2 && !arrows || filter == 3 && !material) continue;
                int position = choices.Count;
                GroundActions(item, choices, count, requested, () => Show(filter, position));
            }
            if (filter == 0) choices.AddRange(gathering);
            string place = g.At(x, y, P.Z).ShelfId != 0 ? Loc.T("UI.Containers.Show.04", P.Gold) :
                gathering.Length > 0 ? Loc.T("UI.Shortcuts.Actions.03") : Loc.T("Ground.Items", Bearing(x, y));
            if (initial && choices.Count <= 1)
            {
                ResolveSquare(place, choices, cancel);
                return;
            }
            if (choices.Count == 0)
                choices.Add(new(Loc.T("UI.Containers.Show.01"), "", null, Dim, Placeholder: true));
            Open(place + "    /    " + tabs[filter], choices, cancel, selected, Loc.T("UI.Containers.Show.05"),
                () => Show(Cycle(filter + TabStep, tabs.Length)));
        }
        Show(0, initial: true);
    }

    void GroundItem(Item item, Action cancel, bool useOnly = false)
    {
        if (!Society.CanReachGround(g, item.X, item.Y, item.Z) || !g.Ground.Contains(item)) { notice = Loc.T("UI.Containers.GroundItem.01"); return; }
        List<Row> choices = [];
        void Refresh()
        {
            if (choices.Count == 1) cancel();
            else GroundItem(item, cancel, useOnly);
        }
        GroundActions(item, choices, 1, false, Refresh, useOnly);
        ResolveSquare(Loc.T("UI.Containers.GroundItem.02") + item.Label, choices, cancel);
    }

    void GroundActions(Item item, List<Row> choices, int count, bool requested, Action refresh, bool useOnly = false)
    {
        int first = choices.Count;
        string suffix = useOnly ? "" : "  " + item.Label;
        if (UsableItem(item, false))
        {
            if (item.Kind == Kind.Sign) SignActions(item, choices, suffix);
            else if (item.Kind == Kind.Container)
                choices.Add(new(Loc.T("UI.Containers.GroundActions.01") + suffix, ItemText(item), () => OpenContainer(item, refresh), Aqua));
            else if (useOnly && item.Kind == Kind.Cage)
                choices.Add(new(Loc.T("UI.Containers.GroundActions.02"), ItemText(item), () => ItemSubmenu(PrisonMenu), Gold));
            else if (useOnly && Smithing.IsBench(item))
                choices.Add(new(Loc.T("UI.Containers.GroundActions.03"), ItemText(item), () => ItemSubmenu(CraftMenu), Gold));
            else if (useOnly && item.Kind == Kind.Corpse) ButcherAction(item, choices);
        }
        if (useOnly) return;

        int slots = Inventory.Count(P.Bag.Append(item));
        int weight = (int)Math.Min(int.MaxValue, (long)Society.LoadGrams(P) + Inventory.Mass(item));
        string blocked = slots > Inventory.Limit ? Inventory.Full : Detention.Locked(g, item) ? Loc.T("UI.Containers.GroundActions.04") : "";
        string amount = count > 1 ? $" ×{count}" : "";
        string label = Loc.T("UI.Containers.GroundActions.05") + suffix + amount + (requested ? Loc.T("UI.Containers.GroundActions.06") : "");
        string text = Loc.T("UI.Containers.GroundActions.07", slots, Inventory.Limit, Inventory.Kg(weight), Sim.Speed(P), Sim.Speed(P, weight));
        int? quote = null;
        if (Markets.Unpaid(item))
        {
            var owner = g.Actors.Find(a => a.Id == item.ShopId);
            if (owner == null) blocked = Loc.T("UI.Containers.GroundActions.08");
            else if (!AtFeet(item) && !Markets.InsideShop(g, owner)) blocked = Loc.T("Ground.Inside");
            else quote = Society.QuotedPrice(g, owner, item);
            string price = owner == null ? Loc.T("UI.Containers.GroundActions.09") : Society.Cost(g, owner, item);
            label = Loc.T("UI.Containers.GroundActions.10") + Column(item.Label, 32) + price + amount;
            text = Loc.T("UI.Containers.GroundActions.12", price, owner?.DisplayName(g) ?? Loc.T("UI.Containers.GroundActions.11")) + text;
        }
        if (blocked != "") text = blocked + "\n\n" + text;
        choices.Add(new(label + ItemSuffix(item), text + "\n\n" + ItemText(item),
            blocked == "" ? () => Act(() => Society.Pickup(g, item)) : null, blocked == "" ? Hue(item) : Dim));
        // Sort the read/open and pickup rows for the same object together.
        for (int row = first; row < choices.Count; row++)
            choices[row] = choices[row] with { SortItem = item, SortCount = count, SortPrice = quote, CompareGear = true };
    }

    void OpenContainer(Item box, Action cancel)
    {
        void OpenBox()
        {
            if (!Inventory.Accessible(g, box)) { CloseMenu(); return; }
            if (box.Trap is { } trap)
            {
                void Trigger() => Act(() => Traps.Open(g, box));
                if (trap.Found)
                    Confirm(Loc.T("UI.Containers.OpenBox.01"), TrapInfo(trap) + Loc.T("UI.Containers.OpenBox.02"), Trigger, cancel);
                else Trigger();
                return;
            }
            ItemKnowledge.Learn(g, box);
            InspectContainer(box, cancel, false);
        }
        ConfirmUnidentified(box, OpenBox, cancel);
    }

    void InspectContainer(Item box, Action cancel, bool deposit)
    {
        string action = deposit ? Loc.T("UI.Containers.InspectContainer.01") : Loc.T("UI.Containers.InspectContainer.02");
        string capacity = box.Identified ? box.Power.ToString() : "?";
        string title = $"{box.Label}   {box.Contents.Count}/{capacity}   {Inventory.Kg(Inventory.Mass(box))}    /    {action}";
        if (Sharing.Owned(g, box)) title += "    /    " + Sharing.Status(box.Shared);
        var items = deposit ? P.Bag.Where(i => !Markets.Unpaid(i) && i.Kind is not (Kind.Container or Kind.Blood)) : box.Contents;
        var choices = Inventory.Stacks(items).Select(pair =>
        {
            var item = pair.Item;
            string name = item.Label + ItemSuffix(item) + (pair.Count > 1 ? $" ×{pair.Count}" : "");
            string details = ItemText(item, true);
            int pct = box.Identified ? Wonders.WeightPercent(box, item) : 100;
            if (pct != 100) details = OnOverview(details, Loc.T("UI.Containers.InspectContainer.03", pct));
            if (item.Kind == Kind.Gold)
                return new Row(name, details, () => GoldAmount(deposit ? "Gold.Deposit" : "Gold.Withdraw", item,
                    n => deposit ? Society.StoreIn(g, box, item, n) : Society.TakeOut(g, box, item, n),
                    () => InspectContainer(box, cancel, deposit)), Gold, ItemOnly: true, SortItem: item, SortCount: pair.Count);
            return new Row(name, details,
                () => Act(() => deposit ? Society.StoreIn(g, box, item) : Society.TakeOut(g, box, item)), Hue(item),
                ItemOnly: true, SortItem: item, SortCount: pair.Count, CompareGear: true);
        }).ToList();
        if (choices.Count == 0) choices.Add(new(deposit ? Loc.T("UI.Containers.InspectContainer.04") : Loc.T("UI.Containers.InspectContainer.05"),
            ItemText(box, true), null, Dim));
        if (!deposit && Sharing.Owned(g, box)) choices.Add(SharingRow(box.Shared, () => Sharing.Toggle(g, box)));
        string group = Loc.T("UI.Containers.InspectContainer.07", Society.StackCount(P), Inventory.Limit);
        Open(title, choices.Select(row => row with { Section = group }), cancel, tab: () => InspectContainer(box, cancel, !deposit));
    }

    static bool CanDrop(Item item) => item.Kind != Kind.Blood && !Markets.Unpaid(item);

    void DropMenu()
    {
        var choices = Inventory.Stacks(P.Bag.Where(CanDrop))
            .Select(stack => CarriedItem(stack.Item, () => DropItem(stack.Item, ResumeItemMenu()), count: stack.Count)).ToList();
        if (choices.Count == 0) choices.Add(new(Loc.T("Drop.Empty"), "", null, Dim, Placeholder: true));
        Open(Loc.T("UI.Commands.ItemMenu.23"), choices);
    }

    void DropItem(Item item, Action cancel)
    {
        if (item.Kind == Kind.Gold)
            GoldAmount("Gold.Drop", item, n => Society.Drop(g, item, n), cancel);
        else Act(() => Society.Drop(g, item));
    }

    void GoldAmount(string key, Item pile, Func<int, bool> transfer, Action cancel)
    {
        void Ask(string heading) => Prompt(heading, "", 10, text =>
        {
            int count = pile.Coins;
            if (text.Length != 0 && (!int.TryParse(text, out count) || count <= 0 || count > pile.Coins))
            {
                Ask(Loc.T("Gold.Invalid", pile.Coins));
                return;
            }
            Act(() => transfer(count));
        }, cancel, numeric: true);
        Ask(Loc.T(key, pile.Coins));
    }
}
