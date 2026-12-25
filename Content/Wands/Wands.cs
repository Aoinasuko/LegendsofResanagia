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

    // Only use research already published in this world. The item retains the
    // formula it received, including its delivery, trigger and duration.
    public static Item Make(Game g, Random rng, int level = 1, ItemDef? design = null)
    {
        var pool = Discipline.Spells(g).ToArray();
        if (pool.Length == 0) throw new InvalidOperationException("この時代には杖に封じる呪文がまだありません。");
        var spell = pool[rng.Next(pool.Length)];
        var def = design ?? designs[rng.Next(designs.Length)];
        var shaft = def.Materials[rng.Next(def.Materials.Length)];
        var gem = catalysts[rng.Next(catalysts.Length)];
        var wand = def.Create(g, shaft);
        wand.CatalystId = gem.Gem.Id;
        wand.Charges = wand.MaxCharges = rng.Next(minimum, maximum + 1) + gem.Charges;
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
        wand.Price += wand.MaxCharges * 2 + (wand.Power - def.Power) * 4;
        wand.Weight += Math.Max(1, gemWeight * gem.Gem.WeightPercent / 100);
        wand.Name = ItemNames.Named(g, wand, Loc.Label(def.Name));
        wand.Appearance = $"{gem.Gem.Name}を嵌めた{shaft.Name}の{def.Name}";
        wand.Recipe = $"{shaft.Name}の軸に{gem.Gem.Name}を嵌め、{spell.Year}年の術を刻む";
        ItemLevels.Apply(wand, level);
        return wand;
    }

    public static void Stock(Game g, Actor mage, Random rng)
    {
        if (!Discipline.Spells(g).Any()) return;
        for (int j = 0; j < stock; j++) mage.Bag.Add(Make(g, rng, mage.Level));
    }

    public static void Treasure(Game g, Item chest)
    {
        if (chest.Contents.Count >= chest.Power || !Discipline.Spells(g).Any()) return;
        var rng = new Random(unchecked(g.Seed * 1201 + chest.Id * 653));
        if (rng.Next(100) >= chestChance) return;
        var wand = Make(g, rng);
        wand.Identified = rng.Next(4) == 0;
        chest.Contents.Add(wand);
    }

    public static string Describe(Item wand, Formula f) =>
        Loc.T("Text.Wands.Describe.01", wand.Charges, wand.MaxCharges, wand.Power, Loc.Label(wand.Material), Loc.Label(MaterialDefinitions.All[wand.CatalystId].Name)) +
        Loc.T("Text.Wands.Describe.02", Arcana.AimHint(f)) +
        Discipline.Describe(f, wand.Power, fromWand: true);

    public static bool NeedsCharge(Item i) => i is { Kind: Kind.Wand, Identified: true, Formula.Spell: true } &&
        !Markets.Unpaid(i) && i.Charges < i.MaxCharges;

    public static int Recovery(Actor actor, int rank) => 1 + Talents.Power(actor, ChargeSpell, rank);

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
                Sim.Immobilized(mage)) return Fail(Loc.T("Log.Wands.Recharge.02"));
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
            amount = Math.Min(amount, Recovery(actor, scroll?.Power ?? actor.SpellRanks.GetValueOrDefault(ChargeSpell, 1)));
            Talents.TrainSpell(g, actor, ChargeSpell);
        }
        wand.Charges += amount;
        if (player || Sim.Witnessed(g, actor, actor))
            g.Log(Loc.T("Log.Wands.Recharge.08", (player ? Loc.T("Log.Wands.Recharge.07") : actor.DisplayName(g)), wand.Name, amount, wand.Charges, wand.MaxCharges));
        return Mana.Complete(g, loss);
    }
}
