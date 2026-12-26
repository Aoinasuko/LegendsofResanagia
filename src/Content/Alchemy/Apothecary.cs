namespace Resanagia;

internal static partial class Discipline
{
    public static Plant Herb(Game g, Formula f) => g.Plants.First(p => p.Id == f.PlantId);
    public static Liquid Medium(Game g, Formula f) => g.Liquids.First(l => l.Id == f.LiquidId);
    public static string Materials(Game g, Formula f) => $"{Herb(g, f).Name} ＋ {Medium(g, f).Name}";

    static WorkshopPart Reagent(Liquid liquid) => liquid.Id == "water" ? Workshop.Parts["water"] :
        new(liquid.Id, liquid.Name, MaterialDefinitions.All["water"], 180, 2 + liquid.Power / 2);

    // Generate recipe views for this world only. Never write to the XML
    // dictionaries: the next world or a save from another seed may be open.
    public static IEnumerable<CraftPlan> Plans(Game g, Kind? filter = null)
    {
        foreach (var plan in Workshop.Plans.Values)
            if (filter == null || plan.Kind == filter) yield return plan;
        if (filter == null || filter == Kind.Potion)
        {
            var writings = Spells(g).ToLookup(f => (f.PlantId, f.LiquidId));
            foreach (var f in Potions(g))
            {
                var plant = Herb(g, f);
                var raw = new WorkshopPart("plant-" + plant.Id, plant.Name, MaterialDefinitions.All["raw"], 60, 2);
                var related = writings[(f.PlantId, f.LiquidId)];
                var learned = related.FirstOrDefault(s => g.Player.Skills.Contains(s.Name) && !SpellKnowledge.Unknown(g.Player, s.Name));
                string spell = (learned ?? related.FirstOrDefault())?.Name ?? "";
                yield return new(f.Id, f.Name, Talent.製薬, Workshop.Benches["lab"],
                    [new(raw, 1), new(Reagent(Medium(g, f)), 1)], [Facility.Magic, Facility.Market],
                    spell, Kind.Potion, Research: f);
            }
        }
        foreach (var binding in Workshop.Plans.Values.Where(p => p.Binding && (filter == null || p.Kind == filter)).DistinctBy(p => p.Kind))
            foreach (var f in Spells(g).Where(f => binding.Kind != Kind.Scroll || SharedEffects.Allows(f, EffectSource.Scroll)))
                yield return binding with
                {
                    Id = binding.Kind + "-" + f.Name,
                    Name = f.Name + (binding.Kind == Kind.Book ? "の魔法書" : "の巻物"),
                    Spell = f.Name,
                    Research = f
                };
    }

    public static CraftPlan? Plan(Game g, string id) => Workshop.Plans.GetValueOrDefault(id) ??
        Plans(g, id.StartsWith("Book-") ? Kind.Book : id.StartsWith("Scroll-") ? Kind.Scroll : Kind.Potion)
        .FirstOrDefault(p => p.Id == id);

    public static Item Potion(Formula f, int year, int bonus, int id = 0)
    {
        var def = ItemDefinitions.All.Values.First(d => d.Kind == Kind.Potion && d.Effect == "治癒");
        var i = def.Create(id, def.Materials[0]);
        i.Formula = f;
        i.Effect = i.Name = f.Name;
        i.Appearance = Colours[f.Year % Colours.Length] + "の小瓶";
        i.Year = year;
        i.Power = Math.Clamp(f.Effects[0].Power + bonus, 1, 35);
        i.Price = EffectPrices.Base(i.Kind, i.Effect, f, i.Power, 4 + i.Power + 2 * f.Effects.Length);
        i.Recipe = $"第{f.Year}年の処方「{f.Name}」";
        return i;
    }

    public static int Bonus(Item i) => i.EffectivePower - i.Formula!.Effects[0].Power;

    // Keep one traditional sample of each base design for basic services.
    // All subsequent magical workshop products come from prior local research.
    public static void Imprint(Game g, Item item, string school)
    {
        if (item.Formula != null || item.Kind is not (Kind.Potion or Kind.Book or Kind.Scroll) ||
            !g.Catalog.Any(i => i.BaseId == item.BaseId)) return;
        var source = item.Kind switch { Kind.Scroll => EffectSource.Scroll, Kind.Book => EffectSource.Spell, _ => EffectSource.Potion };
        var available = g.Formulas.Where(f => f.Year <= item.Year && f.Spell == (item.Kind != Kind.Potion) &&
            SharedEffects.Allows(f, source));
        var formula = available.LastOrDefault(f => g.Site(f.SiteId)?.Name == school) ?? available.LastOrDefault();
        if (formula == null) return;
        if (item.Kind == Kind.Scroll) formula = Inscription(g, formula, source, item.Id);
        item.Formula = formula;
        item.Effect = formula.Name;
        item.Name = ItemNames.Named(g, item, Loc.T("Items.Formula." + item.Kind));
        item.Recipe = $"{formula.Year}年の{g.Site(formula.SiteId)?.Name}に伝わる{Materials(g, formula)}の研究";
        if (item.Kind == Kind.Potion)
            item.Power = formula.Effects[0].Power + (int)item.Rarity * 2;
    }

    public static Item Bottle(Game g, Liquid liquid)
    {
        var i = Reagent(liquid).Create(g);
        i.Effect = $"調薬の原料。飲用時は{Flora.Amount(liquid.Effect, liquid.Power)}。\n採取場所    {liquid.Source}";
        return i;
    }

    public static Liquid? Contents(Game g, Item item) => item.Kind == Kind.Resource ?
        g.Liquids.Find(l => item.BaseId == "stock-" + l.Id) : null;

    public static bool Drink(Game g, Item item)
    {
        if (Contents(g, item) is not { } liquid || !item.Identified || Markets.Unpaid(item) ||
            item.Rarity == Rarity.Unique || !g.Player.Bag.Remove(item)) return false;
        return Drink(g, liquid);
    }

    static bool Drink(Game g, Liquid liquid)
    {
        g.Log(Loc.T("Log.Apothecary.Drink.01", liquid.Name));
        Flora.Apply(g, g.Player, liquid.Effect, liquid.Power, g.Player);
        return true;
    }

    public static void Stock(Game g, Actor merchant, Random rng)
    {
        if (merchant.Facility is not (Facility.Market or Facility.Magic) || g.Formulas.Count == 0) return;
        var drugs = Potions(g).ToArray();
        if (drugs.Length == 0) return;
        // An easy-to-grow first recipe, a local discovery and travelling stock.
        var travelling = drugs.OrderByDescending(f => merchant.Facility == Facility.Magic && Effect_Enhance.Targeted(f))
            .ThenBy(_ => rng.Next()).Take(3);
        var featured = drugs.Where(f => f.SiteId == merchant.SiteId).TakeLast(2)
            .Concat(travelling).Prepend(drugs[0]).DistinctBy(f => f.Id);
        foreach (var f in featured)
        {
            var vial = Potion(f, g.Year, 0);
            vial.Recipe = $"{f.Year}年  {g.Site(f.SiteId)?.Name}    {Materials(g, f)}";
            merchant.Bag.Add(ItemDefinitions.Materialize(g, vial));
            var herb = Herb(g, f);
            if (!merchant.Bag.Any(i => i.Kind == Kind.Seed && i.PlantId == herb.Id))
                merchant.Bag.Add(Flora.Seed(g, herb));
            if (merchant.Facility == Facility.Magic || f == drugs[0]) merchant.Bag.Add(Flora.Harvest(g, herb));
        }
        foreach (var liquid in g.Liquids.Where(l => l.Id != "water")) merchant.Bag.Add(Bottle(g, liquid));
    }

    public sealed record SourceSpot(Liquid Liquid, int X, int Y, int Z);
    public static IEnumerable<SourceSpot> Nearby(Game g)
    {
        var p = g.Player;
        for (int y = p.Y - 1; y <= p.Y + 1; ++y)
            for (int x = p.X - 1; x <= p.X + 1; ++x)
            {
                if (!Society.CanReachGround(g, x, y, p.Z) || g.Regrows.GetValueOrDefault(Game.Index(x, y, p.Z)) > g.Turn) continue;
                var tile = g.At(x, y, p.Z);
                string place = tile.Terrain switch
                {
                    Terrain.Water => "川",
                    Terrain.Oasis => "オアシス",
                    Terrain.Fall => "滝",
                    Terrain.Sea => "海",
                    Terrain.Grass when g.Minute is >= 240 and < 600 => "草地",
                    Terrain.Tree => "木",
                    Terrain.Rock or Terrain.Ground when tile.Biome == Biome.Volcano => "火山",
                    _ => ""
                };
                foreach (var liquid in g.Liquids.Where(l => l.Source == place))
                    yield return new(liquid, x, y, p.Z);
            }
    }

    static void TakeSample(Game g, SourceSpot spot)
    {
        g.Regrows[Game.Index(spot.X, spot.Y, spot.Z)] = g.Turn + Game.TurnsPerDay;
        Talents.Train(g, g.Player, Talent.採食);
    }

    internal static bool Drink(Game g, SourceSpot spot)
    {
        if (!Nearby(g).Contains(spot) || !Sim.CanSee(g, spot.X, spot.Y, spot.Z)) return false;
        TakeSample(g, spot);
        return Drink(g, spot.Liquid);
    }

    public static bool Collect(Game g, SourceSpot spot)
    {
        if (!Nearby(g).Contains(spot)) return false;
        var p = g.Player;
        var sample = Reagent(spot.Liquid);
        if (!Society.CanCarry(p, [new() { BaseId = "stock-" + sample.Id, Kind = Kind.Resource }]))
        {
            g.Log(Inventory.Full); return false;
        }
        p.ReceiveItem(Bottle(g, spot.Liquid));
        TakeSample(g, spot);
        g.Log(Loc.T("Log.Apothecary.Collect.01", spot.Liquid.Name));
        return true;
    }
}
