using static Resanagia.Ink;
namespace Resanagia;

internal sealed partial class Adventure
{
    Row SharingRow(bool shared, Func<bool> toggle)
    {
        string text = "現在    " + Sharing.Status(shared) +
            "\n\n共有すると、近くの仲間と自分が開拓した集落の住民が中身を取り出し、使える。装備を交換した場合は古い品が残る。" +
            "\n\n非共有に戻しても、すでに持ち出された品は戻らない。";
        return new(shared ? "非共有に戻す" : "共有する", text, () => Act(toggle), shared ? Gold : Aqua);
    }

    void GroundItems()
    {
        var items = g.Ground.Where(AtFeet).ToArray();
        if (items.Length == 0) { g.Log("ここには何も落ちていない。"); return; }
        if (page == Page.Play && items.Length == 1 && items[0].Kind is not (Kind.Container or Kind.Sign) && !Markets.Unpaid(items[0]))
        {
            Act(() => Society.Pickup(g, items[0]));
            return;
        }
        var cancel = ResumeItemMenu();
        var accepted = g.Errands.Where(q => q.State == ErrandState.Accepted && Errands.Valid(g, q)).ToArray();
        var groups = Inventory.Stacks(items).Select(s => (s.Item, s.Count,
            Requested: accepted.Any(q => Errands.Matches(q, s.Item)),
            Arrows: s.Item.Identified && s.Item.Kind == Kind.Arrow,
            Material: s.Item.Identified && s.Item.Kind is Kind.Resource or Kind.Material or Kind.Ingredient))
            .OrderBy(s => s.Requested ? 0 : s.Arrows ? 1 : s.Material ? 2 : 3).ToArray();
        string[] tabs = ["すべて", "依頼品", "矢", "素材"];
        void Show(int filter, int selected = 0)
        {
            List<Row> choices = [];
            foreach (var (item, count, requested, arrows, material) in groups)
            {
                if (filter == 1 && !requested || filter == 2 && !arrows || filter == 3 && !material) continue;
                int position = choices.Count;
                GroundActions(item, choices, count, requested, () => Show(filter, position));
            }
            if (choices.Count == 0)
                choices.Add(new("該当する品がない", "ほかの種類を表示するには [Tab]。依頼品は受注中の依頼に納品できる品だけが対象。", null, Dim));
            string place = Here.ShelfId == 0 ? "足元の品物" : $"商品棚    /    手持ち {P.Gold} G    [T] 店主に支払う";
            Open(place + "    /    " + tabs[filter], choices, cancel, selected, "[Tab] すべて / 依頼品 / 矢 / 素材",
                () => Show(Cycle(filter + TabStep, tabs.Length)));
        }
        Show(0);
    }

    void GroundItem(Item item, Action cancel, bool useOnly = false)
    {
        if (!AtFeet(item) || !g.Ground.Contains(item)) { notice = "その品は足元にありません。"; return; }
        List<Row> choices = [];
        GroundActions(item, choices, 1, false, () => GroundItem(item, cancel, useOnly), useOnly);
        Open("足元    /    " + item.Label, choices, cancel);
    }

    void GroundActions(Item item, List<Row> choices, int count, bool requested, Action refresh, bool useOnly = false)
    {
        string suffix = useOnly ? "" : "  " + item.Label;
        if (UsableItem(item, false))
        {
            if (item.Kind == Kind.Sign) SignActions(item, choices, suffix);
            else if (item.Kind == Kind.Container)
                choices.Add(new("開く" + suffix, ItemText(item), () => OpenContainer(item, refresh), Aqua));
            else if (useOnly && item.Kind == Kind.Cage)
                choices.Add(new("捕虜と待遇", ItemText(item), () => ItemSubmenu(PrisonMenu), Gold));
            else if (useOnly && Smithing.IsBench(item))
                choices.Add(new("製作を開く", ItemText(item), () => ItemSubmenu(CraftMenu), Gold));
            else if (useOnly && item.Kind == Kind.Corpse) ButcherAction(item, choices);
        }
        if (useOnly) return;

        int slots = Inventory.Count(P.Bag.Append(item));
        int weight = (int)Math.Min(int.MaxValue, (long)Society.LoadGrams(P) + Inventory.Mass(item));
        string blocked = slots > Inventory.Limit ? Inventory.Full : Detention.Locked(g, item) ? "使用中の檻は動かせない。" : "";
        string amount = count > 1 ? $" ×{count}" : "";
        string label = "拾う" + suffix + amount + (requested ? "  [依頼品]" : "");
        string text = $"1点取得後    {slots}/{Inventory.Limit}種類    {Inventory.Kg(weight)}\n速度  {Sim.Speed(P)} → {Sim.Speed(P, weight)}";
        if (Markets.Unpaid(item))
        {
            var owner = g.Actors.Find(a => a.Id == item.ShopId);
            if (owner == null) blocked = "店主が見つかりません。";
            string price = owner == null ? "価格不明" : Society.Cost(g, owner, item);
            label = "取る  " + Column(item.Label, 32) + price + amount;
            text = $"1点 {price}    店主  {owner?.DisplayName(g) ?? "不明"}\n[T] で支払う。会計の前に店を出ると窃盗になる。\n\n" + text;
        }
        if (blocked != "") text = blocked + "\n\n" + text;
        choices.Add(new(label, text + "\n\n" + ReadingNotes(item) + ItemText(item),
            blocked == "" ? () => Act(() => Society.Pickup(g, item)) : null, blocked == "" ? Hue(item) : Dim));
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
                    Confirm("罠のある容器を開ける", TrapInfo(trap) + "\n\nこのまま開けると罠が発動する。", Trigger, cancel);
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
        string action = deposit ? "しまう" : "取り出す";
        string capacity = box.Identified ? box.Power.ToString() : "?";
        string title = $"{box.Label}   {box.Contents.Count}/{capacity}   {Inventory.Kg(Inventory.Mass(box))}    /    {action}";
        if (Sharing.Owned(g, box)) title += "    /    " + Sharing.Status(box.Shared);
        var items = deposit ? P.Bag.Where(i => !Markets.Unpaid(i) && i.Kind is not (Kind.Container or Kind.Blood)) : box.Contents;
        var choices = Inventory.Stacks(items).Select(pair =>
        {
            var item = pair.Item;
            string name = item.Label + (pair.Count > 1 ? $" ×{pair.Count}" : "");
            string details = ItemText(item, true);
            int pct = box.Identified ? Wonders.WeightPercent(box, item) : 100;
            if (pct != 100) details += $"\n\n収納中の重さ  {pct}%";
            return new Row(name, details,
                () => Act(() => deposit ? Society.StoreIn(g, box, item) : Society.TakeOut(g, box, item)), Hue(item));
        }).ToList();
        if (choices.Count == 0) choices.Add(new(deposit ? "しまえる品がない" : "空の容器",
            ItemText(box, true) + "\n\n[Tab] 取り出す / しまう", null, Dim));
        if (!deposit && Sharing.Owned(g, box)) choices.Add(SharingRow(box.Shared, () => Sharing.Toggle(g, box)));
        Open(title, choices, cancel, 0, $"[Tab] 取り出す / しまう    持ち物 {Society.StackCount(P)}/27",
            () => InspectContainer(box, cancel, !deposit));
    }
}
