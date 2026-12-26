using static Resanagia.Ink;

namespace Resanagia;

internal sealed partial class Adventure
{
    string DishInfo(RegionalRecipe r)
    {
        var d = Cooking.Definition(r);
        var first = g.Recipes.First(it => it.Id == r.Id);
        string improved = first == r ? "" : Loc.T("UI.Cooking.DishInfo.01", r.Year, r.Place);
        return d.Name + (d.Count > 1 ? $" × {d.Count}" : "") +
            (d.RequiredLevel > 1 ? "\n" + Loc.T("Extension.NeedSkill", Talent.料理, d.RequiredLevel) : "") +
            $"\n{Cooking.Ingredients(d)}\n\n" +
            Loc.T("UI.Cooking.DishInfo.02", Cooking.Bonus(P, r), r.Bonus, Talents.Level(P, Talent.料理) - 1) +
            Loc.T("UI.Cooking.DishInfo.03", first.Year, first.Place, improved);
    }

    void CookingLesson(Actor a, List<Row> menu)
    {
        var lessons = Cooking.Lessons(g, a).ToList();
        if (lessons.Count == 0) return;
        menu.Add(new(Loc.T("UI.Cooking.CookingLesson.01", lessons.Count),
            Loc.T("UI.Cooking.CookingLesson.02"), () =>
            Open(a.Name + Loc.T("UI.Cooking.CookingLesson.03"), lessons.Select(r => new Row(Cooking.Definition(r).Name, DishInfo(r),
                () => Act(() => Cooking.Learn(g, a, r)), Gold)), () => Meet(a)), Gold));
    }

    void CookingMenu()
    {
        var heat = Cooking.Heat(g);
        int level = Talents.Level(P, Talent.料理);
        string hearth = heat == "" ? Loc.T("UI.Cooking.CookingMenu.01") : heat;
        string safety = Loc.T("UI.Cooking.CookingMenu.03");
        List<Row> options =
        [
            new(Loc.T("UI.Cooking.CookingMenu.04"), Loc.T("UI.Cooking.CookingMenu.05", Cooking.Bonus(P, null)) + safety, () => PickFood(true), Sun),
            new(Loc.T("UI.Cooking.CookingMenu.06"), Loc.T("UI.Cooking.CookingMenu.07"), () => PickFood(false), Gold),
            new(Loc.T("UI.Cooking.CookingMenu.08"), Loc.T("UI.Cooking.CookingMenu.09", Cooking.BurnTime), () => Act(() => Cooking.Light(g)), Coral),
            new(Loc.T("UI.Cooking.CookingMenu.10", Cooking.Bodies(g).Count()), Loc.T("UI.Cooking.CookingMenu.11"), ButcherMenu),
            new(Loc.T("UI.Cooking.CookingMenu.12"), Loc.T("UI.Cooking.CookingMenu.13"), GatherMenu, Moss),
            new(Loc.T("Action.Angle"), Loc.T("Fishing.Guide", Fishing.MinTiles), () => ItemSubmenu(FishingMenu), Aqua)
        ];
        foreach (var r in Cooking.Current(g).Where(r => P.KnownRecipes.Contains(r.Id)))
            options.Add(new(Loc.T("UI.Cooking.CookingMenu.14") + Cooking.Definition(r).Name, DishInfo(r) + safety, () => PickFood(false, r), Aqua));
        if (P.KnownRecipes.Count == 0)
            options.Add(new(Loc.T("UI.Cooking.CookingMenu.15"), Loc.T("UI.Cooking.CookingMenu.16"), null, Dim));
        Open(Loc.T("UI.Cooking.CookingMenu.17", level, hearth), options, () => CraftMenu());
    }

    Row GatherFoodRow(Cooking.Harvest h)
    {
        string action = Loc.T("UI.Cooking.GatherMenu.02");
        bool unknown = h.Variety is { Type: "木の実" } nut && !PlantKnowledge.KnowsNut(P, nut);
        string risk = !unknown && h.Variety is { Poison: > 0 } ? Loc.T("UI.Cooking.GatherMenu.03", h.Variety.Poison) : "";
        return new Row($"{action}  {h.Name}  {Bearing(h.X, h.Y)}",
            Loc.T("UI.Cooking.GatherMenu.04", h.Name, Bearing(h.X, h.Y)) + (unknown ? "\n" + Loc.T("Flora.UnknownEffect") : risk) + "\n" + Loc.T("Faith.Chance", Faiths.GatheringChance(P)),
            () => Act(() => Cooking.Gather(g, h)), risk == "" ? Moss : Coral);
    }

    void GatherMenu() => ChooseSquare(Loc.T("UI.Cooking.GatherMenu.07"), (x, y) =>
        ResolveSquare(Loc.T("UI.Cooking.GatherMenu.07"), Cooking.Nearby(g)
            .Where(h => h.X == x && h.Y == y && Sim.CanSee(g, x, y)).Select(GatherFoodRow), CookingMenu), CookingMenu);

    void ButcherMenu()
    {
        var options = Cooking.Bodies(g).Select(body =>
            new Row((P.Bag.Contains(body) ? Loc.T("UI.Cooking.ButcherMenu.01") : Loc.T("UI.Cooking.ButcherMenu.02")) + body.Name, Society.Describe(body),
                () => Act(() => Cooking.Butcher(g, body)), SortItem: body)).ToList();
        if (options.Count == 0) options.Add(new(Loc.T("UI.Cooking.ButcherMenu.03"), Loc.T("UI.Cooking.ButcherMenu.04"), CookingMenu, Dim));
        var knife = P.Bag.Find(Cooking.ReadyKnife);
        options.Add(new(Loc.T("UI.Cooking.ButcherMenu.05"), Loc.T("UI.Cooking.ButcherMenu.06"),
            knife == null ? null : () => KnifeMenu(knife, ButcherMenu), knife == null ? Dim : Coral));
        Open(Loc.T("UI.Cooking.ButcherMenu.07"), options, CookingMenu);
    }

    void KnifeMenu(Item knife, Action cancel) =>
        ChooseSquare(Loc.T("UI.Cooking.KnifeMenu.08"), (x, y) => KnifeAt(knife, cancel, x, y), cancel);

    void KnifeAt(Item knife, Action cancel, int x, int y)
    {
        List<Row> choices = [];
        foreach (var target in Cooking.UnconsciousPrey(g).Where(a => a.X == x && a.Y == y))
        {
            string name = target.DisplayName(g);
            string risk = Loc.T("UI.Cooking.KnifeMenu.01", name);
            if (target.Companion) risk += Loc.T("UI.Cooking.KnifeMenu.02");
            else if (target.SiteId != 0 && target.Role is Role.Resident or Role.Recruit or Role.Guard or Role.Merchant)
                risk += Loc.T("UI.Cooking.KnifeMenu.03");
            risk += Loc.T("UI.Cooking.KnifeMenu.04", Cooking.KnifeYield(g, target));
            choices.Add(new($"{name}    {Bearing(target.X, target.Y)}", risk,
                () => Confirm(Loc.T("UI.Cooking.KnifeMenu.05") + name, risk, () => Act(() => Cooking.Slaughter(g, target, knife)), () => KnifeMenu(knife, cancel)), Coral));
        }
        ResolveSquare(Loc.T("UI.Cooking.KnifeMenu.08"), choices, () => KnifeMenu(knife, cancel));
    }

    void PickFood(bool roast, RegionalRecipe? recipe = null, Item? first = null, Item? second = null)
    {
        var d = recipe == null ? null : Cooking.Definition(recipe);
        string title = d?.Name ?? (roast ? Loc.T("UI.Cooking.PickFood.01") : Loc.T("UI.Cooking.PickFood.02"));
        bool seasoning = second != null;
        string need = seasoning ? Loc.T("UI.Cooking.PickFood.03") : d?.Types[first == null ? 0 : 1] ?? Loc.T("UI.Cooking.PickFood.04");
        string chosen = first == null ? "" : first.Label + (second == null ? "" : " ＋ " + second.Label) + "\n\n";
        void Back()
        {
            if (second != null) PickFood(roast, recipe, first);
            else if (first != null) PickFood(roast, recipe);
            else CookingMenu();
        }
        var choices = P.Bag.Where(i => i != first && (seasoning
            ? Cooking.Spice(i) && (d == null || i.BaseId == Cooking.Prefix + d.Spice)
            : Cooking.Ingredient(i) && (d == null || Cooking.Food(i)?.Type == need)));
        var options = Inventory.Stacks(choices).Select(stack =>
        {
            var item = stack.Item;
            string quantity = stack.Count > 1 ? $" × {stack.Count}" : "";
            void Pick()
            {
                if (roast) Act(() => Cooking.Cook(g, item));
                else if (seasoning) Act(() => Cooking.Cook(g, first!, second, item, recipe));
                else if (first == null) PickFood(false, recipe, item);
                else PickFood(false, recipe, first, item);
            }
            string label = (seasoning ? "" : Cooking.Food(item)!.Type + "  ") + item.Label + quantity;
            var meal = roast ? Cooking.Preview(g, [item], null, null) :
                seasoning && recipe != null ? Cooking.Preview(g, [first!, second!], item, recipe) : null;
            string details = meal == null ? chosen + ItemText(item) : Loc.T("UI.Cooking.PickFood.05") + meal.Label + "\n" + meal.Recipe + "\n\n" + Nutrition.Describe(meal);
            if (roast || seasoning)
                details += Cooking.Heat(g) == "" ? Loc.T("UI.Cooking.PickFood.06") : Loc.T("UI.Cooking.PickFood.07");
            var dish = meal ?? item;
            bool danger = dish.Serving is { Human: true } || !PlantKnowledge.Hidden(dish) && dish.Serving is { Poison: > 0 };
            return new Row(label, details, Pick, danger ? Coral : Paper, SortItem: item, SortCount: stack.Count);
        }).ToList();
        if (options.Count == 0)
            options.Add(new(need + Loc.T("UI.Cooking.PickFood.08"), chosen + (d == null ? "" : Cooking.Ingredients(d) + "\n\n") +
                Loc.T("UI.Cooking.PickFood.09"), Back, Dim));
        Open(Loc.T("UI.Cooking.PickFood.10", title, need), options, Back);
    }
}
