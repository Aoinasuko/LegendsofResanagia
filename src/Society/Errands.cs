namespace Resanagia;

public enum ErrandKind { Herb, Supply, Meat, Bounty, Fish, Assignment, BossHunt, Courier, Expedition, Flasia }
public enum ErrandState { Posted, Accepted, Completed, Withdrawn, Expired }

public sealed class Errand
{
    public int TownId, ClientId, Until, Count = 1, Gold, Goodwill;
    public int TargetId, X, Y;
    public int DestinationId, TargetZ, ReportToId, CargoId, Progress;
    public void Destination(Site site, int z = 0)
    {
        DestinationId = site.Id;
        (X, Y, TargetZ) = (site.X, site.Y, z);
    }
    public string? RuleId;
    public string Key = "", Goal = "", RewardId = "", Brief = "";
    public ErrandKind Kind;
    public ErrandState State;
    public bool Slain;
    internal bool IsHunt => Kind is ErrandKind.Bounty or ErrandKind.BossHunt;
    internal bool NeedsReport => Kind is ErrandKind.Assignment or ErrandKind.Expedition or ErrandKind.Flasia;
    public string GoalText(Game g) => IsHunt ? g.Actors.Find(a => a.Id == TargetId)?.DisplayName(g) ?? Goal : Goal;
}

public partial class Game
{
    public List<Errand> Errands = [];
    // Settlements remember the family's work after the notices expire.
    public Dictionary<int, int> CompletedErrands = [];
}

public partial class Site
{
    public int BoardX, BoardY, BoardUntil;
}

public partial class Tile
{
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public int BoardId;
}

internal static class Errands
{
    public const int DragonClueThreshold = 3;
    public static int CompletedIn(Game g, int townId) => g.CompletedErrands.GetValueOrDefault(townId);
    public static int Period => RequestRules.Period;
    public static Site? Board(Game g, Tile tile) =>
        tile.BoardId != 0 && tile.SiteId == tile.BoardId && g.Site(tile.BoardId) is { IsTown: true } town ? town : null;
    public static Site? Nearby(Game g) => g.Player.Z == 0 ? g.Sites.Find(s => s.IsTown && s.BoardUntil > 0 &&
        g.Player.Distance(s.BoardX, s.BoardY) <= 1) : null;

    static void Expire(Game g, Errand[] jobs)
    {
        int expired = jobs.Count(q => q.State == ErrandState.Accepted);
        if (expired > 0) g.Log(Loc.T("Log.Errands.Refresh.01", expired));
        foreach (var q in jobs)
        {
            g.Errands.Remove(q);
            if (q.State is ErrandState.Posted or ErrandState.Accepted) RequestRules.Changed(g, q, ErrandState.Expired);
        }
    }

    // Called while destinations still exist so MOD callbacks can inspect the old site.
    internal static void ExpireFlasias(Game g) =>
        Expire(g, g.Errands.Where(q => q.Kind == ErrandKind.Flasia ||
            q.DestinationId != 0 && g.Site(q.DestinationId)?.IsFlasia == true).ToArray());

    // No global ID or simulation RNG is consumed to put a notice on a board.
    // A town receives just one set of offers per half-season, even across reloads.
    public static void Refresh(Game g)
    {
        int today = Markets.Date(g);
        Expire(g, g.Errands.Where(q => q.Until <= today || g.Site(q.TownId)?.IsTown != true).ToArray());
        var boards = g.Sites.Where(s => s.IsTown && s.BoardUntil <= today).ToArray();
        var targets = boards.Length == 0 ? [] : BossTargets(g);
        foreach (var town in boards)
        {
            town.BoardX = town.X + 1;
            town.BoardY = town.Y - 1;
            // The town builder reserves the central 5 × 5 plaza for public use.
            g.Pin(town.BoardX, town.BoardY).BoardId = town.Id;
            town.BoardUntil = today + Period - today % Period;
            Post(g, town, targets.GetValueOrDefault(town.Id));
        }
        Request_Flasia.Post(g);
    }

    internal static bool Resident(Actor a) => a.Role is Role.Resident or Role.Merchant or Role.Guard &&
        a.Alive && !a.Companion && !a.Detained && !a.Informant && a.CaravanId == 0 &&
        a.BandId == 0 && !a.Hostile && !Family.Child(a);

    static bool Huntable(Actor a) => a.Alive && a.Hostile && !a.Detained && !a.Companion;

    // Each lair reports to one inhabited settlement, preferring the same island.
    // Rotate the nearest ring of targets across successive postings.
    static Dictionary<int, List<Actor>> BossTargets(Game g)
    {
        Dictionary<int, List<Actor>> result = [];
        var clients = g.Actors.Where(Resident).Select(a => a.SiteId).ToHashSet();
        var towns = g.Sites.Where(t => t.IsTown && clients.Contains(t.Id))
            .Select(t => (Town: t, Island: WorldGen.Landmass(g, t.X, t.Y))).ToArray();
        if (towns.Length == 0) return result;
        foreach (var boss in g.Actors.Where(a => a.IsBoss && Huntable(a)).OrderBy(a => a.Id))
        {
            if (g.Site(boss.SiteId) is not { IsTown: false, IsFlasia: false } lair || g.Errands.Any(q => q.TargetId == boss.Id)) continue;
            int island = WorldGen.Landmass(g, lair.X, lair.Y);
            var town = towns.MinBy(t => (t.Island != island,
                Math.Max(Math.Abs(t.Town.X - lair.X), Math.Abs(t.Town.Y - lair.Y)), t.Town.Id)).Town;
            if (!result.TryGetValue(town.Id, out var targets)) result[town.Id] = targets = [];
            targets.Add(boss);
        }
        return result;
    }

    static void Post(Game g, Site town, List<Actor>? bosses)
    {
        var rng = new Random(unchecked(g.Seed ^ (town.Id * 92173) ^ (town.BoardUntil * 7919)));
        var people = g.Actors.Where(a => a.SiteId == town.Id && Resident(a) &&
                !g.Errands.Any(q => q.ClientId == a.Id && q.Kind == ErrandKind.Flasia))
            .OrderBy(a => a.Role == Role.Resident ? 0 : 1).ThenBy(_ => rng.Next()).ToList();
        if (people.Count == 0) return;
        int capacity = Math.Min(people.Count, RequestRules.Slots);
        var prizes = ItemDefinitions.All.Values.Where(i => i.Kind == Kind.Potion && i.Effect is "治癒" or "解毒" or "魔力" ||
            i.Kind == Kind.Scroll || i.Id is "torch" or "rations").ToArray();

        void Add(Errand q)
        {
            if (capacity <= 0) return;
            var defaults = RequestRules.BuiltIn.GetValueOrDefault(q.Kind);
            if (q.RuleId == null && defaults is { Chance: < 100 } &&
                ModApi.RandomFor(g, "Requests." + q.Kind + q.Key, town.Id, town.BoardUntil).Next(100) >= defaults.Chance) return;
            var client = people[--capacity];
            q.TownId = town.Id;
            q.Until = q.RuleId == null ? town.BoardUntil :
                Math.Min(town.BoardUntil, Markets.Date(g) + RequestRules.All[q.RuleId].Days);
            q.ClientId = client.Id;
            if (q.Gold > 0) q.Gold = Personality.Reward(client, q.Gold);
            if (q.RuleId == null) q.Goodwill = defaults?.Goodwill ?? Fishing.OrderGoodwill;
            int odds = defaults?.Bonus ?? 3;
            if (q.RuleId == null && (odds == 1 || odds > 1 && rng.Next(odds) == 0))
            {
                var rewards = prizes.Where(i => i.Id != q.Key).ToArray();
                q.RewardId = rewards[rng.Next(rewards.Length)].Id;
            }
            g.Errands.Add(q);
            RequestRules.Changed(g, q, ErrandState.Posted);
        }

        // Prepare a separate draft before claiming a posting slot or a client.
        // This keeps unavailable jobs from suppressing other notices.
        foreach (var rule in RequestRules.All.Values)
        {
            if (capacity == 0) break;
            if (rule.Handler is Request_Flasia || rule.Town != null && rule.Town != town.Kind ||
                ModApi.RandomFor(g, "Request." + rule.Id, town.Id, town.BoardUntil).Next(100) >= rule.Chance) continue;
            int index = people.FindIndex(a => rule.Eligible(g, town, a));
            if (index < 0) continue;
            var q = rule.Create();
            var client = people[index];
            q.TownId = town.Id;
            q.ClientId = client.Id;
            q.Until = Math.Min(town.BoardUntil, Markets.Date(g) + rule.Days);
            if (rule.Handler is { } handler && !SocietyExtensions.Call(g, handler,
                () => handler.Prepare(g, town, client, q, ModApi.RandomFor(g, "Offer." + rule.Id, town.Id, town.BoardUntil)), false))
                continue;
            (people[index], people[capacity - 1]) = (people[capacity - 1], people[index]);
            Add(q);
            people.RemoveAt(capacity);
        }

        if (capacity > 0 && bosses is { Count: > 0 })
        {
            var nearby = ModApi.NearbyRequestTargets(town, bosses.Select(a => g.Site(a.SiteId)!)).ToHashSet();
            var pool = bosses.Where(a => nearby.Contains(g.Site(a.SiteId)!)).ToArray();
            var boss = pool[town.BoardUntil / Period % pool.Length];
            var lair = g.Site(boss.SiteId)!;
            Add(new()
            {
                Kind = ErrandKind.BossHunt,
                TargetId = boss.Id,
                Goal = boss.Name,
                Key = lair.Name,
                X = lair.X,
                Y = lair.Y,
                Gold = RequestRules.BuiltIn[ErrandKind.BossHunt].Gold(rng),
                Brief = Loc.T("Requests.Boss.Brief", boss.SpeciesLabel, Game.LevelName(boss.HomeZ))
            });
        }

        var local = FindHerb(g, town, rng);
        if ((local?.Species ?? g.Plants.Find(p => p.Id == "healleaf")) is { } plant)
            Add(new()
            {
                Kind = ErrandKind.Herb,
                Key = plant.Id,
                Goal = plant.Name,
                X = local?.X ?? 0,
                Y = local?.Y ?? 0,
                Gold = RequestRules.BuiltIn[ErrandKind.Herb].Gold(rng),
                Brief = rng.Next(2) == 0 ? "薬師が試作に使う生の葉を探しています。火を通さずにお持ちください。" :
                    "薬草の標本帳に挟む葉が足りません。自分で育てたものも歓迎です。"
            });

        var bandit = (from a in g.Actors
                      where a.BandId != 0 && !a.IsBoss && Huntable(a) && !g.Errands.Any(q => q.TargetId == a.Id)
                      join c in g.Camps.Where(c => !c.Destroyed) on a.BandId equals c.Id
                      orderby RequestRules.Range(Math.Max(Math.Abs(town.X - c.X), Math.Abs(town.Y - c.Y))), rng.Next()
                      select a).FirstOrDefault();
        if (bandit != null)
        {
            var camp = g.Camps.First(c => c.Id == bandit.BandId);
            Add(new()
            {
                Kind = ErrandKind.Bounty,
                TargetId = bandit.Id,
                Goal = bandit.Name,
                Key = camp.Name,
                X = camp.X,
                Y = camp.Y,
                Gold = RequestRules.BuiltIn[ErrandKind.Bounty].Gold(rng),
                Brief = "荷車が襲われ、もう誰も街道に出たがりません。名指しの賊を討ってください。"
            });
        }

        if (GameMeat(g, town, rng) is { } meat) Add(meat);
        // Leave at least one slot for everyday supplies.
        if (capacity > 1 && Fishing.Order(g, rng) is { } fish) Add(fish);

        var order = ModApi.RandomFor(g, "Core.EggOrder", town.Id, town.BoardUntil);
        var goods = ItemDefinitions.Foods.Where(i => i.Id is not ("egg" or "dragonEgg"))
            .Append(ItemDefinitions.All["torch"]).OrderBy(_ => rng.Next()).AsEnumerable();
        if (order.Next(5) == 0)
            goods = goods.Prepend(ItemDefinitions.All[order.Next(10) == 0 ? "dragonEgg" : "egg"]);
        foreach (var item in goods)
        {
            if (capacity == 0) break;
            int count = item.Id == "dragonEgg" ? 1 : rng.Next(1, 3);
            Add(new()
            {
                Kind = ErrandKind.Supply,
                Key = item.Id,
                Count = count,
                Goal = item.Name,
                Gold = count * item.Price + RequestRules.BuiltIn[ErrandKind.Supply].Gold(rng),
                Brief = item.Id == "egg" ? Loc.T("EggOrder.Meal") :
                    item.Id == "dragonEgg" ? Loc.T("EggOrder.Dragon") : item.Kind == Kind.Torch ? "夜の見回りに明かりが要ります。倉の在庫が尽きる前に届けてください。" :
                    rng.Next(2) == 0 ? "明日の街道工事で人手が増えます。差し入れを用意していただけますか。" :
                    "旅の一座が泊まりに来ます。人数分の食事を用意するのに手を貸してください。"
            });
        }
    }

    static Farming.Stand? FindHerb(Game g, Site town, Random rng)
    {
        for (int i = 0; i < 256; i++)
        {
            int x = town.X + rng.Next(-17, 18), y = town.Y + rng.Next(-17, 18);
            if (Farming.At(g, x, y, 0) is { Plot: null, Species.Type: "薬草" } herb && herb.Mature(g))
                return herb;
        }
        return null;
    }

    static Errand? GameMeat(Game g, Site town, Random rng)
    {
        Errand Request(string species, int x, int y) => new()
        {
            Kind = ErrandKind.Meat,
            Key = species,
            Goal = species + "の肉",
            X = x,
            Y = y,
            Gold = RequestRules.BuiltIn[ErrandKind.Meat].Gold(rng),
            Brief = "この辺りの獣で郷土料理を作ります。死体を解体して、生肉のまま届けてください。"
        };
        var edible = g.WildFoods.Where(w => w.Type == "肉").Select(w => w.Name).ToHashSet();
        var nearby = g.Actors.Where(a => a.Role == Role.Animal && a.Alive && !a.Companion && a.CaravanId == 0 &&
            a.Distance(town.X, town.Y, 0) <= 45 && edible.Contains(a.Species)).OrderBy(_ => rng.Next()).FirstOrDefault();
        if (nearby != null) return Request(nearby.Species, nearby.X, nearby.Y);
        // A region's wildlife normally materializes as the player approaches.
        // For unvisited regions, choose a species native to an actual hunting spot.
        for (int i = 0; i < 96; ++i)
        {
            int x = town.X + rng.Next(-32, 33), y = town.Y + rng.Next(-32, 33);
            if (!g.Inside(x, y) || Math.Max(Math.Abs(x - town.X), Math.Abs(y - town.Y)) < 16) continue;
            var tile = g.At(x, y);
            if (!Sim.HuntingGround(tile)) continue;
            var names = Sim.Wildlife[(int)tile.Biome].Select(s => s.Name).Where(edible.Contains).ToArray();
            if (names.Length != 0) return Request(names[rng.Next(names.Length)], x, y);
        }
        return null;
    }

    public static Actor? Client(Game g, Errand q) => g.Actors.Find(a => a.Id == q.ClientId);

    public static Actor? ReportTo(Game g, Errand q) => q.ReportToId == 0 ? Client(g, q) : g.Actors.Find(a => a.Id == q.ReportToId);

    internal static void Arrived(Game g)
    {
        var p = g.Player;
        if (!p.Alive) return;
        var today = Markets.Date(g);
        var site = g.Site(g.At(p.X, p.Y, p.Z).SiteId);
        // Copy only the active contracts: a DLL callback may update the board.
        foreach (var q in g.Errands.Where(q => q.State == ErrandState.Accepted && q.Until > today && q.RuleId != null).ToArray())
            if (RequestRules.Handler(q) is { } handler && Valid(g, q))
                SocietyExtensions.Call(g, handler, () => { handler.Arrived(g, q, site, p.Z); return true; }, false);
    }

    public static bool Valid(Game g, Errand q) =>
        q.Until > Markets.Date(g) && g.Errands.Contains(q) && g.Site(q.TownId)?.IsTown == true &&
        Client(g, q) is { } a && a.SiteId == q.TownId && Resident(a) &&
        (!q.IsHunt || q.Slain || g.Actors.Exists(b => b.Id == q.TargetId && Huntable(b))) &&
        (RequestRules.Handler(q) is not { } handler || SocietyExtensions.Call(g, handler, () => handler.Valid(g, q), false));

    public static IEnumerable<Item> Goods(Actor player, Errand q) => player.Bag.Where(item => Matches(q, item));

    public static bool Matches(Errand q, Item item) =>
        item.Identified && !item.Spoiled && !Markets.Unpaid(item) && !item.Stolen && item.Rarity != Rarity.Unique &&
            q.Kind switch
            {
                ErrandKind.Herb => item.Kind == Kind.Food && item.PlantId == q.Key &&
                    item.BaseId == "plant-" + q.Key && item.Serving is { Raw: true },
                ErrandKind.Meat => item.Kind == Kind.Food && item.BaseId == Cooking.Prefix + "cut-" + q.Key &&
                    item.Serving is { Type: "肉", Raw: true, Human: false } cut && cut.Source == q.Key,
                ErrandKind.Fish => Fishing.Matches(item, q.Key),
                ErrandKind.Supply => item.BaseId == q.Key,
                ErrandKind.Courier => q.CargoId != 0 && item.Id == q.CargoId && item.BaseId == q.Key,
                _ => false
            };

    public static bool Ready(Game g, Errand q) =>
        q.IsHunt ? q.Slain :
            (q.NeedsReport || Goods(g.Player, q).Count() >= q.Count) && RequestRules.Complete(g, q);

    public static bool CanSpeak(Game g, Actor client) => client.Distance(g.Player) <= 1 && !Perception.Hidden(g.Player, client) &&
        client.Sleep <= 0 && !Sim.Immobilized(client) && !Justice.Refuses(g, client);

    static bool Fail(Game g, string why) { g.Log(why); return false; }

    public static bool Accept(Game g, Errand q)
    {
        if (!g.Player.Alive || q.State != ErrandState.Posted || !Valid(g, q) ||
            Justice.Wanted(g, q.TownId) || Client(g, q) is not { } client || Justice.Refuses(g, client))
            return Fail(g, Loc.T("Log.Errands.Accept.01"));
        if (Nearby(g)?.Id != q.TownId && !CanSpeak(g, client))
            return Fail(g, Loc.T("Log.Errands.Accept.02"));
        if (RequestRules.Handler(q) is { } handler &&
            !SocietyExtensions.Call(g, handler, () => handler.Begin(g, q), false)) return false;
        RequestRules.Changed(g, q, ErrandState.Accepted);
        if (q.Kind == ErrandKind.Meat && !Ready(g, q)) Sim.EnsureGameAnimal(g, q);
        g.Log(Loc.T("Log.Errands.Accept.03", q.GoalText(g), client.DisplayName(g)));
        return true;
    }

    public static void OnDeath(Game g, Actor victim, Actor? attacker)
    {
        if (victim.BandId == 0 && !victim.IsBoss && g.Site(victim.SiteId)?.FlasiaGuardianId != victim.Id) return;
        foreach (var q in g.Errands.Where(q => q.TargetId == victim.Id && (q.IsHunt || q.Kind == ErrandKind.Flasia) &&
            q.State == ErrandState.Accepted && !q.Slain && q.Until > Markets.Date(g)))
        {
            q.Slain = attacker == g.Player || attacker?.Companion == true;
            string key = q.Kind == ErrandKind.Flasia
                ? q.Slain ? "Request.Flasia.Slain" : "Request.Flasia.Lost"
                : q.Slain ? "Log.Errands.OnDeath.01" : "Log.Errands.OnDeath.02";
            g.Log(Loc.T(key, q.GoalText(g)));
        }
    }

    public static bool Deliver(Game g, Errand q)
    {
        if (!g.Player.Alive || q.State != ErrandState.Accepted || !Valid(g, q) ||
            Justice.Wanted(g, q.TownId) || Client(g, q) is not { } client || ReportTo(g, q) is not { } recipient ||
            !CanSpeak(g, recipient))
            return Fail(g, Loc.T("Log.Errands.Deliver.01"));
        var items = Goods(g.Player, q).Take(q.Count).ToArray();
        if (!Ready(g, q))
            return Fail(g, Loc.T("Log.Errands.Deliver.02"));
        Item? prize = null;
        if (q.RewardId != "")
        {
            var def = ItemDefinitions.All[q.RewardId];
            prize = def.Create(0, def.Materials.Single());
            if (!Society.CanCarry(g.Player, [prize], items)) return Fail(g, Inventory.Full);
        }
        q.State = ErrandState.Completed;
        foreach (var item in items)
        {
            g.Player.Bag.Remove(item);
            if (q.Kind != ErrandKind.Courier) continue;
            item.Name = ItemDefinitions.All[item.BaseId].Name;
            recipient.Bag.Add(item);
        }
        if (prize != null)
        {
            prize = ItemDefinitions.Materialize(g, prize);
            prize.Year = g.Year;
            g.Player.ReceiveItem(prize);
        }
        client.Affinity = Math.Min(100, client.Affinity + q.Goodwill);
        g.Player.ReceiveGold(g, q.Gold);
        int completed = CompletedIn(g, q.TownId) + 1;
        g.CompletedErrands[q.TownId] = completed;
        RequestRules.Changed(g, q, ErrandState.Completed);
        string payment = prize == null
            ? Loc.T("Log.Errands.Deliver.03", q.Gold)
            : Loc.T("Log.Errands.Deliver.04", q.Gold, prize.Label);
        g.Log(Loc.T("Log.Errands.Deliver.05", q.GoalText(g), client.DisplayName(g), payment), LogTone.Notice);
        if (completed == DragonClueThreshold && Society.DragonStage(g) == 2 && g.Site(q.TownId) is { } town)
            g.Log(Loc.T("Requests.Record.Reached", town.Name));
        return true;
    }
}

public static partial class Sim
{
    internal static bool HuntingGround(Tile tile) => Habitat(tile) && !tile.Aquatic;

    internal static void EnsureGameAnimal(Game g, Errand q)
    {
        var animal = g.Actors.Where(a => a.Alive && a.Role == Role.Animal && a.Species == q.Key &&
            !a.Companion && a.CaravanId == 0 && a.Distance(q.X, q.Y, 0) <= 45)
            .MinBy(a => a.Distance(q.X, q.Y));
        if (animal != null)
        {
            (q.X, q.Y) = (animal.X, animal.Y);
            return;
        }
        // During the 15 days before acceptance the original spot may have
        // become a building or been occupied. Search nearby native habitat.
        for (int radius = 0; radius <= 12; radius++)
            for (int y = q.Y - radius; y <= q.Y + radius; y++)
                for (int x = q.X - radius; x <= q.X + radius; x++)
                {
                    if (Math.Max(Math.Abs(q.X - x), Math.Abs(q.Y - y)) != radius ||
                        !g.Inside(x, y) || g.Player.Distance(x, y, 0) <= 10) continue;
                    var spot = g.At(x, y);
                    if (!HuntingGround(spot) || Construction.At(g, x, y, 0) != null || g.Occupant(x, y) != null) continue;
                    int species = Array.FindIndex(Wildlife[(int)spot.Biome], s => s.Name == q.Key);
                    if (species < 0) continue;
                    (q.X, q.Y) = (x, y);
                    WildCreature(g, x, y, (int)spot.Biome, species);
                    return;
                }
    }
}
