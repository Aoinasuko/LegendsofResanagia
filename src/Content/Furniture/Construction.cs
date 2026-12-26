using System.Globalization;
using System.Xml.Linq;

namespace Resanagia;

internal enum BuildingKind { Wall, Door, Bed, Sconce, Rack, Mana, Antidote, Ward, Bridge, Pillar, Floor, Stairs, Shrine, Ornament, Workstation }

public abstract class Furniture_Behavior : DefinitionBehavior
{
    public virtual bool CanUse(Game game, Furnishing furniture, Actor user) => true;
    public virtual void OnBuilt(Game game, Furnishing furniture) { }
    public virtual void OnEntered(Game game, Furnishing furniture, Actor visitor) { }
    public virtual void OnUsed(Game game, Furnishing furniture, Actor user) { }
    public virtual void OnRemoved(Game game, Furnishing furniture, bool destroyed) { }
}

internal sealed record BuildingPlan(string Id, string Name, BuildingKind Kind, char Glyph, int Color,
    WorkshopPart[] Choices, int Units, PartCost[] Extras, Facility[] Teachers, int Power, int Interval)
{
    public WorkshopPart? Station { get; init; }
    public bool IsTerrain => Kind is BuildingKind.Wall or BuildingKind.Door or BuildingKind.Pillar or BuildingKind.Bridge || IsStorey;
    public Essence? CustomEffect { get; init; }
    public int Light { get; init; }
    public bool Bearing { get; init; }
    public Furniture_Behavior? Behavior { get; init; }
    public string Lesson => "furniture-" + Id;
    public bool IsStorey => Kind is BuildingKind.Floor or BuildingKind.Stairs;
    public bool Learned(Actor actor) => IsStorey || actor.Blueprints.Contains(Lesson);
    public string Description => Summary +
        (Bearing && Kind != BuildingKind.Pillar ? "\n" + Loc.T("Text.Stability.Summary.04") : "") +
        (Light > 0 && Kind != BuildingKind.Sconce ? "\n" + Loc.T("Extension.Light", Light) : "");
    string Summary => Kind switch
    {
        BuildingKind.Wall => Loc.T("Text.Construction.Description.01"),
        BuildingKind.Door => Loc.T("Text.Construction.Description.02"),
        BuildingKind.Pillar => Bearing ? Loc.T("Text.Construction.Description.03") : Loc.T("Extension.NoSupport"),
        BuildingKind.Bridge => Loc.T("Text.Construction.Description.04"),
        BuildingKind.Floor => Loc.T("Text.Construction.Description.05"),
        BuildingKind.Stairs => Loc.T("Text.Construction.Description.06"),
        BuildingKind.Bed => Loc.T("Text.Construction.Description.07"),
        BuildingKind.Sconce => Light == 5 ? Loc.T("Text.Construction.Description.08") : Loc.T("Extension.WallLight", Light),
        BuildingKind.Rack => Loc.T("Text.Construction.Description.09"),
        BuildingKind.Workstation => Loc.T("Station.Description"),
        BuildingKind.Ornament => Loc.T("Creation.Ornament"),
        _ => Loc.T("Text.Construction.Description.10", Flora.Amount(Effect, Power), Interval)
    };
    public Essence Effect => Kind switch
    {
        BuildingKind.Shrine => CustomEffect!.Value,
        BuildingKind.Mana => Essence.Mana,
        BuildingKind.Antidote => Essence.Antidote,
        BuildingKind.Ward => Essence.Ward,
        _ => throw new InvalidOperationException("この家具には発動効果がありません。")
    };
}

public sealed class Furnishing
{
    public string PlanId = "", MaterialId = "";
    public FurnitureDesign? Design;
    public int BuilderId, ShopOwnerId;
    public Item? StationItem;
    public bool Shared;
    public int X, Y, Z, FacingX, FacingY;
    public Terrain Original;
    public long NextUse;
    public Furnishing? Support;
    public Dictionary<WearSlot, Item> Suits = [];
    internal BuildingPlan Plan => Design?.Style ?? Construction.Plans[PlanId];
    internal string Name => StationItem?.Label ?? Design?.Name ?? MaterialDefinitions.All[MaterialId].Name + Loc.T("Text.Construction.Name.01") + Plan.Name;
    internal string Description => StationItem != null ? Loc.T(ShopOwnerId != 0 ? "Station.Shop" : "Station.Own") :
        Design?.Description ?? Plan.Description;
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
    public static IReadOnlyDictionary<string, BuildingPlan> Styles { get; private set; } = new Dictionary<string, BuildingPlan>();
    public static readonly WearSlot[] Slots =
        [WearSlot.Shield, WearSlot.Head, WearSlot.Body, WearSlot.Arms, WearSlot.Legs, WearSlot.Feet];

    public static void Load() => Read(XmlData.Root("Furniture.xml", "Furniture"));

    internal static void Read(XElement root)
    {
        root.Only("supportRadius");
        int radius = root.IntOr("supportRadius", 7, 7, 16);
        Dictionary<string, BuildingPlan> recipes = [], styles = [];
        foreach (var e in root.Elements())
        {
            if (e.Name != "Plan" && e.Name != "Design" || e.HasElements || !string.IsNullOrWhiteSpace(e.Value))
                throw e.Error("Plan か Design を指定してください。");
            var id = e.Required("id");
            if (recipes.ContainsKey(id) || styles.ContainsKey(id)) throw e.Error($"家具の ID「{id}」が重複しています。");
            var kind = e.Choice<BuildingKind>("kind");
            if (kind == BuildingKind.Workstation) throw e.Error("作業台は Workshop.xml の Bench で定義してください。");
            char symbol = e.Glyph();
            string color = e.Required("color");
            if (color.Length != 6 ||
                !int.TryParse(color, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var rgb))
                throw e.Error("color は RGB ６桁で指定してください。");
            if (e.Name == "Design")
            {
                e.Only("id", "name", "kind", "glyph", "color", "light", "class");
                if (kind is not (BuildingKind.Ornament or BuildingKind.Bed or BuildingKind.Rack))
                    throw e.Error("創作家具には Ornament、Bed、Rack のいずれかを指定してください。");
                styles.Add(id, new(id, e.Required("name"), kind, symbol, rgb, [], 1, [], [], 0, 0)
                {
                    Light = e.IntOr("light", 0, 0, 24),
                    Behavior = ModHooks.Bind<Furniture_Behavior>(e)
                });
                continue;
            }
            e.Only("id", "name", "kind", "glyph", "color", "groups", "units", "parts", "teachers", "power", "interval",
                "effect", "light", "supports", "class");
            var choices = new List<WorkshopPart>();
            foreach (string group in e.Required("groups").Split(' ', StringSplitOptions.RemoveEmptyEntries))
            {
                var parts = Workshop.Parts.Values.Where(p => p.Material.Matches(group) && p.Id == p.Material.Id && p.Bench != "").ToArray();
                if (parts.Length == 0 || parts.Any(choices.Contains)) throw e.Error($"不明または重複した材質系統 {group} です。");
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
            if (kind != BuildingKind.Shrine && e.Attribute("effect") != null)
                throw e.Error("effect は Shrine 専用です。");
            if (kind is BuildingKind.Floor or BuildingKind.Stairs or BuildingKind.Bridge &&
                (e.Attribute("light") != null || e.Attribute("supports") != null || e.Attribute("class") != null))
                throw e.Error("床・階段・橋には家具の属性を指定できません。");
            if (kind is BuildingKind.Wall or BuildingKind.Door or BuildingKind.Sconce && e.Attribute("supports") != null)
                throw e.Error("壁・扉・壁灯の支えは変更できません。");
            bool magic = kind is BuildingKind.Shrine or BuildingKind.Mana or BuildingKind.Antidote or BuildingKind.Ward;
            if (!magic && (e.Attribute("power") != null || e.Attribute("interval") != null))
                throw e.Error("power と interval は魔法家具専用です。");
            var plan = new BuildingPlan(id, e.Required("name"), kind, symbol, rgb, [.. choices],
                e.Number("units", 1, 99), [.. extras], [.. teachers], magic ? e.Number("power", 1, 35) : 0,
                magic ? e.Number("interval", 1, 34560) : 0)
            {
                CustomEffect = kind == BuildingKind.Shrine ? e.Choice<Essence>("effect") : null,
                Light = e.IntOr("light", kind == BuildingKind.Sconce ? 5 : 0, 0, 24),
                Bearing = e.Attribute("supports") == null ? kind == BuildingKind.Pillar : e.Flag("supports"),
                Behavior = ModHooks.Bind<Furniture_Behavior>(e)
            };
            recipes.Add(id, plan);
        }
        if (recipes.Count == 0) throw root.Error("工法がありません。");
        foreach (var plan in Workshop.Fixtures)
            if (styles.ContainsKey(plan.Id) || !recipes.TryAdd(plan.Id, plan))
                throw root.Error($"家具の ID「{plan.Id}」は作業台と重複しています。");
        Stability.Radius = radius;
        Styles = styles;
        Plans.Clear();
        foreach (var pair in recipes) Plans.Add(pair.Key, pair.Value);
    }

    public static Furnishing? At(Game g, int x, int y, int z) =>
        g.Inside(x, y) ? g.Furnishings.GetValueOrDefault(Game.Index(x, y, z)) : null;

    public static bool Occupies(Game g, int x, int y, int rx, int ry) =>
        g.Furnishings.Values.Any(f => f.Z == 0 && Math.Abs(f.X - x) <= rx && Math.Abs(f.Y - y) <= ry);

    internal static bool BedAt(Game g, int x, int y, int z) =>
        g.Inside(x, y) && (Heritage.At(g, x, y, z)?.Kind == DecorKind.寝台 ||
            g.Furnishings.Count != 0 && At(g, x, y, z)?.Plan.Kind == BuildingKind.Bed);

    public static bool Bed(Game g, Actor a)
    {
        if (g.Furnishings.Count == 0 && (a.Z != 0 || g.Interiors.Count == 0)) return false;
        if (BedAt(g, a.X, a.Y, a.Z)) return true;
        for (int y = a.Y - 1; y <= a.Y + 1; y++)
            for (int x = a.X - 1; x <= a.X + 1; x++)
                if ((x != a.X || y != a.Y) && BedAt(g, x, y, a.Z)) return true;
        return false;
    }

    public static bool Lit(Game g, int x, int y, int z)
    {
        foreach (long key in g.Sconces)
        {
            var lamp = g.Furnishings[key];
            int dx = x - lamp.X, dy = y - lamp.Y;
            if (lamp.Z == z && Math.Max(Math.Abs(dx), Math.Abs(dy)) <= lamp.Plan.Light &&
                (lamp.Plan.Kind != BuildingKind.Sconce || dx == 0 && dy == 0 || dx * lamp.FacingX + dy * lamp.FacingY > 0) &&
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
        g.Log(Loc.T("Log.Construction.Learn.01", teacher.DisplayName(g), plan.Name));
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
        if (!p.Alive || p.Distance(x, y) > 1 || !g.Inside(x, y)) return Loc.T("Text.Construction.Obstruction.01");
        // A new landing or floor can extend into air outside the generated level.
        if (plan.IsStorey) return Storeys.Obstruction(g, plan, x, y);
        if (!g.Inside(x, y, p.Z)) return p.Z > 0 ? Loc.T("Text.Construction.Obstruction.02") : Loc.T("Text.Construction.Obstruction.03");
        var tile = g.At(x, y, p.Z);
        if (tile.FloorMaterial != null && tile.Flood != null) return Loc.T("Text.Construction.Obstruction.04");
        var existing = At(g, x, y, p.Z);
        if (tile.Pillar != null) return Loc.T("Text.Construction.Obstruction.05");
        if (tile.FaithAltar is { } altar) return Loc.T("Text.Construction.Obstruction.08", Altars.Name(g, altar));
        if (plan.Kind == BuildingKind.Sconce)
            return existing?.Plan.Kind == BuildingKind.Wall && tile.Terrain == Terrain.Wall ?
                "" : Loc.T("Text.Construction.Obstruction.06");
        if (existing != null) return Loc.T("Text.Construction.Obstruction.07");
        if (Heritage.At(g, x, y, p.Z) is { } decor) return Loc.T("Text.Construction.Obstruction.08", decor.Name);
        if (p.Distance(x, y) == 0 && plan.Kind is BuildingKind.Wall or BuildingKind.Door)
            return Loc.T("Text.Construction.Obstruction.09");
        bool span = plan.Kind == BuildingKind.Bridge;
        if (span)
        {
            if (tile.BridgeMaterial != null) return Loc.T("Text.Construction.Obstruction.10");
            if (!tile.Open && !(p.Z == 0 && (tile.Aquatic || tile.Terrain == Terrain.Fall)))
                return Loc.T("Text.Construction.Obstruction.11");
            if (p.Distance(x, y) == 0 || g.At(p.X, p.Y, p.Z).Aquatic)
                return Loc.T("Text.Construction.Obstruction.12");
        }
        else if (tile.BridgeMaterial == null && tile.FloorMaterial == null)
        {
            var site = g.Site(tile.SiteId);
            bool reinforcement = plan.Bearing && tile.Terrain == Terrain.Floor &&
                (p.Z != 0 || site is { EndZ: not 0 });
            if (!reinforcement)
            {
                if (tile.SiteId != 0 && site is not { IsTown: true, PlayerFounded: true })
                    return Loc.T("Text.Construction.Obstruction.13");
                if (tile.Terrain is not (Terrain.Ground or Terrain.Grass or Terrain.Floor) ||
                    p.Z != 0 && !tile.Mine || tile.SiteId != 0 && tile.Terrain == Terrain.Floor)
                    return Loc.T("Text.Construction.Obstruction.14");
            }
        }
        if (tile.Up || tile.Down || tile.Facility != Facility.None || tile.BoardId != 0 || tile.BandId != 0 || tile.ShelfId != 0)
            return Loc.T("Text.Construction.Obstruction.15");
        if (g.Camps.Any(c => !c.Destroyed && Math.Max(Math.Abs(c.X - x), Math.Abs(c.Y - y)) <= 4 && p.Z == 0))
            return Loc.T("Text.Construction.Obstruction.16");
        if (g.Occupant(x, y, p.Z) != null || (!span && g.Ground.Any(i => i.X == x && i.Y == y && i.Z == p.Z)) ||
            Cooking.Burning(g, x, y, p.Z) || Discipline.At(g, x, y, p.Z) != null)
            return Loc.T("Text.Construction.Obstruction.17");
        if (Farming.At(g, x, y, p.Z) != null || g.Plots.ContainsKey(Game.Index(x, y, p.Z)) ||
            g.Colonies.ContainsKey(Game.Index(x, y, p.Z))) return Loc.T("Text.Construction.Obstruction.18");
        return "";
    }

    public static string Requirements(Game g, BuildingPlan plan, WorkshopPart part, int x, int y)
    {
        if (!plan.Learned(g.Player)) return Loc.T("Text.Construction.Requirements.01");
        if (!Supplied(g.Player, plan, part))
            return Loc.T("Text.Construction.Requirements.02");
        return Obstruction(g, plan, x, y);
    }

    public static bool Build(Game g, string id, string materialId, int x, int y)
    {
        var p = g.Player;
        if (!Plans.TryGetValue(id, out var plan) || !Workshop.Parts.TryGetValue(materialId, out var part))
            return Fail(g, Loc.T("Log.Construction.Build.01"));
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

        Place(g, plan, materialId, x, y);
        return true;
    }

    internal static void Place(Game g, BuildingPlan plan, string materialId, int x, int y, FurnitureDesign? design = null)
    {
        var p = g.Player;
        var tile = p.Z == 0 ? g.Pin(x, y) : g.At(x, y, p.Z);
        var work = plan.Station != null ? Workstations.Install(g, plan.Station.Create(g), x, y, p.Z, p.Id, 0) :
            new Furnishing { BuilderId = p.Id, PlanId = plan.Id, Design = design, MaterialId = materialId, X = x, Y = y, Z = p.Z, Original = tile.Terrain };
        long key = Game.Index(x, y, p.Z);
        if (plan.Kind == BuildingKind.Bridge) Bridges.Cover(tile, materialId);
        else if (plan.Station == null)
        {
            if (plan.Kind == BuildingKind.Sconce)
            {
                work.Support = g.Furnishings[key];
                work.FacingX = p.X - x;
                work.FacingY = p.Y - y;

            }
            else tile.Terrain = plan.Kind switch
            {
                BuildingKind.Wall => Terrain.Wall,
                BuildingKind.Door => Terrain.Door,
                _ => Terrain.Floor
            };
            if (plan.Kind == BuildingKind.Door)
            {
                tile.DoorOpen = tile.DoorLocked = false;
                tile.DoorShopId = 0;
            }
            g.Furnishings[key] = work;
            if (plan.Light > 0) g.Sconces.Add(key);
            else g.Sconces.Remove(key);
            if (plan.Behavior is { } handler) WorldMod.Notify(g, handler, () => handler.OnBuilt(g, work));
        }
        Talents.Train(g, p, Talent.道具製作);
        g.Log(Loc.T("Log.Construction.Build.02", work.Name));
        if (plan.Bearing || plan.Kind is BuildingKind.Wall or BuildingKind.Pillar or BuildingKind.Bridge)
            Stability.Changed(g, x, y, p.Z);
    }

    static bool Reach(Game g, Furnishing f) => g.Player.Alive && g.Player.Distance(f.X, f.Y, f.Z) <= 1 &&
        At(g, f.X, f.Y, f.Z) == f;

    public static bool Dismantle(Game g, Furnishing f)
    {
        if (!Reach(g, f)) return false;
        if (f.StationItem != null) return Workstations.Recover(g, f);
        if (f.Suits.Count > 0) return Fail(g, Loc.T("Log.Construction.Dismantle.01"));
        int salvage = f.Plan.Units / 2;
        if (salvage > 0 && !Society.CanCarry(g.Player, [new() { Kind = Kind.Resource, BaseId = "stock-" + f.MaterialId }]))
            return Fail(g, Inventory.Full);
        long key = Game.Index(f.X, f.Y, f.Z);
        g.Sconces.Remove(key);
        if (f.Support != null)
        {
            if (f.Support.Plan.Light > 0) g.Sconces.Add(key);
            g.Furnishings[key] = f.Support;
        }
        else
        {
            g.Furnishings.Remove(key);
            var tile = g.At(f.X, f.Y, f.Z);
            if (tile.Flood == null || tile.BridgeMaterial != null) tile.Terrain = f.Original;
        }
        string message = Loc.T("Log.Construction.Dismantle.02", f.Name);
        if (salvage > 0)
        {
            var part = Workshop.Parts[f.MaterialId];
            for (int i = 0; i < salvage; i++) g.Player.ReceiveItem(part.Create(g));
            message += Loc.T("Log.Construction.Dismantle.03", part.Name, salvage);
        }
        g.Log(message);
        Removed(g, f, false);
        if (f.Plan.Bearing || f.Plan.Kind is BuildingKind.Wall or BuildingKind.Pillar)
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
        Removed(g, work, true);
        if (work.Support != null) Removed(g, work.Support, true);
    }

    internal static void Removed(Game g, Furnishing f, bool destroyed)
    {
        if (f.Plan.Behavior is { } handler) WorldMod.Notify(g, handler, () => handler.OnRemoved(g, f, destroyed));
    }

    internal static void Enter(Game g, Actor a)
    {
        if (a.Alive && At(g, a.X, a.Y, a.Z) is { } f && f.Plan.Behavior is { } handler)
            WorldMod.Notify(g, handler, () => handler.OnEntered(g, f, a));
    }

    public static bool Activate(Game g, Furnishing f)
    {
        if (!Reach(g, f) || f.Plan.Interval == 0 || g.Turn < f.NextUse) return false;
        var p = g.Player;
        if (f.Plan.Kind == BuildingKind.Mana && p.Mp >= p.MaxMp ||
            f.Plan.Kind == BuildingKind.Antidote && p.Poison == 0 && p.NervePoison == 0 && p.HiddenPoison == 0 ||
            f.Plan.Kind == BuildingKind.Ward && p.Protection >= f.Plan.Power * 4)
            return Fail(g, Loc.T("Log.Construction.Activate.01"));
        var handler = f.Plan.Behavior;
        if (handler != null && !WorldMod.Try(g, handler, false, () => handler.CanUse(g, f, p))) return false;
        f.NextUse = g.Turn + f.Plan.Interval;
        Flora.Apply(g, p, f.Plan.Effect, f.Plan.Power);
        if (handler != null) WorldMod.Notify(g, handler, () => handler.OnUsed(g, f, p));
        return true;
    }

    public static bool Wearable(Item item) => item.Kind == Kind.Armor && item.Identified && !Markets.Unpaid(item) &&
        Slots.Contains(Gear.Slot(item));

    public static bool Hang(Game g, Furnishing rack, Item item)
    {
        if (!Reach(g, rack) || rack.Plan.Kind != BuildingKind.Rack || !Wearable(item) ||
            !g.Player.Bag.Contains(item) || !rack.Suits.TryAdd(Gear.Slot(item), item)) return false;
        g.Player.Bag.Remove(item);
        g.Log(Loc.T("Log.Construction.Hang.01", item.Label));
        return true;
    }

    public static bool Take(Game g, Furnishing rack, WearSlot slot)
    {
        if (!Reach(g, rack) || rack.Plan.Kind != BuildingKind.Rack || !rack.Suits.TryGetValue(slot, out var item)) return false;
        if (!Society.CanCarry(g.Player, [item])) return Fail(g, Inventory.Full);
        rack.Suits.Remove(slot);
        g.Player.ReceiveItem(item);
        g.Log(Loc.T("Log.Construction.Take.01", item.Label));
        return true;
    }

    public static bool Swap(Game g, Furnishing rack)
    {
        var p = g.Player;
        if (!Reach(g, rack) || rack.Plan.Kind != BuildingKind.Rack) return false;
        if (rack.Suits.Count == 0 && Slots.All(s => Gear.At(p, s) == null)) return Fail(g, Loc.T("Log.Construction.Swap.01"));
        foreach (var slot in Slots)
            if (Gear.At(p, slot) is { Cursed: true } bound) return Fail(g, EquipmentCurse.Blocked(bound));
        if (rack.Suits.TryGetValue(WearSlot.Shield, out var shield) &&
            Hands.Conflict(p, WearSlot.Shield, shield) is { } reason) return Fail(g, reason);
        if (rack.Suits.Values.Any(i => i.Durability <= 0 || !Wearable(i)))
            return Fail(g, Loc.T("Log.Construction.Swap.02"));
        // Validate the entire set first. No temporary bag space is required.
        List<(WearSlot Slot, Item Item)> removed = [], equipped = [];
        foreach (var slot in Slots)
        {
            var old = Gear.At(p, slot);
            var next = rack.Suits.GetValueOrDefault(slot);
            Gear.Set(p, slot, next);
            if (old != null) removed.Add((slot, old));
            if (next != null)
            {
                p.RecordAcquisition(next);
                equipped.Add((slot, next));
            }
            if (old == null) rack.Suits.Remove(slot);
            else rack.Suits[slot] = old;
        }
        Stats.Refresh(p);
        foreach (var (slot, item) in removed) ModHooks.Equipment(g, p, item, slot, false);
        foreach (var (slot, item) in equipped) ModHooks.Equipment(g, p, item, slot, true);
        g.Log(Loc.T("Log.Construction.Swap.03"));
        return true;
    }
}
