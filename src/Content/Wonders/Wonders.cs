namespace Resanagia;

public partial class Game
{
    // The same wonder cannot be commissioned again after a sale or a succession.
    public HashSet<string> MadeWonders = [];
}

public partial class Item
{
    public bool WonderPaused;
}

public partial class Actor
{
    public HashSet<int>? MappedSites;
}

internal static partial class Wonders
{
    static Rule? Of(Item item) => item.WonderId.Length == 0 ? null : All.GetValueOrDefault(item.WonderId);

    internal static Item Create(Game g, Rule rule, int year)
    {
        if (rule.AncientOnly && year != 0) throw new InvalidOperationException("古代限定の道具は後世に作れません。");
        var item = rule.Basis.Kind == Kind.Wand ? rule.Basis.Create(g, g.Pick(rule.Basis.Materials)) :
            ItemDefinitions.Supply(g, rule.Basis.Id);
        item.WonderId = rule.Id;
        item.Year = year;
        item.Name = ItemNames.Unique(g, item, rule.Tool?.Name ?? rule.Basis.Label);
        item.Recipe = rule.Title;
        item.Appearance = item.Kind switch { Kind.Journal => rule.Title, Kind.Potion => "泡立つ薬瓶",
            Kind.Container => rule.Basis.Preserve ? rule.Basis.Label : "刺繍のある鞄", Kind.Scroll => "金縁の巻物", _ => rule.Basis.Label };
        item.Effect = "奇跡";
        item.Price = 450;
        item.Rarity = Rarity.Unique;
        if (item.Kind == Kind.Container) item.Power = slots;
        if (rule.Tool?.Source is "InfiniteWand" or "EternalTorch" or "EternalLantern") InitEternal(g, item);
        return item;
    }

    public static bool NeedsHealing(Item item) =>
        item.Kind == Kind.Potion && Of(item)?.Boon?.Effect == Blessing.Heal;

    static string ConditionName(Window when) => when switch
    {
        Window.Always => Loc.T("Text.Wonders.ConditionName.01"),
        Window.Day => Loc.T("Text.Wonders.ConditionName.02"),
        Window.Night => Loc.T("Text.Wonders.ConditionName.03"),
        Window.Underground => Loc.T("Text.Wonders.ConditionName.04"),
        Window.Above => Loc.T("Text.Wonders.ConditionName.05"),
        Window.Town => Loc.T("Text.Wonders.ConditionName.06"),
        Window.Wilderness => Loc.T("Text.Wonders.ConditionName.07"),
        Window.Journey => Loc.T("Text.Wonders.ConditionName.08"),
        Window.Alone => Loc.T("Text.Wonders.ConditionName.09"),
        Window.Winter => Loc.T("Text.Wonders.ConditionName.10"),
        Window.Summer => Loc.T("Text.Wonders.ConditionName.11"),
        Window.Rest => Loc.T("Text.Wonders.ConditionName.12"),
        _ => throw new InvalidOperationException()
    };

    static string CargoName(Kind kind) => kind switch
    {
        Kind.Weapon => Loc.T("Text.Wonders.CargoName.01"),
        Kind.Armor => Loc.T("Text.Wonders.CargoName.02"),
        Kind.Potion => Loc.T("Text.Wonders.CargoName.03"),
        Kind.Food => Loc.T("Text.Wonders.CargoName.04"),
        Kind.Material => Loc.T("Text.Wonders.CargoName.05"),
        Kind.Torch => Loc.T("Text.Wonders.CargoName.06"),
        Kind.Book => Loc.T("Text.Wonders.CargoName.07"),
        Kind.Scroll => Loc.T("Text.Wonders.CargoName.08"),
        _ => throw new InvalidOperationException()
    };

    static Boon Flask(Item item, Boon boon) => boon with { Power = boon.Power + item.Enhancement };

    public static string Describe(Item item)
    {
        var rule = Of(item);
        if (rule?.Tool is { AncientOnly: true } tool) return DescribeArtifact(item, tool);
        string capacity = Loc.T("Text.Wonders.Describe.03", (item.Waterproof ? Loc.T("Text.Wonders.Describe.01") : Loc.T("Text.Wonders.Describe.02")), item.Contents.Count, item.Power);
        if (Freshness.Cooled(item)) capacity += "\n" + Freshness.Description(item);
        if (rule == null) return item.Kind == Kind.Container ? Loc.T("Text.Wonders.Describe.04", capacity) : Loc.T("Text.Wonders.Describe.05");
        return item.Kind switch
        {
            Kind.Journal => Journals.Count(item),
            Kind.Potion => Loc.T("Text.Wonders.Describe.06", Flask(item, rule.Boon!).Text, range, rule.Element, flaskDamage + item.Enhancement),
            Kind.Container => Loc.T("Text.Wonders.Describe.07", capacity, normal, CargoName(rule.Favored!.Value), favored) +
                Loc.T("Text.Wonders.Describe.08", blessingInterval, rule.Boon!.Text),
            _ => Loc.T("Text.Wonders.Describe.09", ConditionName(rule.When), productionInterval, rule.Product!.Name) +
                Loc.T("Text.Wonders.Describe.10", stock) +
                $"\n{(item.WonderPaused ? Loc.T("Text.Wonders.Describe.11") : Loc.T("Text.Wonders.Describe.12"))}  {item.WonderCharge}/{productionInterval}"
        };
    }

    public static int WeightPercent(Item box, Item child)
    {
        if (!box.Identified || Of(box)?.Favored is not { } kind) return 100;
        return child.Kind == kind ? favored : normal;
    }

    static IEnumerable<Actor> Companions(Game g) =>
        g.Actors.Where(a => a.Alive && a.Companion && a.Distance(g.Player) <= 6);

    static bool Active(Game g, Window window)
    {
        var p = g.Player;
        return window switch
        {
            Window.Always => true,
            Window.Day => g.Minute is >= 360 and < 1080,
            Window.Night => g.Minute is < 360 or >= 1080,
            Window.Underground => p.Z < 0 && !g.At(p.X, p.Y, p.Z).Aquatic,
            Window.Above => p.Z > 0,
            Window.Town => g.Site(g.At(p.X, p.Y, p.Z).SiteId)?.IsTown == true,
            Window.Wilderness => p.Z == 0 && g.At(p.X, p.Y).SiteId == 0,
            Window.Journey => Companions(g).Any(),
            Window.Alone => !Companions(g).Any(),
            Window.Winter => g.Day >= 90,
            Window.Summer => g.Day is >= 30 and < 60,
            Window.Rest => p.Sleep > 0,
            _ => false
        };
    }

    static void Apply(Game g, Boon boon)
    {
        var effect = boon.Effect switch
        {
            Blessing.Heal => Essence.Heal,
            Blessing.Mana => Essence.Mana,
            Blessing.Antidote => Essence.Antidote,
            Blessing.Meal => Essence.Food,
            Blessing.Lamp => Essence.Light,
            Blessing.Air => Essence.Air,
            Blessing.Ward => Essence.Ward,
            Blessing.Shelter => Essence.Shelter,
            Blessing.Repair => Essence.Repair,
            Blessing.Map => Essence.Map,
            Blessing.Rescue => Essence.Rescue,
            _ => throw new ArgumentOutOfRangeException(nameof(boon))
        };
        ApplyBlessing(g, g.Player, effect, boon.Power, extendLight: false);
    }

    internal static void ApplyBlessing(Game g, Actor p, Essence effect, int amount, bool extendLight = true, Actor? source = null)
    {
        if (!p.Alive || amount <= 0) return;
        switch (effect)
        {
            case Essence.Heal: Sim.Heal(g, p, amount, source); break;
            case Essence.Mana: p.Mp = Math.Min(p.MaxMp, p.Mp + amount); break;
            case Essence.Antidote: Sim.Detox(p, amount); break;
            case Essence.Food: p.Hunger = Math.Min(100, p.Hunger + amount); break;
            case Essence.Light: p.Torch = extendLight ? p.Torch + amount : Math.Max(p.Torch, amount); break;
            case Essence.Air: p.Air = Math.Min(p == g.Player ? Talents.Breath(p) : Sim.MaxAir, p.Air + amount); break;
            case Essence.Ward: Sim.Ward(p, amount); break;
            case Essence.Shelter: p.Exposure = Math.Max(0, p.Exposure - amount); break;
            case Essence.Repair:
                var worn = Society.Equipped(p).MinBy(i => i.Durability);
                if (worn is { Durability: < 100 })
                {
                    worn.Durability = Math.Min(100, worn.Durability + amount);
                    Stats.Refresh(p);
                }
                break;
            case Essence.Map:
                bool shared = p == g.Player || p.Companion;
                foreach (var place in g.Sites.Where(s => !s.IsTown && s.Kind != SiteKind.Lair &&
                        (shared ? !s.Discovered : p.MappedSites?.Contains(s.Id) != true))
                    .OrderBy(s => p.Distance(s.X, s.Y)).Take(amount))
                {
                    if (shared)
                    {
                        place.Discovered = true;
                        g.Log(Loc.T("Log.Wonders.ApplyBlessing.01", place.Name));
                    }
                    else
                    {
                        (p.MappedSites ??= []).Add(place.Id);
                        foreach (var r in g.Rumors.Where(r => r.SiteId == place.Id && !r.Witnesses.Contains(p.Id)))
                            r.Witnesses.Add(p.Id);
                    }
                }
                break;
            case Essence.Rescue:
                bool party = p == g.Player || p.Companion;
                foreach (var ally in g.Actors.Append(g.Player))
                {
                    if (ally == p || !ally.Alive || ally.Distance(p) > 6) continue;
                    bool friend = party ? ally == g.Player || ally.Companion :
                        ally != g.Player && !ally.Companion && ally.Hostile == p.Hostile;
                    if (friend) Sim.Heal(g, ally, amount, source ?? p);
                }
                break;
            default: throw new ArgumentOutOfRangeException(nameof(effect));
        }
    }

    public static bool Use(Game g, Item item)
    {
        Actor p = g.Player;
        if (Markets.Unpaid(item) || !p.Bag.Contains(item) || Of(item) is not { } rule) return false;
        if (rule.Tool is { AncientOnly: true } tool) return UseArtifact(g, item, tool);
        if (item.Kind == Kind.Scroll)
        {
            item.WonderPaused = !item.WonderPaused;
            g.Log(item.WonderPaused ? Loc.T("Log.Wonders.Use.01") : Loc.T("Log.Wonders.Use.02"));
            return true;
        }
        if (item.Kind != Kind.Potion) return false;
        Apply(g, Flask(item, rule.Boon!));
        g.Log(Loc.T("Log.Wonders.Use.03", item.Label));
        var target = g.Actors.Where(a => a.Alive && a.Hostile && !a.Companion &&
            a.Distance(p) <= range && Sim.CanSee(g, a)).MinBy(a => a.Distance(p));
        if (target != null)
            Sim.ElementHit(g, p, target, 1, flaskDamage + item.Enhancement, rule.Element, item.Label, true);
        SocialHistory.Bless(g, item, SocialHistory.Trigger.Drink);
        return true;
    }

    // Only directly carried and identified wonders run. No retroactive charges
    // accrue while an item is inside another container or on the ground.
    public static void Tick(Game g)
    {
        SocialHistory.Tick(g);
        Actor p = g.Player;
        foreach (var item in p.Bag.Where(i => !Markets.Unpaid(i) && i.WonderId.Length != 0 && !i.WonderPaused).ToArray())
        {
            var rule = Of(item);
            if (rule == null) continue;
            if (rule.AncientOnly)
            {
                if (item.WonderCharge > 0) item.WonderCharge--;
                continue;
            }
            if (!item.Identified) continue;
            if (item.Kind == Kind.Container && ++item.WonderCharge >= blessingInterval)
            {
                item.WonderCharge = 0;
                Apply(g, rule.Boon!);
                g.Log(Loc.T("Log.Wonders.Tick.01", item.Label));
            }
            if (rule.Product is not { } product || !Active(g, rule.When) ||
                p.Bag.Count(i => i.BaseId == product.Id && i.Rarity != Rarity.Unique) >= stock) continue;
            if (item.WonderCharge < productionInterval) item.WonderCharge++;
            if (item.WonderCharge < productionInterval) continue;

            var template = g.Catalog.Where(i => i.BaseId == product.Id && i.Formula == null && i.Rarity != Rarity.Unique).MinBy(i => i.Price);
            var preview = template ?? new Item { BaseId = product.Id, Kind = product.Kind, Name = product.Name };
            if (!Society.CanCarry(p, [preview])) continue;
            var created = template?.MakeCopy(g, true) ?? ItemDefinitions.Supply(g, product.Id);
            p.ReceiveItem(created);
            item.WonderCharge = 0;
            g.Log(Loc.T("Log.Wonders.Tick.02", item.Label, created.Label));
        }
    }
}
