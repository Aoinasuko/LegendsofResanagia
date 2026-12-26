namespace Resanagia;

public partial class Actor
{
    public HashSet<string> Blueprints = [];
}

internal static class Smithing
{
    public static void Stock(Game g, Actor merchant, Random rng)
    {
        void Add(WorkshopPart part, int amount)
        {
            for (int n = 0; n < amount; n++) merchant.Bag.Add(part.Create(g));
        }
        foreach (var bench in Workshop.Benches.Values.Where(b => b.Shops![0] == merchant.Facility))
            Add(bench, 1);
        if (Workshop.Deliveries.TryGetValue(merchant.Facility, out var delivery))
            foreach (var cost in delivery) Add(cost.Part, cost.Amount);
        if (merchant.Facility == Facility.Smith)
            foreach (var group in Workshop.Rotating) Add(group[rng.Next(group.Length)], 4);
    }

    public static bool IsBench(Item i) => i.Kind == Kind.Tool && i.BaseId.StartsWith("bench-") &&
        Workshop.Benches.ContainsKey(i.BaseId[6..]);

    internal static bool Working(Actor a) => Markets.Fixed(a) && a.Alive && !a.Hostile && !a.Detained &&
        a.Sleep == 0 && !Detention.Vulnerable(a);

    public static bool Available(Game g, WorkshopPart bench)
    {
        var p = g.Player;
        string id = bench.BaseId;
        return g.Furnishings.Values.Any(f => f.PlanId == id && Workstations.CanUse(g, f)) ||
            g.Ground.Any(i => p.Distance(i.X, i.Y, i.Z) <= 1 && i.BaseId == id && IsBench(i) &&
                !Markets.Unpaid(i) && i.Durability > 0);
    }

    public static bool Teacher(Game g, Actor a) => Working(a) && !Doors.ShopClosed(g, a) && !Justice.Refuses(g, a) && a.Distance(g.Player) <= 1 &&
        a.Facility is Facility.Smith or Facility.Magic or Facility.Market && g.Actors.Contains(a);

    public static IEnumerable<Item> Patterns(Game g, Kind kind) =>
        g.Catalog.Where(i => i.Kind == kind && i.Rarity != Rarity.Unique && i.Year <= g.Year)
            .OrderBy(i => i.Year).DistinctBy(i => i.BaseId);

    public static bool Knows(Actor p, CraftPlan plan) => p.Blueprints.Contains(plan.Lesson) ||
        p.Skills.Contains(plan.Spell) && !SpellKnowledge.Unknown(p, plan.Spell);

    public static bool Teaches(Actor a, CraftPlan plan) => plan.Teachers.Contains(a.Facility) &&
        (!plan.Binding || a.SpellRanks.ContainsKey(plan.Spell));

    public static bool Learn(Game g, Actor a, string id)
    {
        if (!Teacher(g, a) || !g.Player.Alive) return false;
        string lesson = id, name;
        if (Discipline.Plan(g, id) is { } plan)
        {
            if (!Teaches(a, plan) || Knows(g.Player, plan)) return false;
            lesson = plan.Lesson;
            name = plan.Binding ? plan.Spell + "の写し方" : plan.Name + "の製法";
        }
        else
        {
            if (a.Facility != Facility.Smith || !g.Catalog.Any(i => i.BaseId == id &&
                i.Kind is Kind.Weapon or Kind.Armor && i.Year <= g.Year && i.Rarity != Rarity.Unique)) return false;
            name = ItemDefinitions.All[id].Name + "の製法";
        }
        if (!g.Player.Blueprints.Add(lesson)) return false;
        g.Log(Loc.T("Log.Smithing.Learn.01", a.DisplayName(g), name));
        return true;
    }

    public static (int Min, int Max) Range(int skill)
    {
        int min = 1 + 2 * (Math.Clamp(skill, 1, 99) - 1);
        return (min, Math.Min(ItemLevels.MaxLevel, min + 5));
    }

    public static Rarity Quality(int level, int roll)
    {
        int n = level - 1;
        return roll < 1 + 2 * n ? Rarity.Legendary : roll < 10 + 5 * n ? Rarity.Epic :
               roll < 50 + 7 * n ? Rarity.Rare : roll < 200 + 8 * n ? Rarity.Uncommon : Rarity.Common;
    }

    public static int Units(ItemDef def) => def.Weight < 1000 ? 2 : def.Weight < 2400 ? 3 : 4;

    public static IEnumerable<Item> Supply(Actor p, WorkshopPart part) =>
        p.Bag.Where(i => (part.Id.StartsWith("plant-")
            ? i.Kind == Kind.Food && i.BaseId == part.Id && i.PlantId == part.Id[6..]
            : i.Kind == Kind.Resource && i.BaseId == "stock-" + part.Id) && i.Identified && !i.Spoiled &&
            !Markets.Unpaid(i) && i.Rarity != Rarity.Unique).OrderBy(i => i.Stolen);

    static bool Fail(Game g, string reason) { g.Log(reason); return false; }

    // Verify all costs against the pre-action bag. Use a preview to check the
    // resulting slot count before spending an ID, rolling quality or training.
    static bool Make(Game g, WorkshopPart bench, PartCost[] costs, Talent skill, Item preview, Func<Item> produce,
        CraftPlan? recipe = null)
    {
        var p = g.Player;
        if (!p.Alive || !Available(g, bench)) return Fail(g, Loc.T("Log.Smithing.Make.01", bench.Name));
        List<Item> inputs = [];
        foreach (var cost in costs)
        {
            var pieces = cost.Supply(p).Take(cost.Amount).ToList();
            if (pieces.Count != cost.Amount) return Fail(g, Loc.T("Log.Smithing.Make.02", cost.Label));
            inputs.AddRange(pieces);
        }
        int count = recipe?.Count ?? 1;
        bool stolen = inputs.Any(i => i.Stolen);
        preview.Stolen = stolen;
        // Each container, sign and cage needs an independent slot, even in a batch.
        IEnumerable<Item> draft = count == 1 ? [preview] :
            Enumerable.Range(0, count).Select(_ => preview.MakeCopy(0, preview.Identified));
        if (!Society.CanCarry(p, draft, inputs)) return Fail(g, Inventory.Full);
        var products = new Item[count];
        for (int n = 0; n < count; n++)
        {
            products[n] = produce();
            products[n].Stolen = stolen;
            products[n].WorkshopName = g.Site(g.At(p.X, p.Y, p.Z).SiteId)?.Name ?? g.Name;
            products[n].WorkshopStory = Loc.T("ItemPage.Maker", p.Name, bench.Name);
        }
        foreach (var i in inputs) p.Bag.Remove(i);
        foreach (var product in products) p.ReceiveItem(product);
        var output = products[0];
        if (recipe?.Behavior is { } hook) WorldMod.Notify(g, hook, () => hook.OnProduced(g, p, inputs, products));
        if (recipe == null && MaterialDefinitions.Of(output)?.Behavior is { } mat)
            WorldMod.Notify(g, mat, () => mat.OnForged(g, p, output));
        Talents.Train(g, p, skill);
        Stats.Gain(g, p, skill switch
        {
            Talent.武器鍛冶 => Stat.筋力,
            Talent.防具鍛冶 or Talent.道具製作 => Stat.器用,
            Talent.製本 => Stat.魔力,
            _ => Stat.知力
        }, 5);
        g.Log(Loc.T("Log.Smithing.Make.03", skill, output.Label + (count > 1 ? $" × {count}" : ""), output.Level));
        return true;
    }

    public static bool Forge(Game g, Item pattern, MaterialDef mat)
    {
        var p = g.Player;
        if (pattern.Kind is not (Kind.Weapon or Kind.Armor) || !Patterns(g, pattern.Kind).Contains(pattern) ||
            !p.Blueprints.Contains(pattern.BaseId)) return Fail(g, Loc.T("Log.Smithing.Forge.01"));
        var def = ItemDefinitions.All[pattern.BaseId];
        if (!def.Materials.Contains(mat)) return Fail(g, Loc.T("Log.Smithing.Forge.02"));
        var part = Workshop.Parts[mat.Id];
        var skill = def.Kind == Kind.Weapon ? Talent.武器鍛冶 : Talent.防具鍛冶;
        int level = Talents.Level(p, skill);
        var range = Range(level);
        return Make(g, Workshop.Benches[part.Bench], [new(part, Units(def))], skill, new Item { Kind = def.Kind }, () =>
        {
            var i = def.Create(g, mat);
            i.Name = ItemNames.Named(g, i, def.FullName(mat, g.Roll(3)));
            i.Year = g.Year;
            i.Recipe = Loc.T("Items.Smith", p.Name, pattern.Year, pattern.Label, Loc.Label(mat.Name));
            i.Rarity = Quality(level, g.Roll(1000));
            int quality = (int)i.Rarity * (def.Kind == Kind.Weapon ? 2 : 1) + g.Roll(2);
            i.Power = Society.GearPower(def, mat, quality);
            Gear.Enchant(g, i);
            ItemLevels.Apply(i, g.Roll(range.Min, range.Max + 1));
            i.Price += (int)i.Rarity * 6 + i.Level / 5;
            return i;
        });
    }

    public static bool Salvageable(Item i) => i.Kind is Kind.Weapon or Kind.Armor &&
        i.Identified && !Markets.Unpaid(i) && i.Rarity != Rarity.Unique &&
        ItemDefinitions.All.ContainsKey(i.BaseId) && Workshop.Parts.GetValueOrDefault(i.MaterialId)?.Bench is { Length: > 0 };

    public static int Yield(Item i) => i.Durability <= 0 ? 1 : Units(ItemDefinitions.All[i.BaseId]) - 1;

    public static bool Salvage(Game g, Item i)
    {
        var p = g.Player;
        if (!p.Alive || !p.Bag.Contains(i) || !Salvageable(i)) return false;
        var part = Workshop.Parts[i.MaterialId];
        var bench = Workshop.Benches[part.Bench];
        if (!Available(g, bench)) return Fail(g, Loc.T("Log.Smithing.Salvage.01", bench.Name));
        p.Bag.Remove(i); // equipment always frees a full slot
        for (int n = 0; n < Yield(i); ++n)
        {
            var material = part.Create(g);
            material.Stolen = i.Stolen;
            p.ReceiveItem(material);
        }
        g.Log(Loc.T("Log.Smithing.Salvage.02", i.Label, part.Name, Yield(i)));
        return true;
    }

    public static Item Product(Actor maker, CraftPlan plan, int year)
    {
        int skill = Talents.Level(maker, plan.Skill);
        Item item;
        if (plan.Binding)
        {
            int known = SpellKnowledge.Unknown(maker, plan.Spell) ? 1 : maker.SpellRanks.GetValueOrDefault(plan.Spell, 1);
            int rank = Math.Max(known, 1 + (skill - 1) / 12);
            item = Spellcraft.Inscribe(plan.Spell, plan.Kind, rank, year, formula: plan.Research);
        }
        else if (plan.Research is { } medicine)
            item = Discipline.Potion(medicine, year, (skill - 1) / 6);
        else
        {
            var def = ItemDefinitions.All[plan.Output];
            item = def.Create(0, def.Materials.Single());
            item.Name = item.Appearance = plan.Name;
            item.Power = plan.Power ?? def.Power;
            item.Power += item.Kind switch
            {
                Kind.Potion when item.Effect != "変異" => (skill - 1) / 6,
                Kind.Container => (skill - 1) / 10,
                Kind.Torch => 3 * (skill - 1),
                _ => 0
            };
            if (item.Kind == Kind.Potion)
                item.Price = EffectPrices.Base(item.Kind, item.Effect, item.Formula, item.Power, def.Price);
        }
        item.Year = year;
        item.Level = Range(skill).Min;
        item.Recipe = $"{maker.Name}の{plan.Skill}・{plan.Name}";
        if (plan.Research is { } research)
            item.Recipe += $"  {research.Year}年の研究" + (plan.Binding ? "" : "  " + string.Join(" ＋ ", plan.Costs.Select(c => c.Part.Name)));
        return item;
    }

    public static bool Craft(Game g, string id)
    {
        if (Discipline.Plan(g, id) is not { } plan || !Knows(g.Player, plan))
            return Fail(g, Loc.T("Log.Smithing.Craft.01"));
        if (Talents.Level(g.Player, plan.Skill) < plan.RequiredLevel)
            return Fail(g, Loc.T("Extension.NeedSkill", plan.Skill, plan.RequiredLevel));
        Item Draft()
        {
            var item = Product(g.Player, plan, g.Year);
            if (item.Kind == Kind.Container) item.BuilderId = g.Player.Id;
            return item;
        }
        return Make(g, plan.Bench, plan.Costs, plan.Skill, Draft(), () => ItemDefinitions.Materialize(g, Draft()), plan);
    }
}
