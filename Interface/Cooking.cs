using static Resanagia.Ink;

namespace Resanagia;

internal sealed partial class Adventure
{
    string DishInfo(RegionalRecipe r)
    {
        var d = Cooking.Definition(r);
        var first = g.Recipes.First(it => it.Id == r.Id);
        string improved = first == r ? "" : $"\n{r.Year} 年に {r.Place} で改良。";
        return $"{d.Name}\n{Cooking.Ingredients(d)}\n\n" +
            $"栄養 +{Cooking.Bonus(P, r)}％（製法 +{r.Bonus}％、料理技能 +{Talents.Level(P, Talent.料理) - 1}％）\n" +
            $"満腹度は食材の合計 +12、上限 100。\n\n{first.Year} 年に {first.Place} で誕生。{improved}";
    }

    void CookingLesson(Actor a, List<Row> menu)
    {
        var lessons = Cooking.Lessons(g, a).ToList();
        if (lessons.Count == 0) return;
        menu.Add(new($"料理を教わる   {lessons.Count} 種",
            "調味料と食材 2 点を使う、土地に伝わる料理。\n\n一度教わると [Shift+F] から作れる。", () =>
            Open(a.Name + " の料理", lessons.Select(r => new Row(Cooking.Definition(r).Name, DishInfo(r),
                () => Act(() => Cooking.Learn(g, a, r)), Gold)), () => Meet(a)), Gold));
    }

    void CookingMenu()
    {
        var heat = Cooking.Heat(g);
        int level = Talents.Level(P, Talent.料理);
        string hearth = heat == "" ? "熱源なし" : heat;
        string guide = "\n\n焚火の隣か、火皿付きの旅鍋を持って調理。\n調理器具や調味料は雑貨屋や酒場で買える。";
        string safety = "\n\n生食の危険と「加熱で無毒」の毒は消える。ほかの毒は半分残り、人肉の食中毒も防げない。薬草やキノコも野菜扱い。";
        List<Row> options =
        [
            new("食材を焼く", $"食材 1 点で直火焼き。栄養 +{Cooking.Bonus(P, null)}％、満腹度 +6。" + guide + safety, () => PickFood(true), Sun),
            new("調味料で試作する", "食材 2 点と調味料 1 点を選ぶ。\n例　肉 ＋ 野菜 ＋ 岩塩\n\n成功すると製法を覚える。組み合わせが違うときは材料を消費しない。住民に教わることもできる。" + guide, () => PickFood(false), Gold),
            new($"焚火をおこす   松明 1 本", $"足元で {Cooking.BurnTime} ターン燃える。乾いた場所が必要。\n同じ階の周囲 1 マスでも調理できる。", () => Act(() => Cooking.Light(g)), Coral),
            new($"解体する   死体 {Cooking.Bodies(g).Count()} 体", "足元か荷物の死体から肉や切り身を取る。\n\nと殺用ナイフがあれば意識不明の相手も解体できる。肉や切り身と残った内臓が得られるが、相手は死亡する。", ButcherMenu),
            new("野菜・木の実・魚を採る", "足元と隣接する草地・木・水辺から採る。\n木の実と魚の種類や毒性は世界ごとに異なる。\n\n同じ場所では 288 ターン後に再び採れる。", GatherMenu, Moss)
        ];
        foreach (var r in Cooking.Current(g).Where(r => P.KnownRecipes.Contains(r.Id)))
            options.Add(new("作る  " + Cooking.Definition(r).Name, DishInfo(r) + safety, () => PickFood(false, r), Aqua));
        if (P.KnownRecipes.Count == 0)
            options.Add(new("未習得の郷土料理", "街や村の住民と話して「料理を教わる」を選ぼう。\n調味料を使った試作でも覚えられる。", null, Dim));
        Open($"食材と料理   /   料理 Lv {level}   /   {hearth}", options, () => CraftMenu());
    }

    void GatherMenu()
    {
        var options = Cooking.Nearby(g).Select(h =>
        {
            string action = h.Id == "fish" ? "釣る" : "採る";
            string risk = h.Variety is { Poison: > 0 } ? $"\n有毒 +{h.Variety.Poison}。加熱しても毒が残る。" : "";
            return new Row($"{action}  {h.Name}  {Bearing(h.X, h.Y)}",
                $"{h.Name}  /  {Bearing(h.X, h.Y)}\n荷物に 1 食分を入れる。\n生食は軽い食中毒の恐れがある。" + risk,
                () => Act(() => Cooking.Gather(g, h)), risk == "" ? Moss : Coral);
        }).ToList();
        if (options.Count == 0) options.Add(new("採れる場所がない", "草地や木、水辺の隣に移動しよう。", CookingMenu, Dim));
        Open("食材を採る   /   括弧内は東・南への距離", options, CookingMenu);
    }

    void ButcherMenu()
    {
        var options = Cooking.Bodies(g).Select(body =>
            new Row((P.Bag.Contains(body) ? "荷物  " : "足元  ") + body.Name, Society.Describe(body),
                () => Act(() => Cooking.Butcher(g, body)))).ToList();
        if (options.Count == 0) options.Add(new("解体できる死体がない", "仕留めた動物の死体に乗るか、拾っておこう。", CookingMenu, Dim));
        var knife = P.Bag.Find(Cooking.ReadyKnife);
        options.Add(new("意識不明の相手を解体する", "雑貨屋でと殺用ナイフを買い、荷物に入れておこう。意識不明の相手の隣で使う。相手は死亡する。",
            knife == null ? null : () => KnifeMenu(knife, ButcherMenu), knife == null ? Dim : Coral));
        Open("解体する", options, CookingMenu);
    }

    void KnifeMenu(Item knife, Action cancel)
    {
        List<Row> choices = [];
        foreach (var target in Cooking.UnconsciousPrey(g))
        {
            string name = target.DisplayName(g);
            string risk = $"{name}は死亡する。取り消せない。";
            if (target.Companion) risk += "\n\nこの仲間は失われる。";
            else if (target.SiteId != 0 && target.Role is Role.Resident or Role.Recruit or Role.Guard or Role.Merchant)
                risk += "\n\n住民を殺すと街への襲撃とみなされ、衛兵が鎮圧に向かう。";
            risk += $"\n\n{Cooking.KnifeYield(g, target)}\n持ちきれない品はその場に残る。";
            choices.Add(new($"{name}    {Bearing(target.X, target.Y)}", risk,
                () => Confirm("解体する    /    " + name, risk, () => Act(() => Cooking.Slaughter(g, target, knife)), ResumeItemMenu()), Coral));
        }
        if (choices.Count == 0)
            choices.Add(new("解体できる相手がいない", "同じ階で隣接し、姿が見える、肉体のある意識不明の相手が必要。睡眠や麻痺だけでは選べない。", null, Dim));
        Open("と殺用ナイフ    /    意識不明の相手", choices, cancel);
    }

    void PickFood(bool roast, RegionalRecipe? recipe = null, Item? first = null, Item? second = null)
    {
        var d = recipe == null ? null : Cooking.Definition(recipe);
        string title = d?.Name ?? (roast ? "直火焼き" : "試作");
        bool seasoning = second != null;
        string need = seasoning ? "調味料" : d?.Types[first == null ? 0 : 1] ?? "食材";
        string chosen = first == null ? "" : first.Name + (second == null ? "" : " ＋ " + second.Name) + "\n\n";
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
            string label = (seasoning ? "" : Cooking.Food(item)!.Type + "  ") + item.Name + quantity;
            var meal = roast ? Cooking.Preview(g, [item], null, null) :
                seasoning && recipe != null ? Cooking.Preview(g, [first!, second!], item, recipe) : null;
            string details = meal == null ? chosen + ItemText(item) : "できあがり   " + meal.Name + "\n" + meal.Recipe + "\n\n" + Nutrition.Describe(meal);
            if (roast || seasoning)
                details += Cooking.Heat(g) == "" ? "\n\n焚火か旅鍋が必要。" : "\n\n[Enter] で調理する。";
            return new Row(label, details, Pick, (meal ?? item).Serving is { Human: true } or { Poison: > 0 } ? Coral : Paper);
        }).ToList();
        if (options.Count == 0)
            options.Add(new(need + "が足りない", chosen + (d == null ? "" : Cooking.Ingredients(d) + "\n\n") +
                "荷物から選ぶ。未払いの品、調理済みの料理や容器の中の食材は使えない。", Back, Dim));
        Open($"{title}   /   {need}を選ぶ", options, Back);
    }
}
