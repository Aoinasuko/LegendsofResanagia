namespace Resanagia;

public static partial class Society
{
    internal static int TheftLimit(Actor thief) => (int)Math.Min(int.MaxValue, 250L * Stats.Value(thief, Stat.筋力));

    // NPC funds normally live outside their stock. Preview a pile without
    // consuming an ID, then recheck its amount before transferring it.
    internal static IEnumerable<Item> TheftItems(Actor carrier)
    {
        foreach (var i in Gear.Equipped(carrier)) yield return i;
        foreach (var i in carrier.Bag) yield return i;
        if (carrier.Gold > 0) yield return Coinage.Create(null, carrier.Gold, false);
    }

    static bool Purse(Actor? a, Item i) => a != null && i is { Kind: Kind.Gold, Coins: > 0, Id: 0 } &&
        i.Coins == a.Gold && !a.Bag.Contains(i);

    internal static string TheftProblem(Game g, Actor? carrier, Item item) => TheftProblem(g, carrier, item, out _);

    static string TheftProblem(Game g, Actor? carrier, Item item, out Furnishing? station)
    {
        var p = g.Player;
        // Resolve the exact fixture again when confirming. The workshop can
        // also have loose goods at the same coordinates.
        station = carrier == null && Construction.At(g, item.X, item.Y, item.Z) is { ShopOwnerId: > 0 } fixture &&
            fixture.StationItem == item ? fixture : null;
        bool reachable = carrier == null
            ? p.Distance(item.X, item.Y, item.Z) <= 1 && Sim.CanSee(g, item.X, item.Y, item.Z) &&
                (station != null || g.Ground.Contains(item))
            : carrier != p && carrier.Alive && carrier.Distance(p) <= 1 && Sim.CanSee(g, carrier) && g.Actors.Contains(carrier)
                && (carrier.Bag.Contains(item) || Gear.Equipped(carrier).Contains(item) || Purse(carrier, item));
        if (!reachable) return Loc.T("Theft.Gone");
        if (item.Cursed && carrier != null && Gear.Equipped(carrier).Contains(item))
            return EquipmentCurse.Blocked(item);
        if (Detention.Locked(g, item)) return Loc.T("Log.SocietyEquipment.Pickup.01");
        if (Inventory.Mass(item) > TheftLimit(p)) return Loc.T("Theft.Heavy", Inventory.Kg(TheftLimit(p)));
        if (item.Kind == Kind.Gold && item.Coins > int.MaxValue - p.Gold) return Loc.T("Gold.TooMany");
        return CanCarry(p, [item]) ? "" : Inventory.Full;
    }

    // Resolve one roll per witness, with the gear still on its owner. An item
    // granting perception must not stop working until the theft is complete.
    internal static int NoticeChance(Game g, Actor witness, bool owner, bool worn, int grams)
    {
        var p = g.Player;
        var skill = SkillDefinitions.Action(Talent.窃盗);
        int weight = (int)(15L * grams / TheftLimit(p));
        int risk = 45 + weight + (owner ? 22 : 0) + (worn ? 12 : 0) + (witness.Role == Role.Guard ? 12 : 0)
            - Math.Min(30, 4 * witness.Distance(p)) - 2 * Stats.Delta(p, Stat.器用);
        risk = Math.Clamp(risk, 5, 95) * (101 - skill.Level(p)) / 100;
        return 100 - skill.Chance(g, p, 100 - Math.Max(1, risk));
    }

    internal static bool Steal(Game g, Actor? carrier, Item item)
    {
        string problem = TheftProblem(g, carrier, item, out var station);
        if (problem.Length != 0) return Fail(g, problem);
        var p = g.Player;
        int x = carrier?.X ?? item.X, y = carrier?.Y ?? item.Y;
        int ownerId = station?.ShopOwnerId ?? item.ShopId;
        var owner = carrier ?? (ownerId != 0 ? g.Actors.Find(a => a.Id == ownerId && a.Alive) : null);
        bool worn = carrier != null && Gear.Equipped(carrier).Contains(item);
        int grams = Inventory.Mass(item);
        var witnesses = new HashSet<Actor>();
        foreach (var a in g.Actors)
        {
            if (a != owner && (a.Companion || a.Role is not (Role.Resident or Role.Guard or Role.Merchant or Role.Recruit or Role.Captive)))
                continue;
            if (Sim.SeesAction(g, a, p, x, y) && g.Roll(100) < NoticeChance(g, a, a == owner, worn, grams))
                witnesses.Add(a);
        }

        if (station != null && !Workstations.Take(g, station)) return Fail(g, Loc.T("Theft.Gone"));
        var source = carrier?.Bag ?? g.Ground;
        var oldShop = item.ShopId;
        bool wasStolen = item.Stolen;
        item.ShopId = 0;
        item.Stolen = true;
        if (item.Kind == Kind.Gold)
        {
            bool fromPurse = Purse(carrier, item);
            if (!Coinage.Move(g, fromPurse ? [item] : source, p.Bag, item, item.Coins, Coinage.Matching(p.Bag, item)))
            {
                item.ShopId = oldShop;
                item.Stolen = wasStolen;
                return false;
            }
            if (fromPurse) carrier!.Gold -= item.Coins;
        }
        else
        {
            if (worn)
            {
                var slot = Gear.WornAt(carrier!, item);
                Gear.Set(carrier!, slot, null);
                Stats.Refresh(carrier!);
                ModHooks.Equipment(g, carrier!, item, slot, false);
            }
            else if (station == null)
            {
                source.Remove(item);
                if (carrier != null && carrier.QuiverId == item.Id) carrier.QuiverId = 0;
            }
            foreach (var inside in item.Contents) inside.Stolen = true;
            ItemKnowledge.Track(g, item);
            p.ReceiveItem(item);
            if (Smithing.IsBench(item)) BaseKnowledge.Learn(p, item);
            if (item.Rarity == Rarity.Unique) Archive(g, item);
        }
        item.ShopMade = false;
        g.Log(Loc.T("Theft.Taken", item.Label));
        // Dropping and reclaiming one's own possessions grants no practice.
        if (owner != null) Talents.Train(g, p, Talent.窃盗);
        if (witnesses.Count == 0) return true;

        g.Log(Loc.T("Theft.Seen", witnesses.First().DisplayName(g), witnesses.Count));
        if (owner != null) witnesses.Add(owner);
        foreach (var a in witnesses)
            a.Affinity = Math.Max(-100, a.Affinity - (a == owner ? 30 : 15));

        var site = g.Site(g.At(x, y, p.Z).SiteId);
        if (site?.IsTown != true) site = g.Site(g.At(p.X, p.Y, p.Z).SiteId);
        if (site?.IsTown != true) return true;
        int count = 0;
        int alert = JusticeRules.For(g, site).Alert;
        foreach (var a in g.Actors)
        {
            if (a.SiteId != site.Id || a.Role != Role.Guard || !a.Alive || !Justice.Citizen(a)) continue;
            a.Hostile = true;
            a.Alert = alert;
            a.Sleep = 0;
            a.Pursuit = new(p.Id, p.X, p.Y, p.Z, g.Turn);
            count++;
        }
        if (count != 0) g.Log(Loc.T("Theft.Alarm", count));
        return true;
    }
}
