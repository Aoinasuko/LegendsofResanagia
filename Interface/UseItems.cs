using static Resanagia.Ink;

namespace Resanagia;

internal sealed partial class Adventure
{
    // No world time elapses while reading, editing or selecting a target.
    // Retain the exact rows (and their item references) across these operations.
    Action ResumeItemMenu()
    {
        if (page != Page.List) return CloseMenu;
        var (heading, entries, cancel, selected, footer, tab) = (title, rows, back, cursor, hint, toggle);
        return () => Open(heading, entries, cancel, selected, footer, tab);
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
        Kind.Book or Kind.Scroll => "読む",
        Kind.Food => "食べる",
        Kind.Potion => "飲む",
        Kind.Wand => "魔法杖を振る",
        Kind.Torch => "火をつける",
        _ => null
    };

    void ConfirmUnidentified(Item item, Action perform, Action cancel)
    {
        if (item.NameKnown) { perform(); return; }
        string risk = item.Kind == Kind.Book ?
            $"\n\nあと {item.ReadsLeft} 回読める。失敗しても 1 回分を使い、混乱や魔法の暴走が起こるおそれがある。" :
            "\n\nどんな効果があるか分からない。品物を消費したり、自分や周囲の人を傷つけたりする恐れがある。";
        Confirm("未鑑定品を試す", item.Label + risk +
            "\n\n成功すると名前が分かる。詳しい性能を調べるには鑑定が必要。", perform, cancel);
    }

    void TryItem(Item item, Func<bool> perform) =>
        ConfirmUnidentified(item, () => Act(perform), ResumeItemMenu());

    bool UsableItem(Item item, bool carried)
    {
        if (Markets.Unpaid(item)) return false;
        if (!item.Identified) return item.Kind == Kind.Container || carried && UseVerb(item.Kind) != null;
        if (item.Kind is Kind.Sign or Kind.Container or Kind.Cage) return true;
        if (item.Kind == Kind.Corpse) return item.Serving != null && item.Rarity != Rarity.Unique;
        if (Smithing.IsBench(item)) return item.Durability > 0;
        if (Cooking.Knife(item)) return carried && Cooking.ReadyKnife(item);
        if (!carried || item.Effect == "白紙") return false;
        return item.Kind switch
        {
            Kind.Resource => item.Rarity != Rarity.Unique && Discipline.Contents(g, item) != null,
            Kind.Tool => !Mining.IsTool(item) || item.Durability > 0 && item.Rarity != Rarity.Unique,
            Kind.Potion when Arrows.Oil(item.Effect) => CanApplyToArrow(item),
            Kind.Arrow => item.ArrowCount > 0,
            Kind.Seed => Farming.FromSeed(g, item) != null,
            Kind.Ingredient => true,
            _ => UseVerb(item.Kind) != null
        };
    }

    static bool CoatingCandidate(Item item) => item.Kind == Kind.Potion && !Markets.Unpaid(item) &&
        (!item.Identified || Arrows.CanCoat(item));

    bool CanApplyToArrow(Item item) => CoatingCandidate(item) && Shafts().Any(a => a.Coating == "");

    bool HasUsableItem() => P.Bag.Any(i => UsableItem(i, true)) ||
        g.Ground.Any(i => AtFeet(i) && UsableItem(i, false));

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
                string label = (carried ? "手持ち  " : "足元  ") + item.Label;
                if (count > 1) label += $" ×{count}";
                if (item.Identified && item.Kind == Kind.Wand) label += $"   {item.Charges}/{item.MaxCharges}回";
                if (item.Kind == Kind.Book) label += $"   {item.ReadsLeft}/{item.MaxReads}回";
                string details = ReadingNotes(item) + ItemText(item, carried) + Nutrition.Preview(P, item) + ScrollPreview(item);
                entries.Add(new(label, details, carried ? () => ItemMenu(item, FromUseList) :
                    () => GroundItem(item, () => UseItems(item), useOnly: true), Hue(item)));
            }
        }
        Include(P.Bag, true);
        Include(g.Ground.Where(AtFeet), false);
        if (entries.Count == 0)
            entries.Add(new("使える品がない", "未払いの品は先に [T] で会計しよう。足元の薬や食料は [G] で拾うと使える。", null, Dim));
        Open("使う    /    手持ちと足元", entries, selected: focus, footer: "[Enter] 操作を選ぶ");
    }

    static string UseNotes(Item item)
    {
        if (!item.Identified || item.Effect == "白紙") return "";
        return item.Kind switch
        {
            Kind.Book => "失敗しても 1 回分を使う。最後まで読むと本は崩れる。\n\n",
            Kind.Scroll when item.WonderId != "" => "読むと生成の停止と再開が切り替わる。巻物は残る。\n\n",
            Kind.Scroll => "発動すると巻物を1枚消費する。\n\n",
            Kind.Potion when item.WonderId != "" => "飲んでも瓶は再び満ちる。\n\n",
            Kind.Potion when !Arrows.Oil(item.Effect) => "飲むと1本消費する。\n\n",
            _ => ""
        };
    }

    void ButcherAction(Item body, List<Row> actions) =>
        actions.Add(new("解体する", "死体を解体し、食材を手荷物に入れる。\n\n" + ItemText(body),
            () => Act(() => Cooking.Butcher(g, body)), Gold));
}
