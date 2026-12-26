namespace Resanagia;

internal static partial class Discipline
{
    sealed record Source(string Id, string Name, string Habitat, Essence[] Effects, int Min, int Max);
    static readonly List<Source> sources = [];
    static SpellShapes.Profile[] spellForms = [], potionForms = [];
    static int interval, doubleSpell, tripleSpell;
    static string[] Colours => Vocabulary.Get("Alchemy.Colours");
    static string[] Omens => Vocabulary.Get("Alchemy.Omens");
    static string[] Methods => Vocabulary.Get("Alchemy.Methods");
    static string[] Forms => Vocabulary.Get("Alchemy.Forms");
    static string[] Blessings => Vocabulary.Get("Alchemy.Blessings");
    static string[] Curses => Vocabulary.Get("Alchemy.Curses");

    public static void Load()
    {
        var root = XmlData.Root("Alchemy.xml", "Alchemy");
        root.Only("interval", "spells", "potions", "doubleSpell", "tripleSpell");
        doubleSpell = root.IntOr("doubleSpell", 30, 0, 100);
        tripleSpell = root.IntOr("tripleSpell", 10, 0, 100);
        if (doubleSpell + tripleSpell > 100)
            throw root.Error("2効能と3効能の呪文の合計確率は100％以下にしてください。");
        SpellShapes.Load(XmlData.Root("SpellShapes.xml", "SpellShapes"));
        SpellShapes.Profile[] FormsFor(string key, bool spell) =>
            root.Required(key).Split(' ', StringSplitOptions.RemoveEmptyEntries)
                .Select(name => SpellShapes.Find(root, name, spell)).ToArray();
        spellForms = FormsFor("spells", true);
        potionForms = FormsFor("potions", false);
        interval = root.Number("interval", 3, 25);
        sources.Clear();
        foreach (var e in root.Elements())
        {
            if (e.Name != "Liquid" || e.HasElements) throw e.Error("Liquid を指定してください。");
            e.Only("id", "name", "source", "effects", "min", "max");
            var id = e.Required("id");
            string place = e.Required("source");
            if (sources.Any(s => s.Id == id) || (id != "water" && Workshop.Parts.ContainsKey(id)))
                throw e.Error($"液体 ID「{id}」は重複しています。");
            if (place is not ("川" or "オアシス" or "海" or "滝" or "草地" or "木" or "火山" or "店"))
                throw e.Error($"「{place}」は未知の採取地です。");
            int min = e.Number("min", 1, 15);
            var effects = e.Required("effects").Split(' ', StringSplitOptions.RemoveEmptyEntries)
                .Select(s => SharedEffects.TryResolve(s, out var op)
                    ? op : throw e.Error($"未知の効能「{s}」です。")).Distinct().ToArray();
            if (!effects.Any(id => SharedEffects.Allows(id, EffectSource.Other)))
                throw e.Error("液体の効能を一つ以上指定してください。sources で制限した効能は原液には使えません。");
            sources.Add(new(id, e.Required("name"), place, effects, min, e.Number("max", min, 15)));
        }
        foreach (var list in new[] { spellForms, potionForms })
        {
            if (list.Any(p => p.Liquid != null && !sources.Any(s => s.Id == p.Liquid)))
                throw root.Error("形態に指定された液体が見つかりません。");
            foreach (var source in sources)
                foreach (bool harmful in new[] { true, false })
                    if (!list.Any(p => (p.Liquid == null || p.Liquid == source.Id) && (p.Offensive == null || p.Offensive == harmful)))
                        throw root.Error($"液体 {source.Id} に対応する形態がありません。攻撃用と支援用を設定してください。");
        }
        if (sources.Count < 2 || !sources.Any(s => s.Id == "water") || !Workshop.Parts.ContainsKey("water") ||
            !Workshop.Benches.ContainsKey("lab")) throw root.Error("蒸留水、ほかの液体、調薬台が必要です。");
    }

    public static void Start(Game g)
    {
        var random = new Random(unchecked(g.Seed * 5281 + 923));
        foreach (var source in sources)
        {
            string name = source.Id == "water" ? Workshop.Parts["water"].Name :
                Pick(random, Colours) + "の" + source.Name;
            g.Liquids.Add(new(source.Id, name, source.Habitat, SharedEffects.Pick(random, source.Effects),
                random.Next(source.Min, source.Max + 1)));
        }
    }

    static T Pick<T>(Random rng, T[] list) => list[rng.Next(list.Length)];

    internal static bool Harmful(Essence effect) => SharedEffects.Of(effect).Harmful;

    static string Title(Game g, string proposed)
    {
        string name = proposed;
        for (int i = 2; g.Formulas.Any(r => r.Name == name) || Guilds.Spells.Contains(name) || FixedFormulas.Has(name); i++)
            name = proposed + $"〈{i}〉";
        return name;
    }

    static Dose[] Extract(Random rng, Plant herb, Liquid liquid, Formula? previous)
    {
        var effects = new List<Dose>();
        void Add(Essence effect, int power, int chance)
        {
            if (!SharedEffects.Allows(effect, EffectSource.Potion)) return;
            int i = effects.FindIndex(d => d.Effect == effect);
            if (i < 0) effects.Add(new(effect, power, chance));
            else effects[i] = effects[i] with { Power = Math.Min(25, effects[i].Power + power) };
        }
        Add(herb.Effect, Math.Clamp(herb.Power + rng.Next(2, 6), 1, 18), 100);
        Add(liquid.Effect, liquid.Power + rng.Next(3), rng.Next(5, 11) * 10);
        if (herb.Reactions.Length > 0)
        {
            var trace = Pick(rng, herb.Reactions);
            Add(trace.Effect, Math.Clamp(trace.Power / 2, 2, 12), rng.Next(2, 8) * 10);
        }
        else if (previous != null)
        {
            var inherited = Pick(rng, previous.Effects);
            Add(inherited.Effect, Math.Max(1, inherited.Power / 2), rng.Next(3, 9) * 10);
        }
        // A restricted catalyst can be discovered during distillation even when
        // neither the raw plant nor the solvent can carry that effect.
        if (effects.Count < 3 && SharedEffects.Refined.Length != 0 &&
            SharedEffects.Draw(rng, SharedEffects.Refined, EffectSource.Potion) is { } traceEffect)
            Add(traceEffect, Math.Max(1, herb.Power / 2), 60);
        return effects.ToArray();
    }

    internal static int SpellEffectCount(int draw) =>
        draw < tripleSpell ? 3 : draw < tripleSpell + doubleSpell ? 2 : 1;

    // Roll once per historical discovery. Books, scrolls and descendants
    // that refer to this school must not reroll its list of effects.
    static Dose[] ResearchSpell(Random rng, Formula parent, bool offensive)
    {
        int count = SpellEffectCount(rng.Next(100));
        var related = parent.Effects.Where(d => Harmful(d.Effect) == offensive && SharedEffects.Allows(d.Effect, EffectSource.Spell))
            .Select(d => d.Effect).Distinct().ToList();
        // A newly discovered regeneration or enhancement remedy must still
        // produce its corresponding spell even on a single-effect roll.
        int rare = related.FindIndex(e => e is Essence.Regrow or Essence.Enhance);
        if (rare >= count) (related[count - 1], related[rare]) = (related[rare], related[count - 1]);
        while (related.Count < count)
        {
            var candidates = SharedEffects.Pool.Where(e => SharedEffects.Allows(e, EffectSource.Spell) &&
                Harmful(e) == offensive && !related.Contains(e)).ToArray();
            if (candidates.Length == 0) break;
            related.Add(SharedEffects.Pick(rng, candidates, EffectSource.Spell));
        }
        return related.Take(count).Select((op, index) => new Dose(op,
            Math.Clamp((parent.Effects.FirstOrDefault(d => d.Effect == op)?.Power ?? rng.Next(3, 8)) + rng.Next(-1, 4), 2, 18),
            index == 0 ? 100 : rng.Next(3, 10) * 10)).ToArray();
    }

    // Use a separate per-year stream. Existing cities, discoveries and the
    // local biome influence research without moving the political simulation RNG.
    public static void Year(Game g)
    {
        if (g.Plants.Count == 0 || g.Liquids.Count == 0) return;
        int y = g.Year;
        bool write = y > g.HistoryYears ? y % 2 == 0 : y is 2 or 4 || y % interval == 2;
        if (!write && y <= g.HistoryYears && y is not (1 or 3) && y % interval != 0) return;
        var towns = g.Sites.Where(s => s.IsTown && s.Founded <= y).ToArray();
        if (towns.Length == 0) return;
        var rng = new Random(unchecked(g.Seed * 7307 + y * 31469));
        var site = y <= 2 ? towns[0] : Pick(rng, towns);
        var older = g.Formulas.Where(f => f.Year < y && !f.Spell).ToArray();
        var baseDrug = older.LastOrDefault();
        Formula f;
        string text;
        if (write && baseDrug != null)
        {
            var prior = g.Formulas.Where(x => x.Spell && x.Year < y && x.SiteId == site.Id).ToArray();
            var parent = prior.Length > 0 && rng.Next(4) == 0 ? Pick(rng, prior) : baseDrug;
            if (!baseDrug.Offensive && baseDrug.Effects.Any(d => d.Effect is Essence.Regrow or Essence.Enhance)) parent = baseDrug;
            bool offensive = Harmful(parent.Effects[0].Effect);
            var doses = ResearchSpell(rng, parent, offensive);
            if (doses.Length == 0) return;
            var signature = doses.Any(d => d.Effect == Essence.Enhance) ? Essence.Enhance : doses[0].Effect;
            string title = Title(g, Pick(rng, Omens) + "・" + Flora.Label(signature) +
                Pick(rng, offensive ? Curses : Blessings));
            f = new($"spell-{y}", title, y, site.Id, parent.PlantId, parent.LiquidId, doses, parent.Id,
                true, offensive, 0, 0, 0);
            text = $"「{parent.Name}」の研究から呪文「{title}」を編み出した";
        }
        else
        {
            var biome = g.At(site.X, site.Y, 0).Biome;
            var local = g.Plants.Where(p => p.Biomes.Contains(biome)).ToArray();
            var herbs = y == 3 ? g.Plants.Where(p => Harmful(p.Effect)).ToArray() :
                rng.Next(3) == 0 && local.Length > 0 ? local : g.Plants.ToArray();
            var herb = y == 1 ? g.Plants.Find(p => p.Id == "healleaf") ?? g.Plants[0] :
                Pick(rng, herbs.Length > 0 ? herbs : g.Plants.ToArray());
            var liquids = g.Liquids.Where(l => !older.Any(p => p.PlantId == herb.Id && p.LiquidId == l.Id)).ToArray();
            var liquid = y == 1 ? g.Liquids.Single(l => l.Id == "water") :
                Pick(rng, liquids.Length > 0 ? liquids : g.Liquids.ToArray());
            // The first generation of alchemists discovers a coating. Its
            // spell inherits the actual two ingredients in the next cycle.
            bool coating = SharedEffects.Allows(Essence.Enhance, EffectSource.Potion) && y >= 10 && y < 50 && !older.Any(Effect_Enhance.Targeted) &&
                (y + interval >= 50 || SharedEffects.Admitted(Essence.Enhance, (int)(WorldGen.Sample(g.Seed, y, 6182) % 100)));
            if (coating)
            {
                liquid = g.Liquids.First(l => !Harmful(l.Effect));
                var safe = g.Plants.Where(p => p.Effect == liquid.Effect).ToArray();
                herb = safe.Length > 0 ? Pick(rng, safe) : g.Plants.First(p => !Harmful(p.Effect));
            }
            // Reserve the last research cycle of the founding history for a
            // remedy if no laboratory has discovered one by then.
            bool needsRemedy = SharedEffects.Allows(Essence.Regrow, EffectSource.Potion) && y >= 50 && y <= g.HistoryYears - 2 && !older.Any(o => !o.Offensive && o.Effects.Any(d => d.Effect == Essence.Regrow));
            bool finalCycle = needsRemedy && y + interval > g.HistoryYears - 2;
            if (finalCycle)
            {
                herb = g.Plants.First(p => !Harmful(p.Effect));
                liquid = g.Liquids.First(l => !Harmful(l.Effect));
            }
            var prior = older.LastOrDefault(p => p.PlantId == herb.Id || p.LiquidId == liquid.Id && p.SiteId == site.Id);
            var doses = Extract(rng, herb, liquid, prior);
            if (coating)
                doses = doses.Where(d => d.Effect == herb.Effect || d.Effect == liquid.Effect)
                    .Append(new Dose(Essence.Enhance, 1, 100)).ToArray();
            // A discovery from refining two safe ingredients, then inherited
            // by the following spell. Preserve both actual source effects.
            if (needsRemedy && !Harmful(herb.Effect) && !Harmful(liquid.Effect) &&
                (finalCycle || SharedEffects.Admitted(Essence.Regrow, (int)(WorldGen.Sample(g.Seed, y, 6181) % 100))))
                doses = doses.Take(2).Where(d => !Harmful(d.Effect)).Append(new Dose(Essence.Regrow, 1, 100)).DistinctBy(d => d.Effect).ToArray();
            if (doses.Length == 0) return;
            string title = Title(g, Pick(rng, Colours) + "・" + herb.Name + "の" +
                (coating ? Flora.Label(Essence.Enhance) : "") + Pick(rng, Forms));
            f = new($"potion-{y}", title, y, site.Id, herb.Id, liquid.Id, doses, prior?.Id ?? "",
                false, Harmful(doses[0].Effect), 0, 0, 0);
            text = $"{herb.Name}と{liquid.Name}の{Pick(rng, Methods)}で「{title}」を発見した";
        }
        f = ShapeFormula(rng, f);
        if (f.Effects.Any(d => d.Effect == Essence.Regrow))
            f = f with { Effects = f.Effects.Select(d => d.Effect == Essence.Regrow ? d with { When = Trigger.接触, Chance = 100 } : d).ToArray() };
        f = f with { Effects = SharedEffects.Stamp(g, f.Id, f.Effects) };
        g.Formulas.Add(f);
        g.History.Add(new(y, $"{site.Name}で{text}。{f.Form}型の{Flora.Label(f.Effects[0].Effect)}。", site.Id));
    }

    static Formula ShapeFormula(Random rng, Formula f)
    {
        var profiles = f.Spell ? spellForms : potionForms;
        bool targeted = !f.Offensive && f.Effects.Any(d => d.Effect == Essence.Enhance);
        if (targeted)
        {
            var preferred = profiles.Where(p => p.Form == (f.Spell ? Shape.接触 : Shape.塗布) && p.Chance(f) > 0).ToArray();
            if (preferred.Length > 0) profiles = preferred;
        }
        int roll = rng.Next(profiles.Sum(p => p.Chance(f)));
        var profile = profiles.First(p => (roll -= p.Chance(f)) < 0);
        var form = profile.Form;
        int radius = profile.Radius(rng);
        int range = profile.Range(rng, f.Spell);
        var doses = Exposure.Compose(rng, f.Effects, form);
        if (targeted)
            doses = doses.Select(d => d.Effect == Essence.Enhance ? d with { When = Trigger.接触, Power = 1, Chance = 100 } : d).ToArray();
        bool field = form is Shape.霧 or Shape.罠 or Shape.液溜まり || doses.Any(d => d.When == Trigger.滞在);
        return f with
        {
            Form = form,
            Profile = profile.Id,
            Effects = doses,
            Range = range,
            Radius = radius,
            Duration = field ? rng.Next(profile.MinTurns, profile.MaxTurns + 1) : 0,
            Cost = f.Spell ? Math.Clamp(1 + radius + doses.Length + doses[0].Power / 5 + (field ? 1 : 0), 3, 10) : 0
        };
    }
}
