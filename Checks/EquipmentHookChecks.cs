namespace Resanagia;

internal static class EquipmentHookChecks
{
    sealed class Probe : Item_Behavior
    {
        public readonly List<(Actor Owner, Item Item, WearSlot Slot, bool Equipped)> Calls = [];
        public readonly List<(Item? Head, Item? Body)> Seen = [];
        void Note(Actor owner, Item item, WearSlot slot, bool equip)
        {
            Calls.Add((owner, item, slot, equip));
            Seen.Add((Gear.At(owner, WearSlot.Head), Gear.At(owner, WearSlot.Body)));
        }
        public override void OnEquipped(Game game, Actor wearer, Item item, WearSlot slot) => Note(wearer, item, slot, true);
        public override void OnUnequipped(Game game, Actor wearer, Item item, WearSlot slot) => Note(wearer, item, slot, false);
    }

    static void Check(bool condition, string reason)
    {
        if (!condition) throw new InvalidOperationException("装備通知 / " + reason);
    }

    public static void Run()
    {
        var definitions = (IDictionary<string, ItemDef>)ItemDefinitions.All;
        var originals = new[] { definitions["armor"], definitions["helmet"], definitions["bow"] };
        var probe = new Probe();
        var g = AnatomyChecks.Field();
        var p = g.Player;
        Item Make(string id)
        {
            var def = definitions[id];
            var item = def.Create(g, def.Materials[0]);
            item.Identified = true;
            return item;
        }
        try
        {
            foreach (var def in originals) definitions[def.Id] = def with { Behavior = probe };
            SharingChecks.Clearing(g);
            var rack = SharingChecks.Rack(g);
            var helm = Make("helmet");
            var suit = Make("armor");
            var nextHelm = Make("helmet");
            var nextSuit = Make("armor");
            Gear.Set(p, WearSlot.Head, helm);
            Gear.Set(p, WearSlot.Body, suit);
            rack.Suits[WearSlot.Head] = nextHelm;
            rack.Suits[WearSlot.Body] = nextSuit;
            nextSuit.Durability = 0;
            Check(!Construction.Swap(g, rack) && probe.Calls.Count == 0, "一括交換の失敗では通知しない");
            nextSuit.Durability = 100;
            Check(Construction.Swap(g, rack) && probe.Calls.SequenceEqual([
                (p, helm, WearSlot.Head, false), (p, suit, WearSlot.Body, false),
                (p, nextHelm, WearSlot.Head, true), (p, nextSuit, WearSlot.Body, true)]) &&
                probe.Seen.All(pair => pair == (nextHelm, nextSuit)), "一括交換の確定後、解除をすべて先に通知");
            probe.Calls.Clear();
            var ally = new Actor { Id = g.Id(), Role = Role.Resident, X = p.X + 1, Y = p.Y,
                Species = "人間", Age = "28", Wits = Intellect.人間並み, Companion = true };
            var weaker = Make("armor");
            weaker.Power = suit.Power - 1;
            Gear.Set(ally, WearSlot.Body, weaker);
            rack.Shared = true;
            Check(Sharing.Take(g, ally, new(rack.X, rack.Y, rack.Z, null, rack), suit) &&
                probe.Calls.SequenceEqual([(ally, weaker, WearSlot.Body, false), (ally, suit, WearSlot.Body, true)]),
                "共有収納から仲間が着替え");
            probe.Calls.Clear();
            var bow = Make("bow");
            Gear.Set(p, WearSlot.MainHand, bow);
            BodyEffects.Apply(g, p, Essence.Disarm, 1, null, false, 1);
            Check(probe.Calls.SequenceEqual([(p, bow, WearSlot.MainHand, false)]), "武装解除");
            probe.Calls.Clear();
            var spare = Make("bow");
            Gear.Set(p, WearSlot.MainHand, spare);
            int hand = AnatomyRules.Index(p, BodySlot.LeftHand);
            Sim.BodyHit(g, null, p, hand, p.Hp[hand], "斬撃", "切傷");
            Check(probe.Calls.SequenceEqual([(p, spare, WearSlot.MainHand, false)]), "片手を失い弓を落とす");
        }
        finally
        {
            foreach (var def in originals) definitions[def.Id] = def;
        }
    }
}
