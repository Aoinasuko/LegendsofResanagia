namespace Resanagia;

public partial class Actor
{
    // Suppress just the ordinary corpse during the existing death transaction.
    internal bool UnderKnife;
}

internal static partial class Cooking
{
    public const string KnifeId = "butcherKnife";
    public static bool Knife(Item item) => item is { Kind: Kind.Tool, BaseId: KnifeId };
    public static bool ReadyKnife(Item item) => Knife(item) && Owned(item) && item.Durability > 0;

    static bool CanDress(Game g, Actor target) =>
        target != g.Player && target.Alive && target.HasVitality && target.Unconscious &&
        target.Distance(g.Player) == 1 && HasFlesh(target) && Sim.CanSee(g, target);

    public static IEnumerable<Actor> UnconsciousPrey(Game g) => g.Actors.Where(a => CanDress(g, a));

    public static bool Slaughter(Game g, Actor target, Item knife)
    {
        var p = g.Player;
        if (!p.Alive || Sim.Immobilized(p)) return false;
        if (!p.Bag.Contains(knife) || !ReadyKnife(knife)) return Fail(g, "使えると殺用ナイフを手荷物に入れておこう。");
        if (!g.Actors.Contains(target) || !CanDress(g, target)) return Fail(g, "解体できる意識不明の相手が隣にいない。");

        // Damage to the torso can destroy child slots. Use the state at confirmation.
        var parts = AnatomyRules.Harvest(target).Select(i => Sim.BodyPart(target, i)).ToArray();
        var flesh = Carcass(g, target);
        string name = target.DisplayName(g);
        target.UnderKnife = true;
        try
        {
            Sim.BodyHit(g, p, target, 1, target.Hp[1], "解体");
        }
        finally { target.UnderKnife = false; }
        if (target.Alive) return true;

        int dropped = 0;
        void Keep(Item item)
        {
            if (p.Alive && Society.CanCarry(p, [item])) p.Bag.Add(item);
            else { Society.DropAt(g, target, item); dropped++; }
        }
        var cut = Cut(g, flesh);
        Keep(cut);
        foreach (string part in parts)
        {
            var organ = Create(g, "organ");
            organ.BaseId += "-" + flesh.Source + "-" + part;
            organ.Name = organ.Appearance = flesh.Source + "の" + part;
            organ.Serving = flesh with { Type = "肉", Nutrition = organ.Serving!.Nutrition };
            Keep(organ);
        }
        g.Log($"{name}を解体した。{cut.Name} 1 点、内臓 {parts.Length} 点。");
        if (dropped > 0) g.Log($"持ちきれない {dropped} 点は解体した場所に残った。");
        return true;
    }
}
