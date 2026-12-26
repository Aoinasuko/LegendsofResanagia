namespace Resanagia;

public abstract class Kit_Behavior : DefinitionBehavior
{
    public virtual bool Eligible(Game game, string species, string background) => true;
    public virtual int HomeScore(Game game, Site town) => 0;
    public virtual void OnGranted(Game game, Actor hero) { }
}

internal static class StartingKits
{
    internal sealed record Grant(WearSlot? Slot, string? Item, Kind? Kind, string? Effect, int Count);
    internal sealed record Kit(string Id, int Gold, string? Story, string? Race, string? Background, SiteKind? Home,
        int Priority, List<Grant> Items, Dictionary<string, int> Skills, Kit_Behavior? Handler);
    static readonly List<Kit> kits = [];
    static Kit fallback = null!;

    public static void Load()
    {
        var root = XmlData.Root("StartingKits.xml", "StartingKits");
        root.Only("default");
        kits.Clear();
        foreach (var e in root.Elements())
        {
            e.Only("id", "gold", "scenario", "species", "background", "home", "priority", "class");
            string id = e.Required("id");
            string? story = (string?)e.Attribute("scenario"), species = (string?)e.Attribute("species");
            SiteKind? site = e.Attribute("home") == null ? null : e.Choice<SiteKind>("home");
            if (e.Name != "Kit" || kits.Any(k => k.Id == id) || site is > SiteKind.Tribe ||
                story != null && !Scenarios.All.Any(s => s.Id == story) ||
                species != null && !Family.HasRace(species))
                throw e.Error($"旅支度 {id} の物語・種族・開始地点または重複を確認してください。");
            var kit = new Kit(id, e.Number("gold", 0, 1000000), story, species, (string?)e.Attribute("background"), site,
                e.IntOr("priority", 0, -10000, 10000), [], [], ModHooks.Bind<Kit_Behavior>(e));
            foreach (var line in e.Elements())
            {
                if (line.HasElements) throw line.Error("子要素は使用できません。");
                if (line.Name == "Skill")
                {
                    line.Only("id", "points");
                    string skill = line.Required("id");
                    if (!ModApi.ActionSkills.Contains(skill) || !kit.Skills.TryAdd(skill, line.Number("points", 1, 100000)))
                        throw line.Error($"行動技能 {skill} が不明または重複しています。");
                    continue;
                }
                string? item = (string?)line.Attribute("item");
                ItemDef? def = item == null ? null : ItemDefinitions.All.GetValueOrDefault(item);
                if (item != null && (def == null || def.Kind == Kind.Blood)) throw line.Error($"支給できない品目です。{item}");
                if (line.Name == "Equip")
                {
                    line.Only("slot", "item");
                    var slot = line.Choice<WearSlot>("slot");
                    if (slot == WearSlot.Pet || kit.Items.Any(i => i.Slot == slot) ||
                        def == null && slot is not (WearSlot.MainHand or WearSlot.Body))
                        throw line.Error($"装備枠 {slot} が不正または重複しています。");
                    if (def != null)
                    {
                        var sample = def.Create(0, def.Materials[0]);
                        var part = Gear.Slot(sample);
                        if (def.Kind is not (Kind.Weapon or Kind.Armor) || part != slot &&
                            !(slot == WearSlot.LeftRing && part == WearSlot.Ring) &&
                            !(slot == WearSlot.OffHand && part == WearSlot.MainHand && !Gear.TwoHands(sample)))
                            throw line.Error($"{item} は {slot} に装備できません。");
                    }
                    kit.Items.Add(new(slot, item, slot == WearSlot.MainHand ? Kind.Weapon : Kind.Armor, null, 1));
                }
                else if (line.Name == "Supply")
                {
                    line.Only("item", "count", "kind", "effect");
                    Kind? kind = line.Attribute("kind") == null ? null : line.Choice<Kind>("kind");
                    string? effect = (string?)line.Attribute("effect");
                    if (item == null && (kind == null || kind > Kind.Scroll ||
                        !ItemDefinitions.All.Values.Any(i => i.Kind == kind && (effect == null || i.Effect == effect))) ||
                        item != null && (kind != null || effect != null)) throw line.Error("工房の品種・効能か品目 ID を指定してください。");
                    kit.Items.Add(new(null, item, kind, effect, line.IntOr("count", 1, 1, 99)));
                }
                else throw line.Error("Equip、Supply、Skill を指定してください。");
            }
            kits.Add(kit);
        }
        fallback = kits.SingleOrDefault(k => k.Id == root.Required("default")) ?? throw root.Error("既定の旅支度が必要です。");
        if (fallback.Story != null || fallback.Race != null || fallback.Background != null)
            throw root.Error("既定の旅支度には条件を指定できません。");
    }

    public static Kit Select(Game game, string species, string background)
    {
        foreach (var k in kits.Where(k => k != fallback).OrderByDescending(k => k.Priority))
        {
            if (k.Story != null && k.Story != game.ScenarioId || k.Race != null && k.Race != species ||
                k.Background != null && !background.Contains(k.Background, StringComparison.Ordinal)) continue;
            if (k.Handler is not { } h) return k;
            if (ModHooks.Enabled(h))
                try { if (h.Eligible(game, species, background)) return k; }
                catch (Exception ex) { ModHooks.Failed(game, h, ex); }
        }
        return fallback;
    }

    public static Site Home(Game game, Kit kit)
    {
        var towns = game.Sites.Where(t => t.IsTown).ToList();
        var safe = towns.Where(t => !game.Actors.Any(a => a.Alive && a.Hostile && a.Distance(t.X, t.Y, 0) <= 8)).ToList();
        var pool = safe.Count > 0 ? safe : towns;
        if (kit.Home != null && pool.Any(t => t.Kind == kit.Home)) pool = pool.Where(t => t.Kind == kit.Home).ToList();
        if (kit.Handler is { } h && ModHooks.Enabled(h))
            try { return pool.MaxBy(t => h.HomeScore(game, t))!; }
            catch (Exception ex) { ModHooks.Failed(game, h, ex); }
        return pool.First();
    }
}

public static partial class Society
{
    internal static void StartingKit(Game g, StartingKits.Kit kit)
    {
        var p = g.Player;
        p.Gold = 0;
        foreach (var (id, points) in kit.Skills) p.ActionUses[id] = points;
        List<(Item Item, WearSlot Slot)> worn = [];
        foreach (var line in kit.Items)
            for (int n = 0; n < line.Count; n++)
            {
                Item item;
                if (line.Item != null)
                {
                    var def = ItemDefinitions.All[line.Item];
                    item = def.Kind is Kind.Weapon or Kind.Armor ? Design(g, def, Rarity.Common, g.Year)
                        : ModApi.CreateItem(g, def.Id);
                }
                else if (line.Effect != null && !g.Catalog.Any(i => i.Kind == line.Kind && i.Effect == line.Effect))
                {
                    var def = ItemDefinitions.All.Values.First(i => i.Kind == line.Kind && i.Effect == line.Effect);
                    item = ModApi.CreateItem(g, def.Id);
                }
                else item = Copy(g, line.Kind!.Value, effect: line.Effect, basic: line.Slot != null);
                if (line.Slot is { } slot && Gear.At(p, slot) == null && Hands.Conflict(p, slot, item) == null)
                {
                    Gear.Set(p, slot, item);
                    p.RecordAcquisition(item);
                    worn.Add((item, slot));
                }
                else if (CanCarry(p, [item])) p.ReceiveItem(item);
                else DropAt(g, p, item);
            }
        p.ReceiveGold(g, kit.Gold);
        Stats.Refresh(p, true);
        foreach (var (item, slot) in worn) ModHooks.Equipment(g, p, item, slot, true);
        if (kit.Handler is { } h && ModHooks.Enabled(h))
            try { h.OnGranted(g, p); }
            catch (Exception ex) { ModHooks.Failed(g, h, ex); }
    }
}
