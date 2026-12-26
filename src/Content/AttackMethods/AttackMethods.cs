using System.Text.Json.Serialization;
using System.Xml.Linq;

namespace Resanagia;

public enum AttackForm { Cut, Pierce, Blunt }

// Save the individual roll, never the localized labels or references to a live XML table.
public sealed record AttackMethod(string Id, int Weight, string Effect, int Chance, int Power)
{
    // Physical damage before the method multiplier, independent of the on-hit effect's Power.
    public int? BasePower { get; init; }
    [JsonInclude] internal AttackMethods.Part? RequiredPart { get; init; }
    [JsonIgnore] internal AttackMethods.Part Part => RequiredPart ?? AttackMethods.Definition(Id).Part;
    internal int PhysicalBase(Actor a) => BasePower is { } power
        ? Math.Max(0, power + a.Attack - (CreatureDefinitions.Find(a.Species)?.Attack ?? a.Attack))
        : a.Attack;
    [JsonIgnore] public string Name => AttackMethods.Definition(Id).Name;
    [JsonIgnore] public string Active => AttackMethods.Definition(Id).Active;
    [JsonIgnore] public string Passive => AttackMethods.Definition(Id).Passive;
    [JsonIgnore] public AttackForm Form => AttackMethods.Definition(Id).Form;
    [JsonIgnore] public int Percent => AttackMethods.Definition(Id).Percent;
    [JsonIgnore] public bool Cuts => Form is AttackForm.Cut or AttackForm.Pierce;
}

public partial class Actor
{
    public string AttackSet = "unarmed";
    public AttackMethod[]? NaturalAttacks;
}

internal static class AttackMethods
{
    internal enum Part { Weapon, Core, Head, Eyes, Front, Rear, Wing, Tail, Fangs, Teeth, TailTip }
    internal sealed record Method(string Name, string Active, string Passive, AttackForm Form,
        int Percent, Part Part, AttackMethod Move);
    static readonly Dictionary<string, Method> methods = [];
    static readonly Dictionary<string, AttackMethod[]> sets = [];
    static readonly Dictionary<string, AttackMethod[]> weapons = [];
    internal static Method Definition(string id) => methods[id];

    public static void Load()
    {
        methods.Clear();
        sets.Clear();
        weapons.Clear();
        var root = XmlData.Root("AttackMethods.xml", "AttackMethods");
        root.Only();
        foreach (var e in root.Elements())
        {
            if (e.HasElements || (e.Name != "Method" && e.Name != "Set"))
                throw e.Error("Method か Set を指定してください。");
            if (e.Name == "Set") continue;
            e.Only("id", "name", "active", "passive", "form", "part", "percent", "effect", "chance", "power");
            string id = e.Required("id");
            string Label(string key) => Loc.Xml("AttackMethods", id, key, e.Required(key));
            string effect = e.Attribute("effect") == null ? "" : e.Required("effect");
            if (effect.Length == 0 && (e.Attribute("chance") != null || e.Attribute("power") != null))
                throw e.Error("chance と power には effect が必要です。");
            if (effect is not ("" or "出血" or "震盪") && !ElementData.Attacks.ContainsKey(effect)
                && !SharedEffects.Skill(effect, out _)) throw e.Error($"不明な命中効果「{effect}」です。");
            var form = e.Choice<AttackForm>("form");
            if (effect == "出血" && form == AttackForm.Blunt)
                throw e.Error("出血は斬撃か刺突に指定してください。");
            var move = new AttackMethod(id, 1, effect, effect == "" ? 0 : e.Number("chance", 1, 100),
                effect == "" ? 0 : e.Number("power", 1, effect == "出血" ? 1 : 999));
            if (id.Any(c => char.IsWhiteSpace(c) || c == ':') ||
                !methods.TryAdd(id, new(Label("name"), Label("active"), Label("passive"),
                    form, e.IntOr("percent", 100, 1, 500), e.Choice<Part>("part"), move)))
                throw e.Error($"不正または重複した攻撃手段「{id}」です。");
        }
        foreach (var e in root.Elements("Set"))
        {
            e.Only("id", "methods");
            var list = new List<AttackMethod>();
            foreach (var token in e.Required("methods").Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries))
            {
                if (token.Split(':') is not [var id, var amount] || !methods.TryGetValue(id, out var def)
                    || !int.TryParse(amount, out int weight) || weight is < 1 or > 10000 || list.Any(m => m.Id == id))
                    throw e.Error($"攻撃手段と重み「{token}」が不正、未定義または重複しています。");
                list.Add(def.Move with { Weight = weight });
            }
            if (!sets.TryAdd(e.Required("id"), list.ToArray())) throw e.Error("攻撃の組が重複しています。");
        }
        foreach (string id in new[] { "struggle", "bite", "headbutt", "slam", "exhale" }) CheckMethod(root, id);
        foreach (string id in new[] { "shieldBash", "thrust" })
            if (!methods.TryGetValue(id, out var method) || method.Part != Part.Weapon)
                throw root.Error($"武器用の攻撃手段「{id}」がありません。");
        foreach (string id in new[] { "unarmed", "sword", "mace", "arrows" })
            SetId(root, id, id != "unarmed");
        foreach (var e in XmlData.Root("Weapons.xml", "Weapons").Elements())
        {
            string id = e.Required("id");
            var style = e.Choice<WeaponStyle>("style");
            string fallback = style switch { WeaponStyle.Blade => "sword", WeaponStyle.Bow => "arrows", _ => "mace" };
            weapons.Add(id, sets[SetId(e, fallback, weapon: true)]);
        }
    }

    internal static string CheckMethod(XElement e, string id) =>
        methods.TryGetValue(id, out var method) && method.Part != Part.Weapon ? id :
            throw e.Error($"生物用の攻撃手段「{id}」がありません。");

    internal static AttackMethod ReadAttack(XElement e)
    {
        e.Only("method", "weight", "part", "power");
        string id = CheckMethod(e, e.Required("method"));
        var part = e.Choice<Part>("part");
        if (part == Part.Weapon) throw e.Error("生物の攻撃には体の部位を指定してください。");
        return methods[id].Move with
        {
            RequiredPart = part, BasePower = e.Number("power", 0, 999),
            Weight = e.IntOr("weight", 1, 1, 10000)
        };
    }

    internal static string LimbMethod(XElement e, bool wings = false)
    {
        Part part = e.Name == "Rear" ? Part.Rear : wings ? Part.Wing : Part.Front;
        string id = e.Attribute("method") != null ? e.Required("method") :
            part switch { Part.Rear => "kick", Part.Wing => "wing", _ => "punch" };
        if (!methods.TryGetValue(id, out var method) || method.Part != part)
            throw e.Error($"攻撃手段「{id}」が未定義か、部位 {part} に合いません。", "method");
        return id;
    }

    internal static string SetId(XElement e, string fallback, bool weapon = false)
    {
        string id = e.Attribute("attacks") == null ? fallback : e.Required("attacks");
        if (!sets.TryGetValue(id, out var pool) || pool.Any(m => (methods[m.Id].Part == Part.Weapon) != weapon))
            throw e.Error($"攻撃の組「{id}」が未定義か、用途が違います。", "attacks");
        return id;
    }

    // The original limb, diet and form rolls determine the repertoire. A separate stream
    // gives each individual its own preferences and imbues one limb with its native ward.
    internal static void Generate(Game g, Actor a, string front, string rear, string? form)
    {
        var rng = ModApi.RandomFor(g, "Core.NaturalAttacks", a.Id, (int)a.Role);
        string feeding = a.Diet == Diet.Herbivore ? "headbutt" : a.Role == Role.Giant ? "slam" : "bite";
        var pool = new List<AttackMethod>();
        var templates = CreatureDefinitions.Find(a.Species)?.Moves;
        foreach (string? id in new[] { front, rear, form, feeding })
        {
            if (id == null || pool.Any(m => m.Id == id)) continue;
            // Mutated limbs replace the species' normal attacks. A pincer cannot also punch.
            var exact = templates?.FirstOrDefault(m => m.Id == id);
            var move = exact ?? methods[id].Move;
            if (!Usable(a, move.Part)) continue;
            var template = exact ?? templates?.FirstOrDefault(m => m.Part == move.Part);
            int weight = (template?.Weight ?? 30) * rng.Next(15, 46) / 30;
            pool.Add(move with { Weight = Math.Max(1, weight), BasePower = template?.BasePower });
        }
        if (pool.Count > 0 && a.Resist != "物理" && ElementData.Attacks.ContainsKey(a.Resist))
        {
            int limb = rng.Next(Math.Min(pool.Count, 2));
            pool[limb] = pool[limb] with { Effect = a.Resist, Chance = rng.Next(12, 26), Power = rng.Next(1, 4) };
        }
        a.NaturalAttacks = pool.ToArray();
    }

    static bool Usable(Actor a, Part part)
    {
        bool Intact(BodySlot slot)
        {
            int index = AnatomyRules.Index(a, slot);
            return (uint)index < (uint)a.Hp.Length && a.Hp[index] > 0;
        }
        bool Forelimb() => Intact(BodySlot.LeftArm) && !AnatomyRules.Lost(a, BodySlot.LeftHand)
            || Intact(BodySlot.RightArm) && !AnatomyRules.Lost(a, BodySlot.RightHand);
        return part switch
        {
            Part.Core => Intact(BodySlot.Core),
            Part.Head => Intact(BodySlot.Head),
            Part.Eyes => Intact(BodySlot.Head) && (Intact(BodySlot.LeftEye) || Intact(BodySlot.RightEye)),
            Part.Front => Forelimb(),
            Part.Rear => Intact(BodySlot.LeftLeg) && !AnatomyRules.Lost(a, BodySlot.LeftFoot)
                || Intact(BodySlot.RightLeg) && !AnatomyRules.Lost(a, BodySlot.RightFoot),
            Part.Wing => Intact(BodySlot.LeftWing) || Intact(BodySlot.RightWing),
            Part.Tail => Intact(BodySlot.Tail),
            Part.Fangs => Intact(BodySlot.Head) && Forelimb(),
            Part.Teeth => Intact(BodySlot.Head) && Intact(BodySlot.LeftLeg),
            Part.TailTip => Intact(BodySlot.LeftLeg) && Intact(BodySlot.RightLeg),
            _ => false
        };
    }

    public static AttackMethod[] ForWeapon(Item weapon, bool ranged = false) =>
        ranged && !Gear.Bow(weapon) ? sets["arrows"] :
            weapons.GetValueOrDefault(weapon.BaseId, sets["mace"]);

    public static AttackMethod[] ForActor(Actor actor)
    {
        if (actor.NaturalAttacks != null) return actor.NaturalAttacks;
        var species = CreatureDefinitions.Find(actor.Species);
        return species?.Moves != null && actor.AttackSet == species.Attacks ? species.Moves : sets[actor.AttackSet];
    }

    public static AttackMethod[] Available(Actor actor, Item? weapon, bool ranged = false)
    {
        if (weapon != null) return ForWeapon(weapon, ranged);
        if (ranged) return sets["arrows"];
        var pool = ForActor(actor);
        for (int i = 0; i < pool.Length; i++)
            if (!Usable(actor, pool[i].Part))
            {
                pool = pool.Where(m => Usable(actor, m.Part)).ToArray();
                break;
            }
        return pool.Length == 0 ? [methods["struggle"].Move] : pool;
    }

    public static AttackMethod Pick(Game g, Actor actor, Item? weapon, bool ranged = false)
    {
        var pool = Available(actor, weapon, ranged);
        if (pool.Length == 1) return pool[0];
        int roll = Sim.EffectRoll(g, pool.Sum(m => m.Weight));
        foreach (var move in pool)
            if ((roll -= move.Weight) < 0) return move;
        throw new InvalidOperationException("攻撃の重みが不正です。");
    }
}
