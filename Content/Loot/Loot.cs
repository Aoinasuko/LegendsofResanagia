using System.Xml.Linq;

namespace Resanagia;

public enum LootSource { Both, Floor, Chest, Enemy }
public sealed record LootContext(LootSource Source, Site? Site, int Z, int Danger, int Level, Actor? Enemy, Actor? Killer);
public abstract class Loot_Behavior : DefinitionBehavior
{
    public virtual int Weight(Game game, LootContext context, int weight) => weight;
    public virtual void OnGenerated(Game game, LootContext context, Item item) { }
}

internal static class LootData
{
    internal sealed record Drop(string Id, LootSource Source, Kind? Category, string? Item, int Weight, int Count, int Min, int Max,
        int Danger, int MaxDanger, Role? Role, string? Species, SiteKind? Location, Rarity? Grade, Loot_Behavior? Behavior);
    static readonly List<Drop> rows = [];
    internal static int ChestEvery, TradeEvery, EnemyTradeEvery, MonsterEvery, KnownEvery;
    internal static string Chest = "", Provision = "";
    static int bonus, cap;
    static int[] thresholds = [];
    static string? Optional(XElement e, string name) => e.Attribute(name) == null ? null : e.Required(name);

    internal static void Load()
    {
        var root = XmlData.Root("Loot.xml", "Loot");
        root.Only("chestEvery", "tradeEvery", "enemyTradeEvery", "monsterEvery", "knownEvery", "chest", "provision",
            "dangerBonus", "maxDanger", "thresholds");
        ChestEvery = root.Number("chestEvery", 0, 10000);
        TradeEvery = root.Number("tradeEvery", 0, 10000);
        EnemyTradeEvery = root.Number("enemyTradeEvery", 0, 10000);
        MonsterEvery = root.Number("monsterEvery", 0, 10000);
        KnownEvery = root.Number("knownEvery", 0, 10000);
        Chest = root.Required("chest");
        Provision = root.Required("provision");
        if (ItemDefinitions.All.GetValueOrDefault(Chest)?.Kind != Kind.Container ||
            ItemDefinitions.All.GetValueOrDefault(Provision)?.Kind != Kind.Food)
            throw root.Error("chest に容器、provision に食料の ID が必要です。");
        bonus = root.Number("dangerBonus", 0, 100);
        cap = root.Number("maxDanger", 0, 1000);
        thresholds = root.Required("thresholds").Split(' ', StringSplitOptions.RemoveEmptyEntries)
            .Select(s => int.TryParse(s, out int v) && v >= 0 ? v : throw root.Error("希少度の境界値が不正です。")).ToArray();
        if (thresholds.Length != 4 || !thresholds.SequenceEqual(thresholds.Order()))
            throw root.Error("希少度の境界値を昇順で 4 件指定してください。");
        rows.Clear();
        foreach (var e in root.Elements())
        {
            e.Only("id", "source", "kind", "item", "none", "weight", "count", "minDepth", "maxDepth", "minDanger",
                "maxDanger", "role", "species", "site", "rarity", "class");
            var id = e.Required("id");
            Kind? kind = e.Attribute("kind") == null ? null : e.Choice<Kind>("kind");
            string? item = Optional(e, "item");
            Rarity? rarity = e.Attribute("rarity") == null ? null : e.Choice<Rarity>("rarity");
            if (e.Name != "Drop" || e.HasElements || rows.Any(r => r.Id == id) ||
                (kind.HasValue ? 1 : 0) + (item == null ? 0 : 1) + (e.Flag("none") ? 1 : 0) != 1 ||
                kind is > Kind.Scroll || rarity == Rarity.Unique ||
                item != null && (!ItemDefinitions.All.TryGetValue(item, out var def) || def.Kind == Kind.Blood))
                throw e.Error($"戦利品 {id} は通常の工房品種、品目 ID、none のいずれか一つです。唯一品を指定できません。");
            int min = e.IntOr("minDepth", 0, 0, 100), danger = e.IntOr("minDanger", 0, 0, 1000);
            rows.Add(new(id, e.Attribute("source") == null ? LootSource.Both : e.Choice<LootSource>("source"),
                kind, item, e.Number("weight", 0, 100000), e.IntOr("count", 1, 1, 32), min, e.IntOr("maxDepth", 100, min, 100),
                danger, e.IntOr("maxDanger", 1000, danger, 1000),
                e.Attribute("role") == null ? null : e.Choice<Role>("role"), Optional(e, "species"),
                e.Attribute("site") == null ? null : e.Choice<SiteKind>("site"), rarity, ModHooks.Bind<Loot_Behavior>(e)));
        }
    }

    internal static int Tier(Game g, int danger)
    {
        int score = g.Roll(100) + Math.Clamp(danger, 0, cap) * bonus;
        return thresholds.Count(t => score >= t);
    }

    internal static Drop? Choose(Game g, LootContext c)
    {
        int total = 0;
        var weights = new int[rows.Count];
        for (int i = 0; i < rows.Count; i++)
        {
            var r = rows[i];
            if (r.Source != LootSource.Both && r.Source != c.Source ||
                Math.Abs(c.Z) < r.Min || Math.Abs(c.Z) > r.Max || c.Danger < r.Danger || c.Danger > r.MaxDanger ||
                r.Role != null && r.Role != c.Enemy?.Role || r.Species != null && r.Species != c.Enemy?.Species ||
                r.Location != null && r.Location != c.Site?.Kind) continue;
            int w = r.Weight;
            if (r.Behavior is { } b && ModHooks.Enabled(b))
            {
                try { w = Math.Clamp(b.Weight(g, c, w), 0, 100000); }
                catch (Exception ex) { ModHooks.Failed(g, b, ex); }
            }
            total = checked(total + (weights[i] = w));
        }
        if (total == 0) return null;
        int roll = g.Roll(total);
        for (int i = 0; i < rows.Count; ++i) if ((roll -= weights[i]) < 0) return rows[i];
        return null;
    }

    internal static bool Chance(Game g, int every) => every > 0 && g.Roll(every) == 0;
}

public static partial class Society
{
    internal static List<Item> Treasure(Game g, LootContext context)
    {
        int tier = LootData.Tier(g, context.Danger);
        var r = LootData.Choose(g, context);
        List<Item> result = [];
        if (r == null || r.Category == null && r.Item == null) return result;
        if (r.Grade is { } grade) tier = (int)grade;
        for (int n = 0; n < r.Count; n++)
        {
            bool known = LootData.Chance(g, LootData.KnownEvery);
            Item item;
            if (r.Category is { } kind)
            {
                if (r.Grade is { } exact && !g.Catalog.Any(i => i.Kind == kind && i.Rarity == exact))
                {
                    // Build at the requested grade when the local workshops had no such discovery.
                    var pattern = g.Pick(g.Catalog.Where(i => i.Kind == kind).ToArray());
                    item = Design(g, ItemDefinitions.All[pattern.BaseId], exact, g.Year);
                    item.Identified = known;
                }
                else item = Copy(g, kind, tier, known);
            }
            else
            {
                var def = ItemDefinitions.All[r.Item!];
                item = def.Kind is Kind.Weapon or Kind.Armor || r.Grade != null && def.Kind <= Kind.Scroll
                    ? Design(g, def, (Rarity)tier, g.Year) : ModApi.CreateItem(g, def.Id);
                if (def.Kind is <= Kind.Scroll or Kind.Wand) item.Identified = known;
                if (r.Grade is { } rarity) item.Rarity = rarity;
            }
            ItemLevels.Apply(item, context.Level);
            if (r.Behavior is { } b && ModHooks.Enabled(b))
                try { b.OnGenerated(g, context, item); }
                catch (Exception ex) { ModHooks.Failed(g, b, ex); }
            result.Add(item);
        }
        return result;
    }
}
