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
        var item = ItemDefinitions.Supply(g, rule.Basis.Id);
        item.WonderId = rule.Id;
        item.Year = year;
        item.Name = $"《{rule.Title}》";
        item.Appearance = item.Kind switch { Kind.Potion => "泡立つ薬瓶", Kind.Container => "刺繍のある鞄", _ => "金縁の巻物" };
        item.Effect = "奇跡";
        item.Price = 450;
        item.Rarity = Rarity.Unique;
        if (item.Kind == Kind.Container) item.Power = slots;
        return item;
    }

    public static bool NeedsHealing(Item item) =>
        item.Kind == Kind.Potion && Of(item)?.Boon?.Effect == Blessing.Heal;

    static string ConditionName(Window when) => when switch
    {
        Window.Always => "常に",
        Window.Day => "昼間",
        Window.Night => "夜間",
        Window.Underground => "地下",
        Window.Above => "地上2階以上",
        Window.Town => "街や村",
        Window.Wilderness => "野外",
        Window.Journey => "仲間が近くにいる時",
        Window.Alone => "一人の時",
        Window.Winter => "冬節",
        Window.Summer => "夏節",
        Window.Rest => "眠っている間",
        _ => throw new InvalidOperationException()
    };

    static string CargoName(Kind kind) => kind switch
    {
        Kind.Weapon => "武器",
        Kind.Armor => "防具と装飾",
        Kind.Potion => "薬",
        Kind.Food => "食料",
        Kind.Material => "交換品",
        Kind.Torch => "松明",
        Kind.Book => "魔法書",
        Kind.Scroll => "巻物",
        _ => throw new InvalidOperationException()
    };

    public static string Describe(Item item)
    {
        var rule = Of(item);
        string capacity = $"{(item.Waterproof ? "耐水" : "通常")}  収納 {item.Contents.Count}/{item.Power} 個";
        if (rule == null) return item.Kind == Kind.Container ? $"{capacity}  [Tab] で出し入れ" : "効能の定義がありません。";
        return item.Kind switch
        {
            Kind.Potion => $"何度でも飲める。{rule.Boon!.Text}。\n{range}歩以内の最寄りの敵に{rule.Element}の一撃（威力 {flaskDamage}）。",
            Kind.Container => $"{capacity}\n収納物は重さ {normal}%、{CargoName(rule.Favored!.Value)}は {favored}%。" +
                $"\n{blessingInterval} ターンごとに{rule.Boon!.Text}。",
            _ => $"{ConditionName(rule.When)}、{productionInterval} ターンごとに{rule.Product!.Name}を生む。" +
                $"\n手荷物に {stock} 個あると停止。読むと稼働を切り替える。" +
                $"\n{(item.WonderPaused ? "停止中" : "稼働中")}  {item.WonderCharge}/{productionInterval}"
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
                        g.Log($"地図に{place.Name}が浮かんだ。");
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
        if (item.Kind == Kind.Scroll)
        {
            item.WonderPaused = !item.WonderPaused;
            g.Log(item.WonderPaused ? "巻物の文字が薄れ、生成が止まった。" : "巻物の文字が光り、生成が再開した。");
            return true;
        }
        if (item.Kind != Kind.Potion) return false;
        Apply(g, rule.Boon!);
        g.Log($"{item.Label}を飲んだ。瓶は再び満ちた。");
        var target = g.Actors.Where(a => a.Alive && a.Hostile && !a.Companion &&
            a.Distance(p) <= range && Sim.CanSee(g, a)).MinBy(a => a.Distance(p));
        if (target != null)
            Sim.ElementHit(g, p, target, 1, flaskDamage, rule.Element, item.Label, true);
        return true;
    }

    // Only directly carried and identified wonders run. No retroactive charges
    // accrue while an item is inside another container or on the ground.
    public static void Tick(Game g)
    {
        Actor p = g.Player;
        foreach (var item in p.Bag.Where(i => i.Identified && !Markets.Unpaid(i) && i.WonderId.Length != 0 && !i.WonderPaused).ToArray())
        {
            var rule = Of(item);
            if (rule == null) continue;
            if (item.Kind == Kind.Container && ++item.WonderCharge >= blessingInterval)
            {
                item.WonderCharge = 0;
                Apply(g, rule.Boon!);
                g.Log($"{item.Label}から祝福があふれた。");
            }
            if (rule.Product is not { } product || !Active(g, rule.When) ||
                p.Bag.Count(i => i.BaseId == product.Id && i.Rarity != Rarity.Unique) >= stock) continue;
            if (item.WonderCharge < productionInterval) item.WonderCharge++;
            if (item.WonderCharge < productionInterval) continue;

            var template = g.Catalog.Where(i => i.BaseId == product.Id && i.Formula == null && i.Rarity != Rarity.Unique).MinBy(i => i.Price);
            var preview = template ?? new Item { BaseId = product.Id, Kind = product.Kind, Name = product.Name };
            if (!Society.CanCarry(p, [preview])) continue;
            var created = template?.MakeCopy(g.Id(), true) ?? ItemDefinitions.Supply(g, product.Id);
            p.Bag.Add(created);
            item.WonderCharge = 0;
            g.Log($"{item.Label}から{created.Label}が現れた。");
        }
    }
}
