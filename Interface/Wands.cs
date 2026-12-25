using static Resanagia.Ink;

namespace Resanagia;

internal sealed partial class Adventure
{
    void WandActions(Item wand, int index, string details, List<Row> actions)
    {
        void Back() => ItemMenu(wand, index);
        bool ready = wand.Charges > 0;
        actions.Add(new($"魔法杖を振る    残り {wand.Charges} / {wand.MaxCharges} 回",
            (ready ? "照準を決め、[Enter] で発動。外れても１回消費する。" :
                "魔力切れ。魔法店の魔術師か、魔力充填の術や巻物で補充しよう。") + "\n\n" + details,
            ready ? () => AimSpell(wand.Formula!, wand, Back) : null, ready ? Aqua : Dim));
        if (Wands.NeedsCharge(wand) && KnowsSpell(Wands.ChargeSpell))
        {
            bool canCharge = CanCast(Wands.ChargeSpell);
            actions.Add(new($"魔力充填    {StockLabel(Wands.ChargeSpell)}   {CastPrice(Talents.Cost(P, Wands.ChargeSpell))}",
                StockNotes(Wands.ChargeSpell) + ChargeNotes(wand),
                canCharge ? () => ConfirmCastCost(Wands.ChargeSpell, () => Act(() => Wands.Recharge(g, P, wand)), Back) : null,
                canCharge ? Moss : Dim));
        }
    }

    void MageCharge(Actor mage, List<Row> menu) =>
        menu.Add(new("魔法杖の充填を頼む",
            $"空いた回数に応じて 1 回につき {Wands.Fee} G で全回復する。\n\n手持ち    {P.Gold} G\n鑑定し、会計を済ませた杖を荷物に入れよう。",
            () => ChargeMenu(() => Meet(mage), mage: mage), Aqua));

    int Restored(Item wand, Item? scroll, Actor? mage)
    {
        int missing = wand.MaxCharges - wand.Charges;
        return mage != null ? missing : Math.Min(missing, Wands.Recovery(P,
            scroll?.Power ?? P.SpellRanks.GetValueOrDefault(Wands.ChargeSpell, 1)));
    }

    string ChargeNotes(Item wand, Item? scroll = null, Actor? mage = null)
    {
        int after = wand.Charges + Restored(wand, scroll, mage);
        string cost = mage != null ? $"代金 {Wands.Price(wand)} G    所持 {P.Gold} G" :
            scroll != null ? "魔力充填の巻物を１枚消費する。" : $"消費 {CastPrice(Talents.Cost(P, Wands.ChargeSpell))}    現在 {P.Mp} MP";
        return $"残り {wand.Charges} → {after} / {wand.MaxCharges} 回\n{cost}\n\n{ItemText(wand)}";
    }

    void ChargeMenu(Action cancel, Item? scroll = null, Actor? mage = null)
    {
        string method = mage != null ? "魔術師" : scroll != null ? "巻物" : "呪文";
        var options = P.Bag.Where(Wands.NeedsCharge).Select(w =>
            new Row($"{w.Charges}/{w.MaxCharges}    {w.Label}" + (mage != null ? $"   {Wands.Price(w)} G" : ""),
                ChargeNotes(w, scroll, mage), () => Act(() => Wands.Recharge(g, P, w, scroll, mage)), Hue(w))).ToList();
        if (options.Count == 0)
            options.Add(new("充填できる魔法杖がない", "残り回数の減った、鑑定・会計済みの魔法杖を荷物に入れよう。", cancel));
        Open($"魔力充填    /    {method}    /    魔法杖を選ぶ", options, cancel);
    }
}
