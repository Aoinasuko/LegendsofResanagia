namespace Resanagia;

internal sealed partial class Adventure
{
    static string ItemSuffix(Item item)
    {
        if (item.MaxReads > 0) return " " + Loc.T("ItemPage.Reads", item.ReadsLeft);
        return Journals.IsPage(item) && Journals.Count(item) is { Length: > 0 } count ? " " + count : "";
    }

    // Damage modifiers such as slaying a particular species depend on the
    // eventual target. Only unconditional contributions belong in the totals.
    (int Attack, int Defense) ItemRatings(Item item)
    {
        if (item.Kind == Kind.Arrow) return (item.Power, 0);
        if (item.Kind is not (Kind.Weapon or Kind.Armor) || item.Durability <= 0) return (0, 0);
        int Bonus(string name) => item.Affixes.Where(a => a.Kind == AffixKind.Bonus && a.Target == name).Sum(a => a.Value);
        int attack = Bonus("攻撃") + Stats.CombatContribution(P, item, Stat.筋力);
        int defense = Bonus("防御") + Stats.CombatContribution(P, item, Stat.耐久);
        if (item.Kind == Kind.Weapon) attack += Society.WeaponPower(P, item);
        else defense += Society.EquipmentPower(item);
        return (attack, defense);
    }

    static string ItemType(Item i) => i.Kind switch
    {
        Kind.Weapon => Loc.T(Gear.TwoHands(i) ? "ItemPage.TwoHands" : "ItemPage.OneHand"),
        Kind.Armor => Loc.T("ItemPage.Armor", Gear.Slot(i) == WearSlot.Ring
            ? Loc.T("Text.Gear.Details.06") : Gear.Label(Gear.Slot(i))),
        Kind.Gold => Loc.T("ItemPage.Coin"),
        Kind.Tool when Smithing.IsBench(i) => Loc.T("ItemPage.Furniture"),
        Kind.Container when i.BaseId is "box" or "chest" => Loc.T("ItemPage.Furniture"),
        _ => Loc.T("ItemPage.Type", ItemPrefixes.KindName(i.Kind))
    };

    string ItemOverview(Item i, int attack, int defense)
    {
        var lines = new List<string> { $"{Symbol(i)} {i.Label}{ItemSuffix(i)}" };
        if (i.Identified) lines.Add(Loc.T("ItemPage.Rank", Rarities[(int)i.Rarity], i.Level));
        lines.Add(Loc.T("ItemPage.Price", i.Kind == Kind.Gold ? i.Coins : i.Price, Inventory.Kg(Inventory.Mass(i))));
        if (Markets.Tag(i).Trim() is { Length: > 0 } mark) lines.Add(mark);
        if (i.Trap is { Found: true } trap) lines.Add(TrapInfo(trap));
        if ((i.Identified || i.Kind != Kind.Container) && Freshness.Description(i) is { Length: > 0 } freshness)
            lines.Add(freshness);
        if (i.Identified)
        {
            if (i.Durability < 100) lines.Add(Loc.T("ItemPage.Condition", i.Durability));
            if (attack != 0 || i.Kind is Kind.Weapon or Kind.Arrow) lines.Add(Loc.T("ItemPage.Attack", attack));
            if (defense != 0 || i.Kind == Kind.Armor) lines.Add(Loc.T("ItemPage.Defense", defense));
            if (i.Kind == Kind.Food) lines.Add(Loc.T("ItemPage.Hunger", Math.Min(i.Power, 100)));
        }
        lines.Add("");
        lines.Add(ItemType(i));
        if (i.Identified && MaterialDefinitions.Of(i) is { } m)
        {
            bool vulnerable = i.Rarity != Rarity.Unique;
            bool water = m.WaterWeak && i.Kind is Kind.Potion or Kind.Scroll or Kind.Book;
            lines.Add(Loc.T("ItemPage.Material", Loc.Xml("Materials", m.Id, "name", m.Name)));
            lines.Add(Loc.T(vulnerable && m.Burns ? "ItemPage.Burns" : "ItemPage.Fireproof"));
            lines.Add(Loc.T(vulnerable && water ? "ItemPage.ColdWeak" : "ItemPage.Coldproof"));
            lines.Add(Loc.T(vulnerable && m.Brittle ? "ItemPage.Fragile" : "ItemPage.Solid"));
            lines.Add(Loc.T(vulnerable && m.Corrodes ? "ItemPage.Corrodes" : "ItemPage.Stainless"));
            lines.Add(Loc.T(m.Conductive ? "ItemPage.Conducts" : "ItemPage.Insulator"));
            if (Enhancement.Details(i) is { Length: > 0 } protection) lines.Add(protection);
            if (i.Rarity != Rarity.Unique && ItemDefinitions.Behavior(i) is Item_Expedition { Wear: > 0 } tool)
                lines.Add(Loc.T("Daily.Uses", (i.Durability + tool.Wear - 1) / tool.Wear + (i.Durability > 0 ? i.Enhancement : 0)));
        }
        if (!i.Identified || PlantKnowledge.Hidden(i))
        {
            lines.Add("");
            lines.Add(Loc.T("ItemPage.Unknown"));
            if (!i.Identified) lines.Add(Loc.T("Text.SocietyEquipment.Describe.03", SocialServices.Appraisal));
        }
        return string.Join("\n", lines);
    }

    string ItemHistory(Item i)
    {
        // A relic's find site is not necessarily where it was created.
        bool dated = i.Year > 0 || i.Rarity == Rarity.Unique;
        string unknown = Loc.T("ItemPage.Missing");
        string where = i.WorkshopName;
        var source = i.Identified && i.Effect is not ("白紙" or "毒液" or "水") && i.Formula is { Year: > 0 } f ? f : null;
        bool formulaOrigin = source != null && where.Length == 0 && i.Rarity != Rarity.Unique &&
            i.Kind is Kind.Potion or Kind.Scroll or Kind.Book;
        int year = formulaOrigin ? source!.Year : i.Year;
        if (formulaOrigin) where = g.Site(source!.SiteId)?.Name ?? unknown;
        var lines = new List<string>
        {
            Loc.T("ItemPage.Date", dated || formulaOrigin ? Society.HistoryDate(year) : unknown, where.Length == 0 ? unknown : where)
        };
        if (i.Identified)
        {
            bool intact = i.Effect is not ("白紙" or "毒液" or "水") && !PlantKnowledge.Hidden(i);
            lines.Add(Loc.T("ItemPage.Recipe", intact && i.Recipe.Length > 0 ? i.Recipe : unknown));
            if (!formulaOrigin && source != null)
                lines.Add(Loc.T("ItemPage.Research", source.Name, Society.HistoryDate(source.Year), g.Site(source.SiteId)?.Name ?? unknown));
        }
        lines.Add("");
        lines.Add(Loc.T("ItemPage.History"));
        int heading = lines.Count;
        if (i.Origin.Length > 0) lines.Add(i.Origin);
        if (i.Identified && i.WorkshopStory.Length > 0 && i.WorkshopStory != i.Origin) lines.Add(i.WorkshopStory);
        if (lines.Count == heading) lines.Add(unknown);
        return string.Join("\n", lines);
    }

    string ItemPages(Item i, bool carried = false)
    {
        var (attack, defense) = i.Identified ? ItemRatings(i) : (0, 0);
        List<string> pages = [ItemOverview(i, attack, defense)];
        if (!i.Identified)
        {
            if (i.MaxReads > 0) pages[0] += "\n\n" + ReadingNotes(i).Trim();
            if (Journals.Reference(i) is { Length: > 0 } entry && !PlantKnowledge.Hidden(i)) pages.Add(entry.Trim());
            if (carried && i.Origin.Length > 0) pages.Add(ItemHistory(i));
            return string.Join('\f', pages);
        }

        // Keep a trigger, its strength and its explanation together. Repeat the
        // heading after a page break even when the trigger hasn't changed.
        string text = "", previous = "";
        int count = 0;
        foreach (var (key, description) in ItemEffects(i, attack))
        {
            if (string.IsNullOrWhiteSpace(description)) continue;
            string body = description.Trim();
            string titled = Loc.T("ItemPage." + key) + "\n" + body;
            string candidate = text.Length == 0 ? titled : text + "\n\n" + (key == previous ? body : titled);
            if (count > 0 && (count == 3 || Grid.Lines(candidate, DetailWidth).Count() > DetailHeight - 2))
            {
                pages.Add(text);
                count = 0;
                candidate = titled;
            }
            text = candidate;
            previous = key;
            count++;
        }
        if (text.Length > 0) pages.Add(text);
        pages.Add(ItemHistory(i));
        return string.Join('\f', pages);
    }
}
