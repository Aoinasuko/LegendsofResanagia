namespace Resanagia;

public enum Delivery { 直接, 分泌液, 棘, 胞子, 花粉, 霧, 薬液, 飛沫, 光線, 魔力波 }
public enum Trigger { 接触, 体内, 吸入, 傷口, 水濡れ, 高温, 滞在 }
internal enum Encounter { Handle, Drift, Swallow, Arrow, Spell, Stay }

public sealed partial record Plant
{
    public Dose[] Reactions { get; init; } = [];
    public bool Airborne => Reactions.Any(r => Exposure.Air(r.Method));
}

internal static class Exposure
{
    static readonly Dictionary<Delivery, Trigger[]> paths = [];
    static readonly Dictionary<(string Plant, bool Air), Dose> known = [];
    static int airborneRate, lingerRate, zoneLingerRate;
    static readonly Delivery[] surfaces = [Delivery.分泌液, Delivery.棘];
    static readonly Delivery[] clouds = [Delivery.胞子, Delivery.花粉, Delivery.霧];

    public static bool Air(Delivery via) => clouds.Contains(via);
    public static void Load()
    {
        var root = XmlData.Root("Reactions.xml", "Reactions");
        root.Only("airborne", "linger", "zoneLinger");
        airborneRate = root.Number("airborne", 0, 100);
        lingerRate = root.Number("linger", 0, 100);
        zoneLingerRate = root.Number("zoneLinger", 0, 100);
        paths.Clear(); known.Clear();
        foreach (var e in root.Elements())
        {
            if (e.HasElements || e.Name != "Path" && e.Name != "Fixed") throw e.Error("Path か Fixed が必要です。");
            if (e.Name != "Path") continue;
            e.Only("method", "triggers");
            var method = e.Choice<Delivery>("method");
            var triggers = e.Required("triggers").Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(s =>
                Enum.TryParse<Trigger>(s, out var t) && t.ToString() == s && Enum.IsDefined(t) ?
                t : throw e.Error($"未知の発動条件 {s}")).Distinct().ToArray();
            if (method == Delivery.直接 || !paths.TryAdd(method, triggers) || !triggers.Contains(Trigger.接触))
                throw e.Error("各手段は一度だけ定義し、基本の接触条件を含めてください。");
            if (triggers.Contains(Trigger.吸入) && !Air(method) && method != Delivery.飛沫)
                throw e.Error("吸入は空中を漂う成分か飛沫に指定してください。");
            if (triggers.Contains(Trigger.滞在))
                throw e.Error("滞在は残る魔法・薬液専用です。linger と zoneLinger で調整してください。");
        }
        if (paths.Count != Enum.GetValues<Delivery>().Length - 1) throw root.Error("発生手段の定義が不足しています。");
        foreach (var e in root.Elements("Fixed"))
        {
            e.Only("plant", "method", "trigger", "effect");
            string id = e.Required("plant");
            var method = e.Choice<Delivery>("method");
            var trigger = e.Choice<Trigger>("trigger");
            var plant = Flora.Founder(id) ?? throw e.Error($"未知の植物 {id} です。");
            if ((Air(method) ? plant.Spores : plant.Touch) == 0)
                throw e.Error($"{id} の放出強度を Plants.xml に指定してください。");
            if ((!Air(method) && !surfaces.Contains(method)) || !paths[method].Contains(trigger) ||
                !known.TryAdd((id, Air(method)), new(e.Choice<Essence>("effect"), 1, 100, method, trigger)))
                throw e.Error("発生手段と発動条件の不一致、または同じ種で経路が重複しています。");
        }
    }

    static T Pick<T>(Random rng, T[] values) => values[rng.Next(values.Length)];
    static Dose Generate(Random rng, Delivery[] routes, int power)
    {
        var via = Pick(rng, routes);
        var op = SharedEffects.Pick(rng, SharedEffects.RawPlants, EffectSource.Plant);
        return new(op, Math.Min(power, op == Essence.Poison ? 35 : 12), 10 * rng.Next(5, 11), via, Pick(rng, paths[via]));
    }

    public static void Assign(Game g)
    {
        var rng = new Random(unchecked(g.Seed * 9049 + 5807));
        for (int i = 0; i < g.Plants.Count; ++i)
        {
            var plant = g.Plants[i];
            List<Dose> recipes = [];
            void Add(bool airborne, int strength)
            {
                if (plant.Fixed)
                {
                    var path = known.GetValueOrDefault((plant.Id, airborne)) ?? (airborne ?
                        new(Essence.Poison, 1, 100, Delivery.胞子, Trigger.吸入) : new(Essence.Pain, 1, 100, Delivery.分泌液, Trigger.接触));
                    recipes.Add(path with { Power = strength });
                    return;
                }
                Delivery[] routes = !airborne ? surfaces : plant.Type == "キノコ" ?
                    [Delivery.胞子, Delivery.霧] : [Delivery.花粉, Delivery.霧];
                recipes.Add(Generate(rng, routes, strength));
                if (rng.Next(3) == 0)
                {
                    var extra = Generate(rng, routes, rng.Next(2, 8));
                    if (extra.Effect != recipes[^1].Effect) recipes.Add(extra);
                }
            }
            if (plant.Touch > 0) Add(false, plant.Touch);
            if (plant.Spores > 0) Add(true, plant.Spores);
            else if (!plant.Fixed && rng.Next(100) < airborneRate) Add(true, rng.Next(2, 10));
            g.Plants[i] = plant with { Reactions = plant.Fixed ? recipes.ToArray() : SharedEffects.Stamp(g, plant.Id, recipes.ToArray()) };
            Sim.Payload(g, plant.Effect, SharedEffects.Seed(g, "food:" + plant.Id));
        }
    }

    // Primary effects remain usable on an ordinary, uninjured target.
    // Secondary compounds can require a wound, water or heat.
    public static Dose[] Compose(Random rng, Dose[] doses, Shape shape)
    {
        return doses.Select((d, index) =>
        {
            var via = shape switch
            {
                Shape.光線 => Delivery.光線,
                Shape.霧 => Delivery.霧,
                Shape.飛散 => Delivery.飛沫,
                Shape.塗布 or Shape.液溜まり => Delivery.薬液,
                Shape.罠 when rng.Next(2) == 0 => Delivery.胞子,
                _ => Delivery.魔力波
            };
            var triggers = paths[via];
            if (index == 0) triggers = triggers.Where(t => t is Trigger.接触 or Trigger.体内).ToArray();
            int chance = shape is Shape.霧 or Shape.罠 or Shape.液溜まり ? zoneLingerRate : lingerRate;
            bool delayed = index > 0 && rng.Next(100) < chance;
            return d with { Method = via, When = delayed ? Trigger.滞在 : Pick(rng, triggers) };
        }).ToArray();
    }

    public static string Description(Dose d, int bonus = 0) =>
        DeliveryText(d, Flora.Amount(d.Effect, Math.Clamp(d.Power + bonus, 1, 35)));

    internal static string DeliveryText(Dose d, string effect)
    {
        string route = d.Method == Delivery.直接 ? "" : $"{d.Method} → {d.When} → ";
        string content = d.Content is { } op ? Loc.T("Text.Exposure.Description.01", Flora.Label(op)) :
            d.Effect == Essence.EraseSpecies ? Loc.T("Text.Exposure.Description.02", BodyEffects.Species(d.Seed)) :
            d.Effect == Essence.TrainTalent ? Loc.T("Text.Exposure.Description.01", BodyEffects.Skill(d.Seed)) : "";
        return $"{route}{effect}{content}  {d.Chance}%";
    }
    public static string Describe(Plant plant) => string.Concat(plant.Reactions.Select(d => "\n" + Description(d)));

    internal static bool Enters(Game g, Actor a, Dose d, Encounter eventKind)
    {
        bool inhaled = eventKind is Encounter.Drift or Encounter.Spell &&
            (Air(d.Method) || d.Method == Delivery.飛沫) && a.Protection <= 0 &&
            !a.Marine && !(a.Z < 0 && g.At(a.X, a.Y, a.Z).Aquatic);
        bool wound = a.Wounds.Count > 0 || a.Hp.Where((hp, slot) => hp < a.MaxHp[slot]).Any();
        return d.When switch
        {
            Trigger.接触 => true,
            Trigger.滞在 => eventKind == Encounter.Stay,
            Trigger.吸入 => inhaled,
            Trigger.傷口 => wound,
            Trigger.高温 => a.Burning > 0 || Sim.Temperature(g, a.X, a.Y, a.Z) >= 35,
            Trigger.水濡れ => g.At(a.X, a.Y, a.Z).Terrain is Terrain.Water or Terrain.Sea or Terrain.Oasis,
            Trigger.体内 => eventKind is Encounter.Swallow or Encounter.Arrow ||
                d.Method == Delivery.魔力波 || inhaled || wound ||
                d.Method == Delivery.棘 && Gear.At(a, WearSlot.Arms) is not { Durability: > 0 },
            _ => false
        };
    }

    public static bool LocalHealing(Dose dose, Encounter encounter) =>
        dose.Effect == Essence.Heal && dose.When == Trigger.接触 && encounter != Encounter.Swallow;

    public static bool Apply(Game g, Actor target, Dose d, Encounter encounter, int bonus = 0, Actor? source = null, bool magic = false, int? hitSlot = null)
    {
        if (!target.Alive || !Enters(g, target, d, encounter) || d.Chance < 100 && g.Roll(100) >= d.Chance)
            return false;
        if (d.Content is { } content) g.Payloads.TryAdd(Sim.PayloadKey(d.Effect, d.Seed), content);
        // Drinking also activates contact doses. Once swallowed, even these
        // heal internally. An internal dose on an arrow likewise ignores the hit slot.
        int? contact = LocalHealing(d, encounter) ? hitSlot ?? Sim.HealingContact(g, target) : null;
        Flora.Apply(g, target, d.Effect, Math.Clamp(d.Power + bonus, 1, 35), source, magic || encounter == Encounter.Spell, d.Seed, contactSlot: contact);
        return true;
    }

    static void PlantEvent(Game g, Actor a, Plant plant, bool air, Actor? source)
    {
        using var impact = new ItemGuard.Impact(g);
        foreach (var d in plant.Reactions)
        {
            if (!a.Alive) break;
            if (Air(d.Method) != air) continue;
            if (Apply(g, a, d, air ? Encounter.Drift : Encounter.Handle, source: source) && a == g.Player)
                g.Log(Loc.T("Battle.Exposed", plant.Name, Loc.Label(d.Method.ToString())));
        }
    }

    public static void Contact(Game g, Actor actor, Plant plant, Actor? source = null) => PlantEvent(g, actor, plant, false, source);
    public static void Scatter(Game g, Actor actor, Plant plant, Actor? source = null) => PlantEvent(g, actor, plant, true, source);
}
