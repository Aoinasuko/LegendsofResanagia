using System.Xml.Linq;

namespace Resanagia;

public partial class Item
{
    public string CatalystId = "";
    public int Charges, MaxCharges;
}

internal static class Wands
{
    public const string ChargeSpell = "魔力充填";
    sealed record Catalyst(MaterialDef Gem, int Charges, int Power);
    static Catalyst[] catalysts = [];
    static ItemDef[] designs = [];
    static int minimum, maximum, gemWeight, stock, chestChance;
    public static int Fee { get; private set; }

    public static void Load() => Read(XmlData.Root("Wands.xml", "Wands"));

    internal static void Read(XElement root)
    {
        root.Only("baseMin", "baseMax", "gemWeight", "fee", "stock", "chestChance");
        var gems = new List<Catalyst>();
        foreach (var e in root.Elements())
        {
            if (e.Name != "Catalyst" || e.HasElements || !string.IsNullOrWhiteSpace(e.Value))
                throw e.Error("触媒を Catalyst で指定してください。");
            e.Only("material", "charges", "power");
            string id = e.Required("material");
            if (!MaterialDefinitions.All.TryGetValue(id, out var material) || gems.Any(c => c.Gem == material))
                throw e.Error($"不明または重複した触媒の材質「{id}」です。");
            gems.Add(new(material, e.Number("charges", 0, 30), e.Number("power", 0, 20)));
        }
        if (gems.Count == 0) throw root.Error("触媒がありません。");
        int low = root.Number("baseMin", 2, 60);
        (minimum, maximum, gemWeight, Fee, stock, chestChance) = (low, root.Number("baseMax", low, 60),
            root.Number("gemWeight", 1, 10000), root.Number("fee", 1, 999),
            root.Number("stock", 1, 20), root.Number("chestChance", 0, 100));
        catalysts = gems.ToArray();
        designs = ItemDefinitions.All.Values.Where(d => d.Kind == Kind.Wand).ToArray();
    }

    static IEnumerable<Formula> Candidates(Game g) => Discipline.Spells(g).Where(f => SharedEffects.Allows(f, EffectSource.Wand));

    // Only use research already published in this world. The item retains the
    // formula it received, including its delivery, trigger and duration.
    public static Item Make(Game g, Random rng, int level = 1, ItemDef? design = null)
    {
        var pool = Candidates(g).ToArray();
        if (pool.Length == 0) throw new InvalidOperationException("この時代には杖に封じる呪文がまだありません。");
        var spell = pool[rng.Next(pool.Length)];
        var def = design ?? designs[rng.Next(designs.Length)];
        var shaft = def.Materials[rng.Next(def.Materials.Length)];
        var gem = catalysts[rng.Next(catalysts.Length)];
        var wand = def.Create(g, shaft);
        Mount(wand, gem);
        wand.Charges = wand.MaxCharges = rng.Next(minimum, maximum + 1) + gem.Charges;
        spell = Discipline.Inscription(g, spell, EffectSource.Wand, wand.Id);
        wand.Formula = spell;
        wand.Effect = spell.Name;
        wand.Year = g.Year;
        wand.Rarity = rng.Next(100) switch
        {
            < 50 => Rarity.Common,
            < 78 => Rarity.Uncommon,
            < 92 => Rarity.Rare,
            < 98 => Rarity.Epic,
            _ => Rarity.Legendary
        };
        wand.Power += gem.Power + (int)wand.Rarity;
        wand.Price = EffectPrices.Base(Kind.Wand, wand.Effect, spell, wand.Power, def.Price)
            + wand.MaxCharges * 2 + (wand.Power - def.Power) * 4;
        wand.Name = ItemNames.Named(g, wand, Loc.Label(def.Name));
        wand.Appearance = $"{gem.Gem.Name}を嵌めた{shaft.Name}の{def.Name}";
        wand.Recipe = $"{shaft.Name}の軸に{gem.Gem.Name}を嵌め、{spell.Year}年の術を刻む";
        ItemLevels.Apply(wand, level);
        return wand;
    }

    static void Mount(Item wand, Catalyst gem)
    {
        wand.CatalystId = gem.Gem.Id;
        wand.Weight += Math.Max(1, gemWeight * gem.Gem.WeightPercent / 100);
    }

    // Before year one there is no published spell to copy. Stamp this lost
    // spell on the wand itself so it cannot enter shops or research lists.
    internal static void EngraveAncient(Game g, Item wand)
    {
        var rng = ModApi.RandomFor(g, wand.WonderId, wand.Id, 0);
        var gem = catalysts[rng.Next(catalysts.Length)];
        Mount(wand, gem);
        wand.Power += 8 + gem.Power;
        var main = SharedEffects.Pick(rng, [Essence.Fire, Essence.Frost, Essence.Shock, Essence.HolyBurn, Essence.Vampire], EffectSource.Wand);
        var secondary = SharedEffects.Pick(rng, [Essence.Pain, Essence.Stun, Essence.Poison, Essence.Paralysis, Essence.Drain], EffectSource.Wand);
        var shape = rng.Next(2) == 0 ? Shape.光線 : Shape.発射物;
        var method = shape == Shape.光線 ? Delivery.光線 : Delivery.魔力波;
        var id = $"ancient-wand-{wand.Id}";
        var effects = SharedEffects.Stamp(g, id, [
            new(main, rng.Next(14, 21), 100, method),
            new(secondary, rng.Next(3, 8), rng.Next(5, 9) * 10, method)
        ]);
        wand.Effect = Loc.T(shape == Shape.光線 ? "Eternal.Ray" : "Eternal.Bolt", Loc.Label(Flora.Label(main)));
        wand.Formula = new(id, wand.Effect, 0, 0, "", "", effects, "", true, true, 0, rng.Next(8, 11), 0, shape);
    }

    public static void Stock(Game g, Actor mage, Random rng)
    {
        if (!Candidates(g).Any()) return;
        for (int j = 0; j < stock; j++) mage.Bag.Add(Make(g, rng, mage.Level));
    }

    public static void Treasure(Game g, Item chest)
    {
        if (chest.Contents.Count >= chest.Power || !Candidates(g).Any()) return;
        var rng = new Random(unchecked(g.Seed * 1201 + chest.Id * 653));
        if (rng.Next(100) >= chestChance) return;
        var wand = Make(g, rng);
        wand.Identified = rng.Next(4) == 0;
        chest.Contents.Add(wand);
    }

    public static string Describe(Item wand, Formula f) =>
        MountNotes(wand, f) + Discipline.Describe(f, wand.EffectivePower, fromWand: true);

    internal static string MountNotes(Item wand, Formula f) =>
        Wonders.InfiniteWand(wand)
        ? Loc.T("Eternal.Description", f.Name, wand.EffectivePower, Loc.Label(wand.Material),
            Loc.Label(MaterialDefinitions.All[wand.CatalystId].Name), Arcana.AimHint(f))
        :
        Loc.T("Text.Wands.Describe.01", wand.Charges, wand.MaxCharges, wand.EffectivePower, Loc.Label(wand.Material), Loc.Label(MaterialDefinitions.All[wand.CatalystId].Name)) +
        Loc.T("Text.Wands.Describe.02", Arcana.AimHint(f));

    public static bool NeedsCharge(Item i) => i is { Kind: Kind.Wand, Identified: true, Formula.Spell: true } &&
        !Wonders.InfiniteWand(i) && !Markets.Unpaid(i) && i.Charges < i.MaxCharges;

    public static int Recovery(Actor actor, int rank, bool fromItem = false) =>
        SpellAmplification.Strength(actor, ChargeSpell, Talents.Power(actor, ChargeSpell, rank), fromItem);

    public static int Price(Item wand) => (wand.MaxCharges - wand.Charges) * Fee;

    public static bool Recharge(Game g, Actor actor, Item wand, Item? scroll = null, Actor? mage = null)
    {
        bool player = actor == g.Player;
        bool Fail(string reason) { if (player) g.Log(reason); return false; }
        if (!actor.Alive || Sim.Immobilized(actor) || !actor.Bag.Contains(wand) || !NeedsCharge(wand))
            return Fail(Loc.T("Log.Wands.Recharge.01"));
        int amount = wand.MaxCharges - wand.Charges, loss = 0;
        if (mage != null)
        {
            if (!player || scroll != null || !mage.Alive || mage.Role != Role.Merchant || mage.Facility != Facility.Magic ||
                mage.Distance(actor) > 1 || mage.Hostile || mage.Detained || mage.Sleep > 0 || Justice.Refuses(g, mage) ||
                Doors.ShopClosed(g, mage) || Sim.Immobilized(mage)) return Fail(Loc.T("Log.Wands.Recharge.02"));
            int price = Price(wand);
            if (actor.Gold < price) return Fail(Loc.T("Log.Wands.Recharge.03", price));
            actor.Gold -= price;
            mage.Gold += price;
            g.Log(Loc.T("Log.Wands.Recharge.04", mage.DisplayName(g), price));
        }
        else
        {
            if (scroll == null)
            {
                if (!actor.Skills.Contains(ChargeSpell)) return Fail(Loc.T("Log.Wands.Recharge.05"));
                if (!SpellStock.Check(g, actor, ChargeSpell)) return false;
                int cost = Talents.Cost(actor, ChargeSpell);
                if (!Mana.CanPay(g, actor, cost)) return Fail(Loc.T("Log.Wands.Recharge.06", cost));
                loss = Mana.Reserve(g, actor, ChargeSpell, cost);
            }
            else if (scroll.Kind != Kind.Scroll || scroll.Effect != ChargeSpell || (!player && !scroll.Identified) ||
                scroll.WonderId.Length > 0 || Markets.Unpaid(scroll) || !actor.Bag.Remove(scroll)) return false;
            amount = Math.Min(amount, Recovery(actor, scroll?.Power ?? actor.SpellRanks.GetValueOrDefault(ChargeSpell, 1), scroll != null));
            Talents.TrainSpell(g, actor, ChargeSpell);
        }
        wand.Charges += amount;
        if (player || Sim.Witnessed(g, actor, actor))
            g.Log(Loc.T("Log.Wands.Recharge.08", (player ? Loc.T("Log.Wands.Recharge.07") : actor.DisplayName(g)), wand.Label, amount, wand.Charges, wand.MaxCharges));
        return Mana.Complete(g, loss);
    }
}
