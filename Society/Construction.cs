using System.Globalization;
using System.Xml.Linq;

namespace Resanagia;

internal enum BuildingKind { Wall, Door, Bed, Sconce, Rack, Mana, Antidote, Ward, Bridge, Pillar, Floor, Stairs }
internal sealed record BuildingPlan(string Id, string Name, BuildingKind Kind, char Glyph, int Color,
    WorkshopPart[] Choices, int Units, PartCost[] Extras, Facility[] Teachers, int Power, int Interval)
{
    public string Lesson => "furniture-" + Id;
    public bool IsStorey => Kind is BuildingKind.Floor or BuildingKind.Stairs;
    public bool Learned(Actor actor) => IsStorey || actor.Blueprints.Contains(Lesson);
    public string Description => Kind switch
    {
        BuildingKind.Wall => "通行と視線を遮る。ドアと組み合わせて部屋を囲める。",
        BuildingKind.Door => "人や生き物が通れる出入口。独房の扉にも使える。",
        BuildingKind.Pillar => "歩いて通れる支柱。周囲の天井や上の階を支える。",
        BuildingKind.Bridge => "水面や吹き抜けに橋を１マス架ける。橋の上に壁や家具を置ける。橋が壊れると上の建築物も壊れる。",
        BuildingKind.Floor => "地面に床を張る。穴を塞いだり、上階の床を隣へ１マス広げたりするには下の階の支えが必要。床の上に壁や家具を設置できる。",
        BuildingKind.Stairs => "足元や隣の地面・床から上階へ階段を架け、踊り場を作る。隣の穴を選ぶと下階へつながる。",
        BuildingKind.Bed => "足元か隣で眠ると、睡眠中の自然治癒が２倍になる。自然に治らない傷は対象外。",
        BuildingKind.Sconce => "自分で作った壁の片面に掛ける。取り付けた側の５歩先まで照らす。星火は消えない。",
        BuildingKind.Rack => "盾、頭、胴、腕、脚、足をまとめて掛け替える。１点ずつ出し入れもできる。",
        _ => $"{Flora.Amount(Effect, Power)}。使うと {Interval} ターン後に再使用できる。"
    };
    public Essence Effect => Kind switch
    {
        BuildingKind.Mana => Essence.Mana,
        BuildingKind.Antidote => Essence.Antidote,
        BuildingKind.Ward => Essence.Ward,
        _ => throw new InvalidOperationException("この家具には発動効果がありません。")
    };
}

public sealed class Furnishing
{
    public string PlanId = "", MaterialId = "";
    public int BuilderId;
    public bool Shared;
    public int X, Y, Z, FacingX, FacingY;
    public Terrain Original;
    public long NextUse;
    public Furnishing? Support;
    public Dictionary<WearSlot, Item> Suits = [];
    internal BuildingPlan Plan => Construction.Plans[PlanId];
    internal string Name => MaterialDefinitions.All[MaterialId].Name + "の" + Plan.Name;
    internal char Glyph => Plan.Glyph;
    internal int Color => Plan.Color;
}

public partial class Game
{
    public Dictionary<long, Furnishing> Furnishings = [];
    // Coordinate keys only. The furnishings dictionary owns every actual object.
    public HashSet<long> Sconces = [];
}

internal static class Construction
{
    public static readonly Dictionary<string, BuildingPlan> Plans = [];
    public static readonly WearSlot[] Slots =
        [WearSlot.Shield, WearSlot.Head, WearSlot.Body, WearSlot.Arms, WearSlot.Legs, WearSlot.Feet];

    public static void Load() => Read(XmlData.Root("Furniture.xml", "Furniture"));

    internal static void Read(XElement root)
    {
        root.Only();
        Dictionary<string, BuildingPlan> recipes = [];
        foreach (var e in root.Elements())
        {
            if (e.Name != "Plan" || e.HasElements) throw e.Error("Plan を指定してください。");
            e.Only("id", "name", "kind", "glyph", "color", "groups", "units", "parts", "teachers", "power", "interval");
            var id = e.Required("id");
            var kind = e.Choice<BuildingKind>("kind");
            char symbol = e.Glyph();
            string color = e.Required("color");
            if (color.Length != 6 ||
                !int.TryParse(color, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var rgb))
                throw e.Error("color は RGB ６桁で指定してください。");
            var choices = new List<WorkshopPart>();
            foreach (string group in e.Required("groups").Split(' ', StringSplitOptions.RemoveEmptyEntries))
            {
                var parts = Workshop.Parts.Values.Where(p => p.Material.Group == group && p.Id == p.Material.Id && p.Bench != "").ToArray();
                if (parts.Length == 0 || choices.Contains(parts[0])) throw e.Error($"不明または重複した材質系統 {group} です。");
                choices.AddRange(parts);
            }
            var extras = new List<PartCost>();
            foreach (string entry in (e.Attribute("parts")?.Value ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries))
            {
                string[] fields = entry.Split(':');
                if (fields.Length != 2 || !Workshop.Parts.TryGetValue(fields[0], out var part) ||
                    !int.TryParse(fields[1], out int amount) || amount is < 1 or > 99 ||
                    extras.Any(c => c.Part == part) || choices.Contains(part))
                    throw e.Error($"追加材料 {entry} が不正か、ほかの材料と重複しています。");
                extras.Add(new(part, amount));
            }
            var teachers = new List<Facility>();
            foreach (string name in e.Required("teachers").Split(' ', StringSplitOptions.RemoveEmptyEntries))
            {
                if (!Enum.TryParse<Facility>(name, out var shop) || shop.ToString() != name ||
                    shop is not (Facility.Market or Facility.Smith or Facility.Magic) || teachers.Contains(shop))
                    throw e.Error($"工法を教える店 {name} が不正か重複しています。");
                teachers.Add(shop);
            }
            bool magic = kind is BuildingKind.Mana or BuildingKind.Antidote or BuildingKind.Ward;
            if (!magic && (e.Attribute("power") != null || e.Attribute("interval") != null))
                throw e.Error("power と interval は魔法家具専用です。");
            var plan = new BuildingPlan(id, e.Required("name"), kind, symbol, rgb, [.. choices],
                e.Number("units", 1, 99), [.. extras], [.. teachers], magic ? e.Number("power", 1, 35) : 0,
                magic ? e.Number("interval", 1, 34560) : 0);
            if (!recipes.TryAdd(id, plan)) throw e.Error($"家具の ID「{id}」が重複しています。");
        }
        if (recipes.Count == 0) throw root.Error("工法がありません。");
        Plans.Clear();
        foreach (var pair in recipes) Plans.Add(pair.Key, pair.Value);
    }

    public static Furnishing? At(Game g, int x, int y, int z) =>
        g.Inside(x, y) ? g.Furnishings.GetValueOrDefault(Game.Index(x, y, z)) : null;

    public static bool Occupies(Game g, int x, int y, int rx, int ry) =>
        g.Furnishings.Values.Any(f => f.Z == 0 && Math.Abs(f.X - x) <= rx && Math.Abs(f.Y - y) <= ry);

    public static bool Bed(Game g, Actor a)
    {
        if (g.Furnishings.Count == 0) return false;
        for (int y = a.Y - 1; y <= a.Y + 1; y++)
            for (int x = a.X - 1; x <= a.X + 1; x++)
                if (At(g, x, y, a.Z)?.Plan.Kind == BuildingKind.Bed) return true;
        return false;
    }

    public static bool Lit(Game g, int x, int y, int z)
    {
        foreach (long key in g.Sconces)
        {
            var lamp = g.Furnishings[key];
            int dx = x - lamp.X, dy = y - lamp.Y;
            if (lamp.Z == z && Math.Max(Math.Abs(dx), Math.Abs(dy)) <= 5 &&
                (dx == 0 && dy == 0 || dx * lamp.FacingX + dy * lamp.FacingY > 0) &&
                Sim.Clear(g, lamp.X, lamp.Y, x, y, z)) return true;
        }
        return false;
    }

    static bool Fail(Game g, string message) { g.Log(message); return false; }

    public static bool Learn(Game g, Actor teacher, string id)
    {
        if (!g.Player.Alive || !Smithing.Teacher(g, teacher) || !Plans.TryGetValue(id, out var plan) ||
            plan.Learned(g.Player) || !plan.Teachers.Contains(teacher.Facility)) return false;
        g.Player.Blueprints.Add(plan.Lesson);
        g.Log($"{teacher.DisplayName(g)}から{plan.Name}の作り方を学んだ。[B] → 方向で建築。");
        return true;
    }

    public static IEnumerable<Item> Stock(Actor p, WorkshopPart part) =>
        Smithing.Supply(p, part).Where(i => !i.Stolen);

    public static bool Supplied(Actor p, BuildingPlan plan, WorkshopPart material) =>
        plan.Choices.Contains(material) && Stock(p, material).Count() >= plan.Units &&
        plan.Extras.All(cost => Stock(p, cost.Part).Count() >= cost.Amount);

    public static string Obstruction(Game g, BuildingPlan plan, int x, int y)
    {
        var p = g.Player;
        if (!p.Alive || p.Distance(x, y) > 1 || !g.Inside(x, y)) return "足元か隣のマスを選ぼう。";
        // A new landing or floor can extend into air outside the generated level.
        if (plan.IsStorey) return Storeys.Obstruction(g, plan, x, y);
        if (!g.Inside(x, y, p.Z)) return p.Z > 0 ? "先に床を張ろう。" : "先に岩を掘ろう。";
        var tile = g.At(x, y, p.Z);
        if (tile.FloorMaterial != null && tile.Flood != null) return "水や溶岩が流れ込んだ床には建てられない。";
        var existing = At(g, x, y, p.Z);
        if (tile.Pillar != null) return "支柱が立っている。";
        if (plan.Kind == BuildingKind.Sconce)
            return existing?.Plan.Kind == BuildingKind.Wall && tile.Terrain == Terrain.Wall ?
                "" : "自分で建てた壁のそばで取り付けよう。";
        if (existing != null) return "すでに建築物がある。";
        if (Heritage.At(g, x, y, p.Z) is { } decor) return $"{decor.Name}が置かれている。";
        if (p.Distance(x, y) == 0 && plan.Kind is BuildingKind.Wall or BuildingKind.Door)
            return "壁やドアは隣に建てよう。";
        bool span = plan.Kind == BuildingKind.Bridge;
        if (span)
        {
            if (tile.BridgeMaterial != null) return "すでに橋がある。";
            if (!tile.Open && !(p.Z == 0 && (tile.Aquatic || tile.Terrain == Terrain.Fall)))
                return "水面か吹き抜け、崖に向かって架けよう。";
            if (p.Distance(x, y) == 0 || g.At(p.X, p.Y, p.Z).Aquatic)
                return "陸地か橋の上から隣のマスに架けよう。";
        }
        else if (tile.BridgeMaterial == null && tile.FloorMaterial == null)
        {
            var site = g.Site(tile.SiteId);
            bool reinforcement = plan.Kind == BuildingKind.Pillar && tile.Terrain == Terrain.Floor &&
                (p.Z != 0 || site is { EndZ: not 0 });
            if (!reinforcement)
            {
                if (tile.SiteId != 0 && site is not { IsTown: true, PlayerFounded: true })
                    return "野外、開拓した自分の村の空き地、掘った坑道や橋の上で建てよう。";
                if (tile.Terrain is not (Terrain.Ground or Terrain.Grass or Terrain.Floor) ||
                    p.Z != 0 && !tile.Mine || tile.SiteId != 0 && tile.Terrain == Terrain.Floor)
                    return "平らな空き地や橋の上を選ぼう。";
            }
        }
        if (tile.Up || tile.Down || tile.Facility != Facility.None || tile.BoardId != 0 || tile.BandId != 0 || tile.ShelfId != 0)
            return "道や施設、階段を避けて平らな空き地を選ぼう。";
        if (g.Camps.Any(c => !c.Destroyed && Math.Max(Math.Abs(c.X - x), Math.Abs(c.Y - y)) <= 4 && p.Z == 0))
            return "盗賊の根城には建てられない。";
        if (g.Occupant(x, y, p.Z) != null || (!span && g.Ground.Any(i => i.X == x && i.Y == y && i.Z == p.Z)) ||
            Cooking.Burning(g, x, y, p.Z) || Discipline.At(g, x, y, p.Z) != null)
            return "生き物、品物、焚火、残留効果がある。";
        if (Farming.At(g, x, y, p.Z) != null || g.Plots.ContainsKey(Game.Index(x, y, p.Z)) ||
            g.Colonies.ContainsKey(Game.Index(x, y, p.Z))) return "先に草取りか収穫をしよう。";
        return "";
    }

    public static string Requirements(Game g, BuildingPlan plan, WorkshopPart part, int x, int y)
    {
        if (!plan.Learned(g.Player)) return "先に店主から作り方を教わろう。";
        if (!Supplied(g.Player, plan, part))
            return "材料が足りない。支払い済み・鑑定済みの私物を容器から出そう。";
        return Obstruction(g, plan, x, y);
    }

    public static bool Build(Game g, string id, string materialId, int x, int y)
    {
        var p = g.Player;
        if (!Plans.TryGetValue(id, out var plan) || !Workshop.Parts.TryGetValue(materialId, out var part))
            return Fail(g, "その工法か材料が見つからない。");
        string reason = Requirements(g, plan, part, x, y);
        if (reason != "") return Fail(g, reason);

        foreach (var cost in plan.Extras.Prepend(new PartCost(part, plan.Units)))
            foreach (var item in Stock(p, cost.Part).Take(cost.Amount).ToArray()) p.Bag.Remove(item);
        if (plan.IsStorey)
        {
            Storeys.Build(g, plan, part, x, y);
            Talents.Train(g, p, Talent.道具製作);
            return true;
        }

        var tile = p.Z == 0 ? g.Pin(x, y) : g.At(x, y, p.Z);
        var work = new Furnishing { BuilderId = p.Id, PlanId = id, MaterialId = materialId, X = x, Y = y, Z = p.Z, Original = tile.Terrain };
        long key = Game.Index(x, y, p.Z);
        if (plan.Kind == BuildingKind.Bridge) Bridges.Cover(tile, materialId);
        else
        {
            if (plan.Kind == BuildingKind.Sconce)
            {
                work.Support = g.Furnishings[key];
                work.FacingX = p.X - x;
                work.FacingY = p.Y - y;
                g.Sconces.Add(key);
            }
            else tile.Terrain = plan.Kind switch
            {
                BuildingKind.Wall => Terrain.Wall,
                BuildingKind.Door => Terrain.Door,
                _ => Terrain.Floor
            };
            g.Furnishings[key] = work;
        }
        Talents.Train(g, p, Talent.道具製作);
        g.Log($"{work.Name}を設置した。[2] で利用・解体。");
        if (plan.Kind is BuildingKind.Wall or BuildingKind.Pillar or BuildingKind.Bridge)
            Stability.Changed(g, x, y, p.Z);
        return true;
    }

    static bool Reach(Game g, Furnishing f) => g.Player.Alive && g.Player.Distance(f.X, f.Y, f.Z) <= 1 &&
        At(g, f.X, f.Y, f.Z) == f;

    public static bool Dismantle(Game g, Furnishing f)
    {
        if (!Reach(g, f)) return false;
        if (f.Suits.Count > 0) return Fail(g, "先に防具をすべて外そう。");
        var part = Workshop.Parts[f.MaterialId];
        int salvage = f.Plan.Units / 2;
        if (salvage > 0 && !Society.CanCarry(g.Player, [new() { Kind = Kind.Resource, BaseId = "stock-" + part.Id }]))
            return Fail(g, Inventory.Full);
        long key = Game.Index(f.X, f.Y, f.Z);
        if (f.Support != null)
        {
            g.Sconces.Remove(key);
            g.Furnishings[key] = f.Support;
        }
        else
        {
            g.Furnishings.Remove(key);
            var tile = g.At(f.X, f.Y, f.Z);
            if (tile.Flood == null || tile.BridgeMaterial != null) tile.Terrain = f.Original;
        }
        for (int i = 0; i < salvage; i++) g.Player.Bag.Add(part.Create(g));
        g.Log($"{f.Name}を解体した。" + (salvage == 0 ? "" : $"{part.Name}を{salvage}個回収。"));
        if (f.Plan.Kind is BuildingKind.Wall or BuildingKind.Pillar)
            Stability.Changed(g, f.X, f.Y, f.Z);
        else if (f.Plan.Kind == BuildingKind.Door) Sim.FlowChanged(g, f.X, f.Y, f.Z, g.Player);
        return true;
    }

    // Collapse destroys a wall and its lamp together. Keep stored armour
    // on the ground, without converting any of the destroyed structure to stock.
    public static void DestroyAt(Game g, int x, int y, int z)
    {
        long key = Game.Index(x, y, z);
        if (!g.Furnishings.Remove(key, out var work)) return;
        g.Sconces.Remove(key);
        var tile = g.At(x, y, z);
        if (tile.Flood == null || tile.BridgeMaterial != null) tile.Terrain = work.Support?.Original ?? work.Original;
        foreach (var item in work.Suits.Values)
        {
            (item.X, item.Y, item.Z) = (x, y, z);
            g.Ground.Add(item);
        }
        work.Suits.Clear();
    }

    public static bool Activate(Game g, Furnishing f)
    {
        if (!Reach(g, f) || f.Plan.Interval == 0 || g.Turn < f.NextUse) return false;
        var p = g.Player;
        if (f.Plan.Kind == BuildingKind.Mana && p.Mp >= p.MaxMp ||
            f.Plan.Kind == BuildingKind.Antidote && p.Poison == 0 && p.NervePoison == 0 && p.HiddenPoison == 0 ||
            f.Plan.Kind == BuildingKind.Ward && p.Protection >= f.Plan.Power * 4)
            return Fail(g, "今は効果を得られない。");
        f.NextUse = g.Turn + f.Plan.Interval;
        Flora.Apply(g, p, f.Plan.Effect, f.Plan.Power);
        return true;
    }

    public static bool Wearable(Item item) => item.Kind == Kind.Armor && item.Identified && !Markets.Unpaid(item) &&
        Slots.Contains(Gear.Slot(item));

    public static bool Hang(Game g, Furnishing rack, Item item)
    {
        if (!Reach(g, rack) || rack.Plan.Kind != BuildingKind.Rack || !Wearable(item) ||
            !g.Player.Bag.Contains(item) || !rack.Suits.TryAdd(Gear.Slot(item), item)) return false;
        g.Player.Bag.Remove(item);
        g.Log($"{item.Name}を防具立てに掛けた。");
        return true;
    }

    public static bool Take(Game g, Furnishing rack, WearSlot slot)
    {
        if (!Reach(g, rack) || rack.Plan.Kind != BuildingKind.Rack || !rack.Suits.TryGetValue(slot, out var item)) return false;
        if (!Society.CanCarry(g.Player, [item])) return Fail(g, Inventory.Full);
        rack.Suits.Remove(slot);
        g.Player.Bag.Add(item);
        g.Log($"{item.Name}を防具立てから取った。");
        return true;
    }

    public static bool Swap(Game g, Furnishing rack)
    {
        var p = g.Player;
        if (!Reach(g, rack) || rack.Plan.Kind != BuildingKind.Rack) return false;
        if (rack.Suits.Count == 0 && Slots.All(s => Gear.At(p, s) == null)) return Fail(g, "掛け替える防具がない。");
        if (rack.Suits.TryGetValue(WearSlot.Shield, out var shield) &&
            Hands.Conflict(p, WearSlot.Shield, shield) is { } reason) return Fail(g, reason);
        if (rack.Suits.Values.Any(i => i.Durability <= 0 || !Wearable(i)))
            return Fail(g, "装備できない防具を先に防具立てから取ろう。");
        // Validate the entire set first. No temporary bag space is required.
        foreach (var slot in Slots)
        {
            var old = Gear.At(p, slot);
            Gear.Set(p, slot, rack.Suits.GetValueOrDefault(slot));
            if (old == null) rack.Suits.Remove(slot);
            else rack.Suits[slot] = old;
        }
        Stats.Refresh(p);
        g.Log("防具立てと装備中の防具をまとめて掛け替えた。");
        return true;
    }
}
