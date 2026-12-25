namespace Resanagia;

public enum ErrandKind { Herb, Supply, Meat, Bounty }
public enum ErrandState { Posted, Accepted, Completed, Withdrawn }

public sealed class Errand
{
    public int TownId, ClientId, Until, Count = 1, Gold, Goodwill;
    public int TargetId, X, Y;
    public string Key = "", Goal = "", RewardId = "", Brief = "";
    public ErrandKind Kind;
    public ErrandState State;
    public bool Slain;
    public string GoalText(Game g) => Kind == ErrandKind.Bounty && Perception.Hidden(g, TargetId) ? "何か" : Goal;
}

public partial class Game
{
    public List<Errand> Errands = [];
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
    public const int Period = 15;
    public static Site? Board(Game g, Tile tile) =>
        tile.BoardId != 0 && tile.SiteId == tile.BoardId && g.Site(tile.BoardId) is { IsTown: true } town ? town : null;
    public static Site? Nearby(Game g) => g.Player.Z == 0 ? g.Sites.Find(s => s.IsTown && s.BoardUntil > 0 &&
        g.Player.Distance(s.BoardX, s.BoardY) <= 1) : null;

    // No global ID or simulation RNG is consumed to put a notice on a board.
    // A town receives just one set of offers per half-season, even across reloads.
    public static void Refresh(Game g)
    {
        int today = Markets.Date(g);
        int expired = g.Errands.Count(q => q.State == ErrandState.Accepted && q.Until <= today);
        if (expired > 0) g.Log($"掲示板の更新で受注中の依頼 {expired} 件が期限を迎えた。");
        g.Errands.RemoveAll(q => q.Until <= today || g.Site(q.TownId)?.IsTown != true);
        foreach (var town in g.Sites.Where(s => s.IsTown && s.BoardUntil <= today))
        {
            town.BoardX = town.X + 1;
            town.BoardY = town.Y - 1;
            // The town builder reserves the central 5 × 5 plaza for public use.
            g.Pin(town.BoardX, town.BoardY).BoardId = town.Id;
            town.BoardUntil = today + Period - today % Period;
            Post(g, town);
        }
    }

    static bool Resident(Actor a) => a.Role is Role.Resident or Role.Merchant or Role.Guard &&
        a.Alive && !a.Companion && !a.Detained && !a.Informant && a.CaravanId == 0 &&
        a.BandId == 0 && !a.Hostile && !Family.Child(a);

    static void Post(Game g, Site town)
    {
        var rng = new Random(unchecked(g.Seed ^ (town.Id * 92173) ^ (town.BoardUntil * 7919)));
        var people = g.Actors.Where(a => a.SiteId == town.Id && Resident(a))
            .OrderBy(a => a.Role == Role.Resident ? 0 : 1).ThenBy(_ => rng.Next()).ToList();
        if (people.Count == 0) return;
        int capacity = Math.Min(people.Count, 5);
        var prizes = ItemDefinitions.All.Values.Where(i => i.Kind == Kind.Potion && i.Effect is "治癒" or "解毒" or "魔力" ||
            i.Kind == Kind.Scroll || i.Id is "torch" or "rations").ToArray();

        void Add(Errand q)
        {
            if (capacity <= 0) return;
            var client = people[--capacity];
            q.TownId = town.Id;
            q.Until = town.BoardUntil;
            q.ClientId = client.Id;
            q.Gold = Personality.Reward(client, q.Gold);
            q.Goodwill = q.Kind == ErrandKind.Bounty ? 18 : q.Kind == ErrandKind.Meat ? 12 : 8;
            if (q.Kind is ErrandKind.Bounty or ErrandKind.Herb || rng.Next(3) == 0)
            {
                var rewards = prizes.Where(i => i.Id != q.Key).ToArray();
                q.RewardId = rewards[rng.Next(rewards.Length)].Id;
            }
            g.Errands.Add(q);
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
                Gold = rng.Next(16, 26),
                Brief = rng.Next(2) == 0 ? "薬師が試作に使う生の葉を探しています。火を通さずにお持ちください。" :
                    "薬草の標本帳に挟む葉が足りません。自分で育てたものも歓迎です。"
            });

        var bandit = g.Actors.Where(a => a.BandId != 0 && a.Alive && a.Hostile && !a.Detained &&
            a.Distance(town.X, town.Y, 0) <= 400 &&
            g.Camps.Any(c => !c.Destroyed && c.Id == a.BandId) &&
            !g.Errands.Any(q => q.TargetId == a.Id)).OrderBy(_ => rng.Next()).FirstOrDefault();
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
                Gold = rng.Next(55, 86),
                Brief = "荷車が襲われ、もう誰も街道に出たがりません。名指しの賊を討ってください。"
            });
        }

        if (GameMeat(g, town, rng) is { } meat) Add(meat);

        var goods = ItemDefinitions.Foods.Append(ItemDefinitions.All["torch"]).OrderBy(_ => rng.Next());
        foreach (var item in goods)
        {
            if (capacity == 0) break;
            int count = rng.Next(1, 3);
            Add(new()
            {
                Kind = ErrandKind.Supply,
                Key = item.Id,
                Count = count,
                Goal = item.Name,
                Gold = 9 + count * item.Price + rng.Next(7),
                Brief = item.Kind == Kind.Torch ? "夜の見回りに明かりが要ります。倉の在庫が尽きる前に届けてください。" :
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
            Gold = rng.Next(26, 41),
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

    public static bool Valid(Game g, Errand q) =>
        q.Until > Markets.Date(g) && g.Errands.Contains(q) && g.Site(q.TownId)?.IsTown == true &&
        Client(g, q) is { } a && a.SiteId == q.TownId && Resident(a) &&
        (q.Kind != ErrandKind.Bounty || q.Slain || g.Actors.Exists(b => b.Id == q.TargetId && b.Alive && b.Hostile && !b.Detained));

    public static IEnumerable<Item> Goods(Actor player, Errand q) => player.Bag.Where(item => Matches(q, item));

    public static bool Matches(Errand q, Item item) =>
        item.Identified && !Markets.Unpaid(item) && !item.Stolen && item.Rarity != Rarity.Unique &&
            q.Kind switch
            {
                ErrandKind.Herb => item.Kind == Kind.Food && item.PlantId == q.Key &&
                    item.BaseId == "plant-" + q.Key && item.Serving is { Raw: true },
                ErrandKind.Meat => item.Kind == Kind.Food && item.BaseId == Cooking.Prefix + "cut-" + q.Key &&
                    item.Serving is { Type: "肉", Raw: true, Human: false } cut && cut.Source == q.Key,
                ErrandKind.Supply => item.BaseId == q.Key,
                _ => false
            };

    public static bool Ready(Game g, Errand q) =>
        q.Kind == ErrandKind.Bounty ? q.Slain : Goods(g.Player, q).Count() >= q.Count;

    public static bool CanSpeak(Game g, Actor client) => client.Distance(g.Player) <= 1 && !Perception.Hidden(g.Player, client) &&
        client.Sleep <= 0 && !Sim.Immobilized(client) && !Justice.Refuses(g, client);

    static bool Fail(Game g, string why) { g.Log(why); return false; }

    public static bool Accept(Game g, Errand q)
    {
        if (!g.Player.Alive || q.State != ErrandState.Posted || !Valid(g, q) ||
            Justice.Wanted(g, q.TownId) || Client(g, q) is not { } client || Justice.Refuses(g, client))
            return Fail(g, "その依頼はもう受けられない。");
        if (Nearby(g)?.Id != q.TownId && !CanSpeak(g, client))
            return Fail(g, "掲示板か、起きている依頼人のそばで受けよう。");
        q.State = ErrandState.Accepted;
        if (q.Kind == ErrandKind.Meat && !Ready(g, q)) Sim.EnsureGameAnimal(g, q);
        g.Log($"【受注】{q.GoalText(g)}。依頼人は{client.DisplayName(g)}。[Shift+J] で確認。");
        return true;
    }

    public static void OnDeath(Game g, Actor victim, Actor? attacker)
    {
        if (victim.BandId == 0) return;
        foreach (var q in g.Errands.Where(q => q.TargetId == victim.Id && q.Kind == ErrandKind.Bounty &&
            q.State == ErrandState.Accepted && !q.Slain && q.Until > Markets.Date(g)))
        {
            if (attacker == g.Player || attacker?.Companion == true)
            {
                q.Slain = true;
                g.Log($"【討伐】{q.GoalText(g)}を倒した。依頼人に [T] で報告しよう。");
            }
            else g.Log($"【依頼中止】他の者が{q.GoalText(g)}を倒した。");
        }
    }

    public static bool Deliver(Game g, Errand q)
    {
        if (!g.Player.Alive || q.State != ErrandState.Accepted || !Valid(g, q) ||
            Justice.Wanted(g, q.TownId) || Client(g, q) is not { } client || !CanSpeak(g, client))
            return Fail(g, "起きている依頼人の隣で、期限までに報告しよう。");
        var items = Goods(g.Player, q).Take(q.Count).ToArray();
        if (q.Kind == ErrandKind.Bounty ? !q.Slain : items.Length < q.Count)
            return Fail(g, "まだ依頼の条件を満たしていない。");
        Item? prize = null;
        if (q.RewardId != "")
        {
            var def = ItemDefinitions.All[q.RewardId];
            prize = def.Create(0, def.Materials.Single());
            if (!Society.CanCarry(g.Player, [prize], items)) return Fail(g, Inventory.Full);
        }
        foreach (var item in items) g.Player.Bag.Remove(item);
        if (prize != null)
        {
            prize.Id = g.Id();
            prize.Year = g.Year;
            g.Player.Bag.Add(prize);
        }
        q.State = ErrandState.Completed;
        int prior = client.Affinity;
        client.Affinity = Math.Min(100, prior + q.Goodwill);
        g.Player.Gold += q.Gold;
        g.Log($"【依頼達成】{q.GoalText(g)}    +{q.Gold} G" + (prize != null ? $" と{prize.Name}" : "") +
            $"    {client.DisplayName(g)}の好感度 +{client.Affinity - prior}");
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
                    WildCreature(g, g.Actors.Select(a => a.Name).ToHashSet(), x, y, (int)spot.Biome, species);
                    return;
                }
    }
}
