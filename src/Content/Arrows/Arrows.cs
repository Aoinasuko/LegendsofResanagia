namespace Resanagia;

public partial class Actor
{
    public int QuiverId;
}

public partial class Item
{
    public int ArrowCount, CoatPower;
    public string Coating = "";
    // Weapons retain their own identity and provenance after the last coated hit.
    public int CoatHits;
    public Formula? CoatFormula;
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
        if (shafts.Count == 0 || ItemDefinitions.All.Values.Any(d => d.Kind == Kind.Potion && !FixedFormulas.Has(d.Effect) && !recipes.ContainsKey(d.Effect)))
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

    public static Item Make(Game g, int index, string attack = "")
    {
        var material = shafts[index % shafts.Count];
        var arrow = Arrow.Create(g, material);
        arrow.MaterialBonus = material.Attack;
        arrow.Power = Math.Max(1, Arrow.Power + material.Attack);
        arrow.ArrowCount = size;
        if (attack.Length != 0)
        {
            arrow.Coating = attack;
            arrow.CoatPower = arrow.Power;
        }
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
        Loc.T("Text.Arrows.Describe.01", arrow.ArrowCount, Inventory.Kg(arrow.Weight / arrow.ArrowCount)) +
        Loc.T("Text.Arrows.Describe.02", arrow.Power, arrow.MaterialBonus) +
        (arrow.Coating == "" ? Loc.T("Text.Arrows.Describe.03") :
            Loc.T("Text.Arrows.Describe.04", SharedEffects.SkillName(arrow.Coating), arrow.CoatPower));

    public static bool HasRecipe(Item vial) => vial.Kind == Kind.Potion && vial.Rarity != Rarity.Unique &&
        (vial.Formula is { Spell: false } f ? !Effect_Enhance.Targeted(f) : recipes.ContainsKey(vial.Effect));

    public static bool CanCoat(Item vial) => !Markets.Unpaid(vial) && HasRecipe(vial);

    public static bool CanReceive(Item target) => target.Coating.Length == 0 && !Markets.Unpaid(target) &&
        (target.Kind == Kind.Arrow && target.ArrowCount > 0 ||
         target.Kind == Kind.Weapon && target.Durability > 0 && !Gear.Bow(target));

    public static int CoatLimit(Actor user, Item weapon)
    {
        int level = Math.Clamp(Society.WeaponLevel(user, weapon.BaseId), 1, Society.MaxWeaponLevel);
        return 10 + 40 * (level - 1) / (Society.MaxWeaponLevel - 1);
    }

    public static Formula? AppliedFormula(Item target) =>
        target.Kind == Kind.Arrow ? target.Formula : target.CoatFormula;

    public static string CoatingName(string effect) => effect switch
    {
        "麻痺毒の矢" => Loc.T("Coat.Nerve"),
        "氷結" => Loc.T("ItemPage.Cold"),
        _ when ElementData.Names.Contains(effect) => Loc.Xml("Elements", effect, "name", effect),
        _ => Loc.Label(SharedEffects.SkillName(effect))
    };

    public static (string Effect, int Power) CoatRecipe(Item vial, Actor? user = null)
    {
        int bonus = user == null ? 0 : Talents.Coating(user);
        if (vial.Formula is { Spell: false } f) return (f.Name, Math.Max(1, vial.EffectivePower + bonus));
        var recipe = recipes[vial.Effect];
        return (recipe.Effect, Math.Max(1, vial.EffectivePower * recipe.Percent / 100 + bonus));
    }

    public static string Preview(Item vial, Actor? user = null)
    {
        var (effect, power) = CoatRecipe(vial, user);
        if (vial.Formula is { Spell: false } formula)
        {
            var doses = formula.Effects.Where(d => d.When is not (Trigger.滞在 or Trigger.吸入))
                .Select(d => Exposure.Description(d, power - formula.Effects[0].Power));
            return string.Join("\n", doses.DefaultIfEmpty(Loc.T("Coat.NoContact")));
        }
        return Loc.T("Text.Arrows.Preview.04", CoatingName(effect), (user == null ? Loc.T("Text.Arrows.Preview.02") : Loc.T("Text.Arrows.Preview.03")), power);
    }

    public static bool Coat(Game g, Item target, Item vial)
    {
        var p = g.Player;
        if (!p.Bag.Contains(vial) || !CanReceive(target) ||
            !p.Bag.Contains(target) && !Gear.Equipped(p).Contains(target)) return false;
        // A bottled liquid carries the essence chosen for this world.
        var liquid = Discipline.Contents(g, vial);
        (string Effect, int Power) recipe;
        if (liquid != null && PotionMixing.CanMix(g, vial))
            recipe = ("効能・" + SharedEffects.Key(liquid.Effect), Math.Max(1, liquid.Power + Talents.Coating(p)));
        else if (CanCoat(vial)) recipe = CoatRecipe(vial, p);
        else { g.Log(Loc.T("Coat.Invalid")); return false; }
        if (target.Kind == Kind.Arrow)
        {
            // Splitting a stack of identical bundles can cost an extra inventory slot.
            if (target.Rarity != Rarity.Unique)
            {
                var coated = target.MakeCopy(target.Id, true);
                (coated.Coating, coated.CoatPower) = recipe;
                if (!Society.CanCarry(p, [coated], [vial, target])) { g.Log(Inventory.Full); return false; }
            }
            target.Formula = vial.Formula;
            p.QuiverId = target.Id;
        }
        else
        {
            target.CoatFormula = vial.Formula;
            target.CoatHits = CoatLimit(p, target);
        }
        (target.Coating, target.CoatPower) = recipe;
        target.Stolen |= vial.Stolen;
        if (target.Kind == Kind.Arrow) Update(target);
        p.Bag.Remove(vial);
        ItemKnowledge.Learn(g, vial);
        if (ModHooks.Active) ModHooks.Coated(g, target, vial);
        Talents.Train(g, p, Talent.調合);
        Stats.Gain(g, p, Stat.器用, 6);
        Stats.Gain(g, p, Stat.知力, 4);
        g.Log(target.Kind == Kind.Arrow ? Loc.T("Log.Arrows.Coat.02", vial.Label, target.Label) :
            Loc.T("Coat.Done", target.Label, vial.Label, target.CoatHits));
        return true;
    }

    public static void Spend(Game g, Actor shooter, Item arrow)
    {
        if (--arrow.ArrowCount > 0) Update(arrow);
        else
        {
            shooter.Bag.Remove(arrow);
            if (shooter.QuiverId == arrow.Id) shooter.QuiverId = 0;
            if (shooter == g.Player) g.Log(Loc.T("Log.Arrows.Spend.01"));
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
