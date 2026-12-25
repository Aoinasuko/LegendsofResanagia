namespace Resanagia;

public partial class Actor
{
    public int QuiverId;
}

public partial class Item
{
    public int ArrowCount, CoatPower;
    public string Coating = "";
}

internal static class Arrows
{
    static int size;
    static readonly List<MaterialDef> shafts = [];
    static readonly Dictionary<string, (string Effect, int Percent)> recipes = [];
    static ItemDef Arrow => ItemDefinitions.All["arrow"];
    public static bool Oil(string effect) => effect is "火油" or "雷油" or "神経毒";
    public static void Load() => Load(XmlData.Root("Arrows.xml", "Arrows"));

    internal static void Load(System.Xml.Linq.XElement root)
    {
        root.Only("size");
        size = root.Number("size", 1, 99);
        shafts.Clear();
        recipes.Clear();
        foreach (var e in root.Elements())
        {
            if (e.HasElements) throw e.Error("矢の設定に子要素は使えません。");
            if (e.Name == "Shaft")
            {
                e.Only("material");
                var m = Arrow.Materials.FirstOrDefault(m => m.Id == e.Required("material"));
                if (m == null || shafts.Contains(m)) throw e.Error("矢に使えない材質か重複です。");
                shafts.Add(m);
            }
            else if (e.Name == "Coat")
            {
                e.Only("effect", "attack", "powerPercent");
                string attack = e.Required("attack"), effect = e.Required("effect");
                if ((!ElementData.Attacks.ContainsKey(attack) && !SharedEffects.Skill(attack, out _)) ||
                    !recipes.TryAdd(effect, (attack, e.Number("powerPercent", 1, 200))))
                    throw e.Error("未知の技か塗布の重複です。");
            }
            else throw e.Error("Shaft か Coat を指定してください。");
        }
        if (shafts.Count == 0 || ItemDefinitions.All.Values.Any(d => d.Kind == Kind.Potion && !recipes.ContainsKey(d.Effect)))
            throw root.Error("矢の材質と各薬の塗布効果が必要です。");
    }

    static void Update(Item arrow)
    {
        var material = MaterialDefinitions.All[arrow.MaterialId];
        arrow.Weight = Math.Max(1, Arrow.Weight * material.WeightPercent / 100) * arrow.ArrowCount;
        arrow.Price = (Arrow.Price + Math.Max(0, material.Attack)) * arrow.ArrowCount;
        arrow.Name = (arrow.Coating == "" ? "" : "〈" + SharedEffects.SkillName(arrow.Coating) + "〉") +
            material.Name + "の矢 " + arrow.ArrowCount + "本";
    }

    public static Item Make(Game g, int index)
    {
        var material = shafts[index % shafts.Count];
        var arrow = Arrow.Create(g, material);
        arrow.MaterialBonus = material.Attack;
        arrow.Power = Math.Max(1, Arrow.Power + material.Attack);
        arrow.ArrowCount = size;
        Update(arrow);
        return arrow;
    }

    public static void Stock(Game g, Actor smith)
    {
        for (int n = 0; n < shafts.Count; n++)
            if (!smith.Bag.Any(i => i.Kind == Kind.Arrow && i.MaterialId == shafts[n].Id))
                smith.Bag.Add(Make(g, n));
    }

    public static Item? Ready(Actor p) => p.Bag.Find(i => i.Id == p.QuiverId && i.Kind == Kind.Arrow &&
        i.ArrowCount > 0 && !Markets.Unpaid(i));

    public static string Describe(Item arrow) =>
        $"残り {arrow.ArrowCount} 本    1 本 {Inventory.Kg(arrow.Weight / arrow.ArrowCount)}\n" +
        $"命中時の威力 +{arrow.Power}    材質補正 {arrow.MaterialBonus:+0;-0;±0}\n" +
        (arrow.Coating == "" ? "未塗布    薬 1 本でこの束を加工できる。" :
            $"{SharedEffects.SkillName(arrow.Coating)}    追加威力 {arrow.CoatPower}") +
        "\n\n[Shift+O] で使う矢を選び、弓を装備して [O] で撃つ。外れても 1 本消費する。";

    public static bool CanCoat(Item vial) => vial.Kind == Kind.Potion && vial.Rarity != Rarity.Unique &&
        !Markets.Unpaid(vial) && (vial.Formula is { Spell: false } || recipes.ContainsKey(vial.Effect));

    static int Potency(Item vial, Actor? user) =>
        Math.Max(1, vial.Power * recipes[vial.Effect].Percent / 100 + (user == null ? 0 : Talents.Coating(user)));

    public static string Preview(Item vial, Actor? user = null)
    {
        if (vial.Formula is { Spell: false } formula)
            return "命中した相手の体内に入る。滞在効果は発動しない。\n" +
                Discipline.Describe(formula, Discipline.Bonus(vial) + (user == null ? 0 : Talents.Coating(user)));
        var recipe = recipes[vial.Effect];
        return $"{SharedEffects.SkillName(recipe.Effect)}   {(user == null ? "基礎" : "追加")}威力 {Potency(vial, user)}";
    }

    public static bool Coat(Game g, Item arrow, Item vial)
    {
        var p = g.Player;
        if (!p.Bag.Contains(vial) || !p.Bag.Contains(arrow) || Markets.Unpaid(arrow) ||
            arrow.Kind != Kind.Arrow || arrow.Coating.Length != 0) return false;
        if (!CanCoat(vial)) { g.Log("この薬は矢に塗れない。"); return false; }
        var coated = arrow.MakeCopy(arrow.Id, true);
        coated.Coating = vial.Formula?.Name ?? recipes[vial.Effect].Effect;
        coated.CoatPower = vial.Formula == null ? Potency(vial, p) : Math.Max(1, vial.Power + Talents.Coating(p));
        if (!Society.CanCarry(p, [coated], [vial, arrow])) { g.Log(Inventory.Full); return false; }
        arrow.Coating = coated.Coating;
        arrow.Formula = vial.Formula;
        arrow.CoatPower = coated.CoatPower;
        arrow.Stolen |= vial.Stolen;
        Update(arrow);
        p.Bag.Remove(vial);
        ItemKnowledge.Learn(g, vial);
        Talents.Train(g, p, Talent.調合);
        Stats.Gain(g, p, Stat.器用, 6);
        Stats.Gain(g, p, Stat.知力, 4);
        p.QuiverId = arrow.Id;
        g.Log($"{vial.Name}を塗った。{arrow.Name}を選択。");
        return true;
    }

    public static void Spend(Game g, Item arrow)
    {
        if (--arrow.ArrowCount > 0) Update(arrow);
        else
        {
            g.Player.Bag.Remove(arrow);
            g.Player.QuiverId = 0;
            g.Log("選んだ矢を撃ち尽くした。[Shift+O] で次の束を選ぼう。");
        }
    }
}

internal static class FieldGoods
{
    public static void Stock(Game g, Actor vendor)
    {
        foreach (var d in ItemDefinitions.All.Values.Where(d => d.Kind is Kind.Sign or Kind.Cage || Arrows.Oil(d.Effect)))
            if (!vendor.Bag.Any(i => i.BaseId == d.Id)) vendor.Bag.Add(ItemDefinitions.Supply(g, d.Id));
    }
}
