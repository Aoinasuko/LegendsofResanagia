using static Resanagia.Ink;

namespace Resanagia;

internal sealed partial class Adventure
{
    // No world time elapses while reading, editing or selecting a target.
    // Retain the exact rows (and their item references) across these operations.
    Action ResumeItemMenu()
    {
        if (page != Page.List) return CloseMenu;
        var (heading, entries, cancel, selected, footer, tab) = (title, originalRows, back, originalRows.FindIndex(row => ReferenceEquals(row, rows[cursor])), returnLabel, toggle);
        var previous = (detailPage, listVisits, comparisonOpen, comparisonPage);
        return () =>
        {
            Open(heading, entries, cancel, selected, footer, tab);
            FocusOriginal(selected);
            (detailPage, listVisits, comparisonOpen, comparisonPage) = previous;
        };
    }

    void ItemSubmenu(Action open)
    {
        var previous = rows;
        var cancel = ResumeItemMenu();
        open();
        if (page == Page.List && rows != previous) back = cancel;
    }

    bool AtFeet(Item item) => P.Distance(item.X, item.Y, item.Z) == 0;

    // The choices offered before identification must depend on visible types,
    // never on a hidden spell, poison, blessing or application method.
    static string? UseVerb(Kind kind) => kind switch
    {
        Kind.Food => Loc.T("UI.UseItems.UseVerb.02"),
        Kind.Potion => Loc.T("UI.UseItems.UseVerb.03"),
        Kind.Torch => Loc.T("UI.UseItems.UseVerb.05"),
        _ => null
    };

    void ConfirmUnidentified(Item item, Action perform, Action cancel)
    {
        if (item.NameKnown) { perform(); return; }
        string risk = item.Kind == Kind.Book ?
            Loc.T("UI.UseItems.ConfirmUnidentified.01", item.ReadsLeft) :
            Loc.T("UI.UseItems.ConfirmUnidentified.02");
        Confirm(Loc.T("UI.UseItems.ConfirmUnidentified.03"), item.Label + risk, perform, cancel);
    }

    void TryItem(Item item, Func<bool> perform) =>
        ConfirmUnidentified(item, () => Act(perform), ResumeItemMenu());

    void UseWithRisk(Item item, Action cancel)
    {
        void Perform() => Act(() => Society.Use(g, item));
        void Prepare()
        {
            if (item.Kind == Kind.Scroll && item.Effect == "治癒" && item.Formula == null)
                Healing(Perform, cancel);
            else Perform();
        }
        CheckItemRisk(item, Prepare, cancel);
    }

    bool UsableItem(Item item, bool carried)
    {
        if (Markets.Unpaid(item) || item.Kind == Kind.Wand || ReadingKind(item.Kind)) return false;
        if (Wonders.IsArtifact(item)) return carried;
        if (Journals.IsPage(item)) return carried;
        if (ItemDefinitions.Behavior(item) is Item_Usable) return carried && item.Durability > 0;
        if (!item.Identified) return item.Kind == Kind.Container || carried && UseVerb(item.Kind) != null;
        if (item.Kind is Kind.Sign or Kind.Container or Kind.Cage) return true;
        if (item.Kind == Kind.Corpse) return !item.Spoiled && item.Serving != null && item.Rarity != Rarity.Unique;
        if (Smithing.IsBench(item)) return item.Durability > 0;
        if (Cooking.Knife(item)) return carried && Cooking.ReadyKnife(item);
        if (Fishing.IsTackle(item)) return carried && Fishing.Usable(item);
        if (!carried || item.Effect == "白紙") return false;
        return item.Kind switch
        {
            Kind.Resource => item.Rarity != Rarity.Unique && Discipline.Contents(g, item) != null,
            Kind.Tool => !Mining.IsTool(item) || item.Durability > 0 && item.Rarity != Rarity.Unique,
            Kind.Potion when Arrows.Oil(item.Effect) => false,
            Kind.Arrow => item.ArrowCount > 0,
            Kind.Seed => Farming.FromSeed(g, item) != null,
            Kind.Ingredient => !item.Spoiled,
            _ => UseVerb(item.Kind) != null
        };
    }

    bool HasUsableItem() => P.Bag.Any(i => UsableItem(i, true)) ||
        g.Ground.Any(i => AtFeet(i) && UsableItem(i, false));

    static bool ReadingKind(Kind kind) => kind is Kind.Book or Kind.Scroll or Kind.Manual;

    static bool Readable(Item item) => ReadingKind(item.Kind) && !Markets.Unpaid(item) &&
        (item.Kind != Kind.Book || item.ReadsLeft > 0) &&
        (ItemDefinitions.Behavior(item) is not Item_Usable || item.Durability > 0);

    void ReadMenu()
    {
        var entries = new List<Row>();
        foreach (var (item, count) in Inventory.Stacks(P.Bag.Where(Readable)))
        {
            string label = $"{Symbol(item)} {item.Label}" + (count > 1 ? $"  ×{count}" : "") + ItemSuffix(item);
            entries.Add(new(label, ItemText(item, true), () => ReadItem(item, ResumeItemMenu()),
                Hue(item), ItemOnly: true, SortItem: item, SortCount: count));
        }
        if (entries.Count == 0) entries.Add(new(Loc.T("UI.Read.Empty"), "", null, Dim, Placeholder: true));
        Open(Loc.T("UI.UseItems.UseVerb.01"), entries);
    }

    void ReadItem(Item item, Action cancel)
    {
        if (!P.Bag.Contains(item) || !Readable(item)) { cancel(); return; }
        if (Journals.IsPage(item)) { JournalMenu(item, cancel); return; }
        void Read()
        {
            // An unidentified scroll must not reveal its spell through a target picker.
            if (Recall.IsScroll(item)) OpenRecall(item, cancel);
            else if (!item.Identified || ItemDefinitions.Behavior(item) is Item_Usable || Wonders.IsArtifact(item))
                Act(() => Society.Use(g, item));
            else if (item.Kind == Kind.Scroll && item.WonderId.Length == 0 && item.Effect == Wands.ChargeSpell)
                ChargeMenu(cancel, scroll: item);
            else if (item.Kind == Kind.Scroll && item.WonderId.Length == 0 && item.Formula is { Spell: true } spell && item.Effect == spell.Name)
                AimSpell(spell, item, cancel);
            else UseWithRisk(item, cancel);
        }
        ConfirmUnidentified(item, Read, cancel);
    }

    IEnumerable<Item> CarriedFood() => P.Bag.Where(item => item.Kind == Kind.Food && UsableItem(item, true));
    bool CanForage() => P.Hunger < 100 && Sim.Edible(g, P.X, P.Y, P.Z);

    bool Drinkable(Item item)
    {
        if (Markets.Unpaid(item)) return false;
        // Do not identify coatings by their absence from the drink list.
        if (item.Kind == Kind.Potion)
            return UsableItem(item, true) && (!item.Identified || !Arrows.Oil(item.Effect) &&
                !(item.Formula is { Spell: false } f && Effect_Enhance.Targeted(f)));
        return Item_Expedition.Waterskin(item) ||
            item.Identified && item.Rarity != Rarity.Unique && Discipline.Contents(g, item) != null;
    }

    IEnumerable<Discipline.SourceSpot> WaterSources() => Discipline.Nearby(g).Where(s =>
        g.At(s.X, s.Y, s.Z).Terrain is Terrain.Water or Terrain.Fall or Terrain.Oasis or Terrain.Sea &&
        Sim.CanSee(g, s.X, s.Y, s.Z));

    bool HasDrink() => P.Bag.Any(Drinkable) || WaterSources().Any();

    void DrinkMenu()
    {
        var entries = new List<Row>();
        foreach (var (item, count) in Inventory.Stacks(P.Bag.Where(Drinkable)))
        {
            string label = $"{Symbol(item)} {item.Label}" + (count > 1 ? $"  ×{count}" : "");
            bool skin = Item_Expedition.Waterskin(item);
            void Drink()
            {
                if (skin) Act(() => Item_Expedition.DrinkWater(g, item));
                else if (item.Kind == Kind.Resource) Act(() => Discipline.Drink(g, item));
                else if (!item.Identified) TryItem(item, () => Society.Use(g, item));
                else UseWithRisk(item, ResumeItemMenu());
            }
            string details = skin ? Loc.T("Drink.SkinInfo", item.EffectivePower) : ItemText(item, true);
            entries.Add(new(label, details, Drink, Hue(item), ItemOnly: true, SortItem: item, SortCount: count));
        }
        if (WaterSources().Any())
        {
            string title = Loc.T("Ground.Drink");
            Action back = entries.Count == 0 ? CloseMenu : DrinkMenu;
            Row Water(Discipline.SourceSpot spot)
            {
                string name = Loc.T("Drink.Source", spot.Liquid.Name, Bearing(spot.X, spot.Y));
                string details = Flora.Amount(spot.Liquid.Effect, spot.Liquid.Power);
                void Drink() => Act(() => Discipline.Drink(g, spot));
                return Discipline.Harmful(spot.Liquid.Effect)
                    ? new(name, details, () => Confirm(name, details, Drink, back), Coral)
                    : new(name, details, Drink, Aqua);
            }
            void Source() => ChooseSquare(title, (x, y) => ResolveSquare(title,
                WaterSources().Where(s => s.X == x && s.Y == y).Select(Water), back), back);
            if (entries.Count == 0) { Source(); return; }
            entries.Add(new(title, "", Source, Aqua));
        }
        if (entries.Count == 0) entries.Add(new(Loc.T("UI.Drink.Empty"), "", null, Dim, Placeholder: true));
        Open(Loc.T("UI.Shortcuts.Drink"), entries);
    }

    void EatMenu()
    {
        var entries = new List<Row>();
        foreach (var (item, count) in Inventory.Stacks(CarriedFood()))
        {
            string label = $"{Symbol(item)} {item.Label}" + (count > 1 ? $"  ×{count}" : "");
            entries.Add(new(label, ItemText(item, true), () => TryItem(item, () => Society.Use(g, item)),
                Hue(item), ItemOnly: true, SortItem: item, SortCount: count));
        }
        if (CanForage()) entries.Add(new(Loc.T("UI.Actions.NearbyChoices.23"), Loc.T("UI.Actions.NearbyChoices.24"),
            () => Act(() => Sim.Forage(g)), Moss));
        if (entries.Count == 0)
            entries.Add(new(Loc.T("UI.Eat.Empty"), "", null, Dim, Placeholder: true));
        Open(Loc.T("UI.Eat.Title", P.Hunger), entries);
    }

    // A negative index denotes the use list rather than a slot in the pack.
    // Existing wand, healing and targeting callbacks pass it back to ItemMenu.
    const int FromUseList = -1;

    void UseItems() => UseItems(null);

    void UseItems(Item? selected)
    {
        var entries = new List<Row>();
        int focus = 0;
        void Include(IEnumerable<Item> items, bool carried)
        {
            foreach (var (item, count) in Inventory.Stacks(items.Where(i => UsableItem(i, carried))))
            {
                if (item == selected) focus = entries.Count;
                string label = (carried ? Loc.T("UI.UseItems.Include.01") : Loc.T("UI.UseItems.Include.02")) + item.Label;
                if (count > 1) label += $" ×{count}";
                label += ItemSuffix(item);
                string details = ItemText(item, carried);
                entries.Add(new(label, details, carried ? () => ItemMenu(item, FromUseList) :
                    () => GroundItem(item, () => UseItems(item), useOnly: true), Hue(item), ItemOnly: true,
                    SortItem: item, SortCount: count, CompareGear: true));
            }
        }
        Include(P.Bag, true);
        Include(g.Ground.Where(AtFeet), false);
        if (entries.Count == 0)
            entries.Add(new(Loc.T("UI.UseItems.UseItems.01"), "", null, Dim, Placeholder: true));
        Open(Loc.T("UI.UseItems.UseItems.03"), entries, selected: focus);
    }

    void ButcherAction(Item body, List<Row> actions) =>
        actions.Add(new(Loc.T("UI.UseItems.ButcherAction.01"), ItemText(body),
            () => Act(() => Cooking.Butcher(g, body)), Gold));
}
