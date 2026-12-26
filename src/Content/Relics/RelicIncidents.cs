using System.Text.Json.Serialization;

namespace Resanagia;

public partial class Item
{
    // The cause can concern a different place from the item's eventual vault.
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? RelicSource;
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public int RelicSourceId;
}

public static partial class Society
{
    enum Incident { War, Fall, PotionResearch, ArmorResearch }
    sealed record IncidentRule(int Chance, int StageBonus, string[] Origins);
    static Dictionary<Incident, IncidentRule> incidents = [];

    static void LoadIncidents()
    {
        var root = XmlData.Root("RelicIncidents.xml", "RelicIncidents");
        root.Only();
        Dictionary<Incident, IncidentRule> rules = [];
        HashSet<string> ids = [];
        foreach (var row in root.Elements())
        {
            row.Only("id", "chance", "stageBonus");
            var cause = row.Choice<Incident>("id");
            if (row.Name != "Event" || rules.ContainsKey(cause)) throw row.Error("事件の定義が不正か重複しています。");
            bool research = cause is Incident.ArmorResearch or Incident.PotionResearch;
            int bonus = row.IntOr("stageBonus", 0, 0, 100);
            if (bonus != 0 && !research) throw row.Error("stageBonus は研究のみに指定できます。");
            List<string> texts = [];
            foreach (var origin in row.Elements())
            {
                origin.Only("id", "origin");
                string id = origin.Required("id");
                if (origin.Name != "Origin" || origin.HasElements || !ids.Add(id)) throw origin.Error("来歴の定義が不正か重複しています。");
                string text = Loc.Xml("RelicIncidents", id, "origin", origin.Required("origin"));
                string rest = text.Replace("{name}", "").Replace("{nation}", "").Replace("{town}", "");
                if (research) rest = rest.Replace("{product}", "").Replace("{stage}", "");
                if (cause == Incident.War) rest = rest.Replace("{enemy}", "");
                if (rest.IndexOfAny(['{', '}']) >= 0) throw origin.Error("来歴に使えない置換語があります。");
                texts.Add(text);
            }
            if (texts.Count == 0) throw row.Error("来歴を一つ以上登録してください。");
            rules.Add(cause, new(row.Number("chance", 0, 100), bonus, texts.ToArray()));
        }
        foreach (var cause in Enum.GetValues<Incident>())
            if (!rules.ContainsKey(cause)) throw root.Error($"{cause} の定義がありません。");
        incidents = rules;
    }

    internal static void WarRelic(Game g, Nation attacker, Nation defender, Site border) =>
        IncidentRelic(g, Incident.War, attacker, border, enemy: defender);

    internal static void FallRelic(Game g, Nation fallen, Site lastHolding) =>
        IncidentRelic(g, Incident.Fall, fallen, lastHolding);

    internal static void ResearchRelic(Game g, Nation nation, Site town, Discovery discovery) =>
        IncidentRelic(g, discovery.Product.Kind == Kind.Potion ? Incident.PotionResearch : Incident.ArmorResearch,
            nation, town, discovery);

    static void IncidentRelic(Game g, Incident cause, Nation nation, Site town, Discovery? research = null, Nation? enemy = null)
    {
        // Research is replayed from its original dates after the political simulation.
        int year = research?.Product.Year ?? g.Year;
        int sourceId = research?.Product.Id ?? nation.Id;
        var rule = incidents[cause];
        int chance = Math.Min(100, rule.Chance + rule.StageBonus * ((research?.Stage ?? 1) - 1));
        string source = cause.ToString();
        if (chance == 0) return;
        // A nation can declare two wars in the same year.
        string draw = enemy == null ? source : $"{source}.{enemy.Id}";
        RelicRoll(g, draw, sourceId, year, () =>
        {
            if (g.Roll(100) >= chance) return;
            // Prefer the patron's own structures and nearby vaults open that year.
            // Later, the player might have blocked or occupied all safe squares.
            var vault = g.Sites.Where(s => s.Founded <= year && relicEvents.ContainsKey(s.Project))
                .OrderByDescending(s => s.NationId == nation.Id)
                .ThenBy(s => Math.Abs(s.X - town.X) + Math.Abs(s.Y - town.Y))
                .FirstOrDefault(s => Spaces(g, s, s.EndZ).Any(p => g.Occupant(p.X, p.Y, s.EndZ) == null));
            if (vault == null) return;
            var item = cause switch
            {
                Incident.War => CreateWonder(g, Kind.Scroll, year),
                Incident.Fall => CreateWonder(g, Kind.Container, year),
                Incident.PotionResearch => CreateWonder(g, Kind.Potion, year, ResearchBlessing(research!.Product)),
                Incident.ArmorResearch => ResearchArmor(g, research!.Product),
                _ => throw new InvalidOperationException()
            };
            if (item == null) return;
            item.WorkshopName = town.Name;
            item.Origin = (Wonders.Tool(item)?.FallOrigin ?? g.Pick(rule.Origins)).Replace("{nation}", nation.Name).Replace("{town}", town.Name)
                .Replace("{name}", GivenName(g)).Replace("{enemy}", enemy?.Name)
                .Replace("{product}", research?.Product.Label).Replace("{stage}", research?.Stage.ToString());
            PlaceRelic(g, vault, item, source, sourceId);
            if (year > g.HistoryYears) ReportEventRelic(g, vault);
        });
    }

    static Wonders.Blessing? ResearchBlessing(Item product) => product.Effect switch
    {
        "治癒" => Wonders.Blessing.Heal,
        "魔力" => Wonders.Blessing.Mana,
        "解毒" => Wonders.Blessing.Antidote,
        _ => product.Formula?.Effects.FirstOrDefault()?.Effect switch
        {
            Essence.Food => Wonders.Blessing.Meal,
            Essence.Light => Wonders.Blessing.Lamp,
            { } effect when Enum.TryParse<Wonders.Blessing>(effect.ToString(), out var blessing) => blessing,
            _ => null
        }
    };

    static Item ResearchArmor(Game g, Item product)
    {
        var item = Design(g, ItemDefinitions.All[product.BaseId], Rarity.Unique, product.Year,
            MaterialDefinitions.All[product.MaterialId]);
        item.Weight = product.Weight;
        item.Identified = g.Roll(4) == 0;
        return item;
    }
}
