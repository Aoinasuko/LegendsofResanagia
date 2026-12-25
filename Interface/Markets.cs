using static Resanagia.Ink;

namespace Resanagia;

internal sealed partial class Adventure
{
    static string Column(string label, int width) => label + new string(' ', Math.Max(4, width - Grid.Width(label)));

    void MarketActions(Actor a, List<Row> menu)
    {
        if (!Markets.Fixed(a) || a.Shop is not { } shelf)
        {
            menu.Add(new("取引する", "行商人の荷から直接売買できる。", () => Shop(a), Gold));
            return;
        }
        var unpaid = P.Bag.Where(i => i.ShopId == a.Id).ToList();
        string total = Society.Total(g, a);
        string balance = $"手持ち {P.Gold} G";
        if (g.Site(a.SiteId)?.Tribute is { Length: > 0 } tribute)
            balance = $"手持ち {tribute} × {P.Bag.Count(i => !i.Stolen && !Markets.Unpaid(i) && i.Name == tribute)}";
        if (unpaid.Count > 0)
        {
            string bill = string.Join("\n", unpaid.Select(i => Column(i.Label, 32) + Society.Cost(g, a, i)));
            menu.Add(new("代金を支払う    " + total, $"{unpaid.Count} 点    {balance}\n\n{bill}\n\n[I] で一点ずつ支払うか棚に戻せる。",
                () => Act(() => Society.Pay(g, a)), Gold));
        }
        bool atShelf = P.Distance(shelf.X, shelf.Y, shelf.Z) == 0;
        string instructions = $"商品棚    {(atShelf ? "足元" : Bearing(shelf.X, shelf.Y))}\n\n棚の上で [G] を押し、欲しい商品を取ろう。\n[T] で店主に代金を支払う。\n[I] から商品を棚に戻せる。\n会計の前に店を出ると窃盗になる。\n\n次の入荷まで {Math.Max(0, shelf.NextDelivery - Markets.Date(g))} 日";
        menu.Add(new(atShelf ? "商品棚を開く" : "商品棚へ向かう", instructions,
            () => { if (atShelf) GroundItems(); else Travel(shelf.X, shelf.Y); }, Aqua));
        if (g.Site(a.SiteId)?.Tribute is not { Length: > 0 })
            menu.Add(new("品物を売る", "盗品や未払いの商品は取引できない。", () =>
            {
                var choices = P.Bag.Where(i => !Markets.Unpaid(i) && i.Kind != Kind.Blood).Select(i =>
                    new Row(i.Label + "    " + (i.Stolen ? "盗品" : $"{Society.Sale(i)}G"),
                        ItemText(i), () => Act(() => Society.Sell(g, a, i)), Hue(i)));
                Open($"{a.Name}    /    売る    /    {P.Gold} G", choices, () => Meet(a));
            }, Gold));
    }

    void ReturnMerchandise(Item item, int index)
    {
        var owner = g.Actors.Find(a => a.Id == item.ShopId);
        var choices = new List<Row>();
        if (owner != null && owner.Distance(P) == 1 && !Justice.Refuses(g, owner))
            choices.Add(new($"この品の代金を支払う    {Society.Cost(g, owner, item)}",
                $"{owner.DisplayName(g)}にこの品の代金を支払う。\n\n{ItemText(item)}", () => Act(() => Society.Pay(g, owner, item)), Gold));
        choices.Add(new("棚に戻す", "品物を元の棚に戻す。金貨は消費しない。\n\n" + ItemText(item),
            () => Act(() => Markets.Return(g, item)), Aqua));
        Open("[未払い] " + item.Label, choices, () => Pack(index));
    }
}
