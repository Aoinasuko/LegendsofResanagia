namespace Resanagia;

public static partial class Society
{
    static string[] NamesStart => Vocabulary.Get("SocietyTown.NamesStart");
    static string[] NamesEnd => Vocabulary.Get("SocietyTown.NamesEnd");
    static string[] ClanEnd => Vocabulary.Get("SocietyTown.ClanEnd");
    static string[] Skin => Vocabulary.Get("SocietyTown.Skin");
    static string[] Traits => Vocabulary.Get("SocietyTown.Traits");
    static string[] Bio => Vocabulary.Get("SocietyTown.Bio");
    internal static string AppearanceOf(Func<string[], string> pick) =>
        Loc.T("Gen.Person", pick(Pigments), pick(Skin), pick(Pigments), pick(Traits));

    static readonly string[] PrimitiveStories =
    [
        "Primitive.Bio.Hunt", "Primitive.Bio.Gather", "Primitive.Bio.Fish", "Primitive.Bio.Sew",
        "Primitive.Bio.Flint", "Primitive.Bio.Herbs", "Primitive.Bio.Smoke", "Primitive.Bio.Fence"
    ];

    static string GivenName(Game g) => g.Pick(NamesStart) + g.Pick(NamesEnd);

    // Keep the usual race draw so the next villager's name doesn't change.
    internal static CreatureDefinition ResidentType(Site? site, CreatureDefinitions.People roll) =>
        site is { Primitive: true, IsTown: true } ? CreatureDefinitions.Find("人間") ?? roll.Type : roll.Type;

    static Actor Person(Game g, Site s, int x, int y, Role role, Facility facility, int z = 0)
    {
        string name;
        do name = $"{GivenName(g)}・{g.Pick(NamesStart)}{g.Pick(ClanEnd)}";
        while (g.Actors.Any(a => a.Name == name));
        var race = ResidentType(s, g.Pick(CreatureDefinitions.Residents));
        var job = CreatureDefinitions.Jobs[role];
        var a = new Actor
        {
            Id = g.Id(),
            SiteId = s.Id,
            X = x,
            Y = y,
            Z = z,
            HomeX = x,
            HomeY = y,
            HomeZ = z,
            Role = role,
            Facility = facility,
            Name = name,
            Age = Family.Age(g, race.Name),
            Description = AppearanceOf(g.Pick),
            Background = s.Primitive && s.IsTown ? Loc.T(g.Pick(PrimitiveStories)) : Loc.T("Gen.Bio", g.Pick(Bio)),
            Gold = g.Roll(3, 18),
            Affinity = g.Roll(-5, 16),
            Knowledge = g.Roll(100) switch { < 3 => 3, < 25 => 2, _ => 1 }
        };
        race.Apply(a);
        Passives.Roll(g, a);
        Speeds.Assign(g, a);
        Family.Person(g, a);
        a.Affinity = Personality.FirstContact(a, a.Affinity);
        a.Attack = job.Attack == job.MaxAttack ? job.Attack : g.Roll(job.Attack, job.MaxAttack + 1);
        a.Defense = job.Defense;
        a.Color = job.Colors.Length == 1 ? job.Colors[0] : g.Pick(job.Colors);
        ItemLevels.Spawn(g, a, true, race);
        if (role == Role.Merchant) Restock(g, a);
        if (g.WildWorld) Tactics.Supply(g, a);
        g.AddInhabitant(a);
        return a;
    }

    static readonly (string Base, string Material)[] HuntingWeapons =
        [("axe", "flint"), ("axe", "basalt"), ("spear", "oak"), ("spear", "flint"), ("dagger", "obsidian")];
    static readonly (string Base, string Material)[] HuntingArmor =
        [("clothes", "deerhide"), ("tunic", "boarhide"), ("coat", "wolfPelt"), ("coat", "bearPelt"), ("cuirass", "oak")];

    internal static Item? HuntingGear(Game g, Site village, Actor owner, Kind kind, Rarity rarity)
    {
        var rng = ModApi.RandomFor(g, "Village.HuntingGear", owner.Id, (int)kind);
        var patterns = kind == Kind.Weapon ? HuntingWeapons : HuntingArmor;
        var (id, material) = patterns[rng.Next(patterns.Length)];
        if (!ItemDefinitions.All.TryGetValue(id, out var def) || def.Kind != kind || !Gear.Starter(id) ||
            def.Materials.FirstOrDefault(m => m.Id == material) is not { } mat) return null;

        // Use the normal workshop rules without consuming world generation rolls.
        uint state = g.State;
        try
        {
            g.State = (uint)rng.Next() | 1u;
            var item = Design(g, def, rarity, g.Year, mat);
            item.WorkshopName = village.Name;
            return item;
        }
        finally { g.State = state; }
    }

    internal static void Restock(Game g, Actor a)
    {
        List<Item> stock = a.Bag;
        switch (a.Facility)
        {
            case Facility.Smith:
                for (int tier = 0; tier <= 3; tier++)
                {
                    stock.Add(Copy(g, Kind.Weapon, tier, basic: true));
                    stock.Add(Copy(g, Kind.Armor, tier, basic: true));
                }
                foreach (var group in g.Catalog.Where(i => i.Kind == Kind.Armor && Gear.Slot(i) != WearSlot.Body ||
                    i.Kind == Kind.Weapon && Gear.Range(i) > 1).GroupBy(i => Gear.Slot(i)))
                {
                    // Vary local patterns without changing the history or population random stream.
                    var choices = group.OrderBy(i => i.Price).DistinctBy(i => i.BaseId).ToArray();
                    var item = choices[a.SiteId % choices.Length].MakeCopy(g, true);
                    Gear.Enchant(g, item);
                    stock.Add(item);
                }
                break;
            case Facility.Magic:
                foreach (string spell in ItemDefinitions.Spells)
                {
                    if (FixedFormulas.Stock(spell, Kind.Book)) stock.Add(Copy(g, Kind.Book, effect: spell));
                    if (FixedFormulas.Stock(spell, Kind.Scroll) && Discipline.CanInscribe(g, spell, Kind.Scroll)) stock.Add(Copy(g, Kind.Scroll, g.Roll(1, 4), effect: spell));
                }
                stock.Add(Copy(g, Kind.Book, g.Roll(2, 4)));
                stock.Add(Copy(g, Kind.Potion, effect: "魔力"));
                stock.Add(Copy(g, Kind.Potion, effect: "変異"));
                break;
            case Facility.Market:
                stock.AddRange(ItemDefinitions.Tributes.Select(t => ItemDefinitions.Supply(g, t.Id)));
                stock.Add(Copy(g, Kind.Potion, effect: "治癒"));
                stock.Add(Copy(g, Kind.Potion, effect: "解毒"));
                stock.AddRange([ItemDefinitions.Supply(g, "torch"), ItemDefinitions.Supply(g, "torch")]);
                foreach (var container in ItemDefinitions.All.Values.Where(t => t.Kind == Kind.Container))
                    stock.Add(ItemDefinitions.Supply(g, container.Id));
                foreach (var food in ItemDefinitions.Foods) stock.Add(ItemDefinitions.Supply(g, food.Id));
                break;
            default: // Tavern
                foreach (var food in ItemDefinitions.Foods) stock.Add(ItemDefinitions.Supply(g, food.Id));
                stock.Add(Copy(g, Kind.Potion, effect: "治癒"));
                stock.Add(Copy(g, Kind.Potion, g.Roll(1, 4)));
                break;
        }
    }

    public static void PopulateTown(Game g, Site site)
    {
        if (!site.IsTown) return;
        Dictionary<Facility, List<(int X, int Y)>> cells = [];
        List<(int X, int Y)> doors = [];
        foreach (var (x, y, t) in g.Cells(site, 0))
        {
            if (t.Terrain == Terrain.Door) doors.Add((x, y));
            if (t.Facility == Facility.None || !t.Walkable || t.Terrain == Terrain.Door ||
                g.Occupant(x, y, 0) != null || g.Player.Distance(x, y, 0) == 0) continue;
            if (!cells.ContainsKey(t.Facility)) cells[t.Facility] = [];
            cells[t.Facility].Add((x, y));
        }
        foreach (var (room, open) in cells)
        {
            // Place shopkeepers and recruits by the entrance even when a building
            // has been rotated, widened, or moved to the far side of the street.
            var door = doors.FirstOrDefault(d => open.Any(c => Math.Abs(c.X - d.X) + Math.Abs(c.Y - d.Y) == 1));
            int count = room switch
            {
                Facility.Home => 4,
                Facility.Barracks => site.Kind == SiteKind.Slum ? 1 : 4,
                Facility.Tavern => 2,
                _ => 1
            };
            List<(int X, int Y)> used = [];
            for (int n = 0; n < count && open.Count > 0; n++)
            {
                var pos = room is Facility.Barracks or Facility.Home
                    ? n == 0 ? open[open.Count / 2] : open.MaxBy(c =>
                        used.Min(u => Math.Abs(c.X - u.X) + Math.Abs(c.Y - u.Y)))
                    : open.MinBy(c => (Math.Max(Math.Abs(c.X - door.X), Math.Abs(c.Y - door.Y)),
                        Math.Abs(c.X - door.X) + Math.Abs(c.Y - door.Y)));
                open.Remove(pos);
                used.Add(pos);
                Role role = room switch
                {
                    Facility.Tavern when n == 1 => Role.Recruit,
                    Facility.Barracks => Role.Guard,
                    Facility.Smith or Facility.Magic or Facility.Market or Facility.Tavern => Role.Merchant,
                    _ => Role.Resident
                };
                Actor a = Person(g, site, pos.X, pos.Y, role, room);
                a.NightShift = role == Role.Guard && n % 2 == 1;
            }
        }
        AssignKnowledge(g, site);
        Technology.Stock(g, site);
        if (g.MarketsReady)
            foreach (var merchant in g.Actors.Where(a => a.SiteId == site.Id && a.Role == Role.Merchant))
                Markets.Open(g, merchant);
    }

    internal static bool Fail(Game g, string text) { g.Log(text); return false; }
    static bool CanSpeak(Game g, Actor npc) =>
        (!g.Player.Unconscious && npc.Alive && !npc.Hostile && !Justice.Refuses(g, npc) && npc.Sleep <= 0 && !npc.Unconscious && npc.Distance(g.Player) <= 1)
        || Fail(g, Loc.T("Log.SocietyTown.CanSpeak.01"));

    internal static bool Join(Game g, Actor a)
    {
        a.Companion = true;
        a.Hostile = false;
        a.Affinity = Math.Max(40, a.Affinity);
        a.Facility = Facility.None;
        a.SiteId = 0;
        a.Sleep = 0;
        g.Log(Loc.T("Log.SocietyTown.Join.01", a.DisplayName(g)));
        return true;
    }

    public static bool Recruit(Game g, Actor a)
    {
        if (a.Role != Role.Recruit || a.Companion || !CanSpeak(g, a)) return false;
        if (g.Player.Gold < 35) return Fail(g, Loc.T("Log.SocietyTown.Recruit.01"));
        g.Player.Gold -= 35;
        a.Gold += 35;
        return Join(g, a);
    }

    public static bool Rescue(Game g, Actor a)
    {
        if (a.Role != Role.Captive || a.Companion || a.Distance(g.Player) > 1 || !a.Alive) return false;
        a.Role = Role.Resident;
        g.Log(Loc.T("Log.SocietyTown.Rescue.01"));
        return Join(g, a);
    }

    public static bool Tame(Game g, Actor a)
    {
        if (a.Role != Role.Animal || a.Companion || !a.Alive || a.Distance(g.Player) > 1) return false;
        var food = g.Player.Bag.Find(i => i.Kind == Kind.Food && !Markets.Unpaid(i));
        if (food == null) return Fail(g, Loc.T("Log.SocietyTown.Tame.01"));
        g.Player.Bag.Remove(food);
        Nutrition.Eat(g, a, food, fill: true, source: g.Player);
        if (!a.Alive || a.Companion) return true;
        a.Affinity += g.Roll(15, 31) + Talents.Taming(g.Player);
        Talents.Train(g, g.Player, Talent.調教);
        Stats.Gain(g, g.Player, Stat.魅力, 7);
        if (a.Affinity < Talents.TameThreshold(a))
        {
            g.Log(Loc.T("Log.SocietyTown.Tame.02", a.DisplayName(g)));
            return true;
        }
        return Join(g, a);
    }

    public static bool Gift(Game g, Actor a)
    {
        if (!CanSpeak(g, a)) return false;
        var food = g.Player.Bag.Find(i => i.Kind == Kind.Food && !Markets.Unpaid(i));
        if (food == null) return Fail(g, Loc.T("Log.SocietyTown.Gift.01"));
        g.Player.Bag.Remove(food);
        Nutrition.Eat(g, a, food, fill: true, source: g.Player);
        if (!a.Alive) return true;
        int thanks = Math.Clamp(12 + Personality.Change(a, TraitEffect.Gift), 1, 30);
        a.Affinity = Math.Min(100, a.Affinity + thanks + Talents.Rapport(g.Player));
        PractiseTrade(g);
        g.Log(Loc.T("Log.SocietyTown.Gift.02", a.DisplayName(g), food.Label));
        return true;
    }

    static string Tribute(Game g, Actor npc) => npc.CaravanId != 0 ? "" : g.Site(npc.SiteId)?.Tribute ?? "";
    static void PractiseTrade(Game g)
    {
        Talents.Train(g, g.Player, Talent.交渉);
        Stats.Gain(g, g.Player, Stat.魅力, 5);
    }
    static int Price(Game g, Actor a, Item i)
    {
        int price = !i.Identified ? 6 : Math.Max(1, i.Price * ((a.Affinity >= 30 ? 80 : 100) - Talents.Discount(g.Player)) / 100);
        return Math.Max(1, (int)((long)price * (100 - Faiths.Discount(g, a, i)) / 100));
    }
    static int Units(Item i) => 1 + i.Price / 50;
    internal static int QuotedPrice(Game g, Actor npc, Item item) => Tribute(g, npc).Length > 0 ? Units(item) : Price(g, npc, item);
    public static string Cost(Game g, Actor npc, Item i) => Tribute(g, npc) is { Length: > 0 } t
        ? $"{t}×{Units(i)}" : $"{Price(g, npc, i)}G" + (Faiths.Discount(g, npc, i) is > 0 and var rate ? Loc.T("Faith.Discount", rate) : "");
    public static int Sale(Item i) => i.Identified ? Math.Max(1, i.Price / 2) : 3;

    public static bool Buy(Game g, Actor npc, Item item)
    {
        if (item.Kind == Kind.Gold) return false;
        if (Justice.Refuses(g, npc)) return Fail(g, Loc.T("Log.SocietyTown.Buy.01"));
        if (Markets.Fixed(npc)) return Pay(g, npc, item);
        if (npc.Role != Role.Merchant || !npc.Bag.Contains(item) || Markets.Unpaid(item) || !CanSpeak(g, npc)) return false;
        Actor p = g.Player;
        string cost = Cost(g, npc, item);
        if (Tribute(g, npc) is { Length: > 0 } tribute)
        {
            var payment = p.Bag.Where(i => i.Kind == Kind.Material && !Markets.Unpaid(i) && !i.Stolen && i.Name == tribute).Take(Units(item)).ToList();
            if (payment.Count != Units(item)) return Fail(g, Loc.T("Log.SocietyTown.Buy.02", cost));
            if (!CanCarry(p, [item], payment)) return Fail(g, Inventory.Full);
            foreach (Item i in payment) p.Bag.Remove(i);
        }
        else
        {
            int amount = Price(g, npc, item);
            if (p.Gold < amount) return Fail(g, Loc.T("Log.SocietyTown.Buy.03"));
            if (!CanCarry(p, [item])) return Fail(g, Inventory.Full);
            p.Gold -= amount;
            npc.Gold += amount;
        }
        npc.Bag.Remove(item);
        PractiseTrade(g);
        p.ReceiveItem(item);
        if (item.Rarity == Rarity.Unique) Archive(g, item);
        if (ModHooks.Active) ModHooks.Traded(g, p, npc, item, TradeEvent.Purchase);
        g.Log(Loc.T("Log.SocietyTown.Buy.04", cost, item.Label));
        return true;
    }

    public static bool Sell(Game g, Actor npc, Item item)
    {
        if (Doors.ShopClosed(g, npc)) return Fail(g, Loc.T("ShopHours.Closed"));
        if (item.Kind == Kind.Gold) return false;
        if (Justice.Refuses(g, npc)) return Fail(g, Loc.T("Log.SocietyTown.Sell.01"));
        if (npc.Role != Role.Merchant || !g.Player.Bag.Contains(item) || !CanSpeak(g, npc)) return false;
        if (Markets.Unpaid(item)) return Fail(g, Loc.T("Log.SocietyTown.Sell.02"));
        if (item.Stolen) return Fail(g, Loc.T("Log.SocietyTown.Sell.03"));
        if (item.Kind == Kind.Blood) return Fail(g, Loc.T("Log.SocietyTown.Sell.04"));
        if (item.Contents.Count > 0) return Fail(g, Loc.T("Log.SocietyTown.Sell.05"));
        if (Tribute(g, npc).Length > 0) return Fail(g, Loc.T("Log.SocietyTown.Sell.06"));
        if (JusticeRules.Prohibited(g, npc, item, true)) return Fail(g, Loc.T("Justice.RefuseImport"));
        int amount = Sale(item);
        g.Player.Bag.Remove(item);
        g.Player.ReceiveGold(g, amount);
        PractiseTrade(g);
        Markets.Display(g, npc, item);
        if (ModHooks.Active) ModHooks.Traded(g, g.Player, npc, item, TradeEvent.Sale);
        g.Log(Loc.T("Log.SocietyTown.Sell.07", item.Label, amount));
        return true;
    }
}
