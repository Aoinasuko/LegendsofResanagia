namespace Resanagia;

public static partial class Society
{
    static string DescribeGear(Item item)
    {
        var material = MaterialDefinitions.Of(item);
        string protection = item.Kind == Kind.Armor ? $"  断熱+{Protection(item)}" : "";
        int power = item.Kind == Kind.Armor ? Guard(item) : item.Power;
        string stats = item.Durability > 0 ? $"{item.Effect}+{power}{protection}" : "破損・効果なし";
        return $"{item.Material}製  {stats}  耐久 {item.Durability}/100  {material?.Properties}";
    }

    public static string Describe(Item item)
    {
        if (!item.Identified) return (item.NameKnown ? "名称判明・性能は未鑑定。" : "未鑑定。") +
            "情報屋（5G）か商人（8G）に依頼するか、鑑定の魔法を使おう。";
        if (item.Kind == Kind.Arrow) return Arrows.Describe(item);
        if (item.Kind == Kind.Potion && item.Formula is { Spell: false } medicine)
            return Discipline.Describe(medicine, Discipline.Bonus(item)) + "\n飲用・投擲・矢への塗布ができる。";
        if (item.Kind == Kind.Corpse)
            return Cooking.Warning(item.Serving) + "\n足元か荷物に置き、[Shift+F] 食材と料理で解体できる。";
        if (item.BaseId.StartsWith(Cooking.Prefix, StringComparison.Ordinal) && item.Kind is Kind.Tool or Kind.Ingredient)
            return item.Kind == Kind.Tool ? "携帯式の調理器具。持っていれば [Shift+F] から焚火なしで調理できる。" :
                "食材 2 点と組み合わせ、[Shift+F] から料理を試作できる。";
        if (item.Kind == Kind.Sign) return item.Inscription.Length == 0 ? "空の看板。[A] で文字を書く。" : item.Inscription;
        if (item.Kind == Kind.Cage) return "人ひとりを収容できる。地面に置き、[P → 捕虜と待遇] で管理する。";
        if (Arrows.Oil(item.Effect)) return "矢に塗る薬液。 " + Arrows.Preview(item);
        if (item.Kind == Kind.Container || item.WonderId.Length > 0) return Wonders.Describe(item);
        if (item.Effect == "白紙") return "白紙になり、魔力を失った。";
        if (item.Kind is Kind.Book or Kind.Scroll && item.Formula is { Spell: true } spell)
            return Arcana.Describe(item, spell);
        if (item.Kind == Kind.Wand && item.Formula is { Spell: true } bound)
            return Wands.Describe(item, bound);
        string effect = item.Effect;
        return item.Kind switch
        {
            Kind.Armor or Kind.Weapon => DescribeGear(item),
            Kind.Food => Nutrition.Describe(item),
            Kind.Torch => $"{item.Power} ターン、夜道を照らす。",
            Kind.Potion when effect == "魔力" => $"MPを {item.Power} 回復。",
            Kind.Potion when effect == "解毒" => $"毒を {item.Power} 減らし、傷を {item.Power / 2} 回復。",
            Kind.Potion when effect == "変異" => "体に突然変異を起こす。結果は予測できない。",
            Kind.Potion when effect == "水" => "ただの水。火を消せる。",
            Kind.Potion when effect == "毒液" => "有毒な液体。飲むと危険。",
            Kind.Potion => $"傷を {item.Power} 回復。全身・部位・傷を選べる。",
            Kind.Scroll when Spellcraft.Attack(effect) => Spellcraft.Details(effect) + $"\n術の強さ {item.Power}",
            Kind.Scroll => effect switch
            {
                "火矢" => "視界内で一番近い敵を攻撃する。",
                "治癒" => $"基礎回復量 {8 + item.Power * 2}。全身・部位・傷を選べる。",
                "守護" => $"基本 {30 + item.Power * 5} ターン、全身と荷物を保護する。",
                "灯明" => $"基本 {120 + 15 * item.Power} ターン、夜道を照らす。",
                Wands.ChargeSpell => $"魔法杖を基本 {1 + item.Power} 回分充填する。",
                _ => "荷物の先頭の未鑑定品を鑑定する。"
            },
            Kind.Book => $"「{item.Effect}」を習得。術の強さ {item.Power}\n" +
                (effect == Wands.ChargeSpell ? "MP を使って魔法杖の残り回数を回復する。" : Spellcraft.Details(effect)),
            Kind.Material => "部族との物々交換に使える品。",
            Kind.Blood => "リザナギアが与えた永遠の命の証。",
            _ => effect
        };
    }

    static void Archive(Game g, Item item)
    {
        if (g.Rumors.Find(r => r.ItemId == item.Id) is not { } rumor) return;
        rumor.Obsolete = true;
        rumor.Detail = item.Origin;
        if (item.Identified) rumor.Level = 3;
    }

    public static bool Pickup(Game g, Item item)
    {
        Actor p = g.Player;
        if (p.Distance(item.X, item.Y, item.Z) != 0 || !g.Ground.Contains(item)) return false;
        if (Detention.Locked(g, item)) return Fail(g, "使用中の檻は動かせない。");
        if (!CanCarry(p, [item])) return Fail(g, Inventory.Full);
        g.Ground.Remove(item);
        ItemKnowledge.Track(g, item);
        p.Bag.Add(item);
        if (Markets.Unpaid(item))
        {
            g.Log($"{item.Label}を棚から取った。[T] 店主に支払うか、[I] で棚に戻そう。");
            return true;
        }
        if (item.Rarity == Rarity.Unique) Archive(g, item);
        g.Log($"{item.Label}を拾った。");
        return true;
    }

    public static bool Drop(Game g, Item item)
    {
        Actor p = g.Player;
        if (item.Kind == Kind.Blood) return Fail(g, "竜の証は手放せない。");
        if (Markets.Unpaid(item)) return Markets.Return(g, item);
        if (!p.Bag.Remove(item)) return false;
        Put(g, item, p.X, p.Y, p.Z);
        g.Log($"{item.Label}を地面に置いた。");
        return true;
    }

    internal static bool Reveal(Game g, Item item)
    {
        item.Identified = true;
        ItemKnowledge.Learn(g, item);
        if (item.Rarity == Rarity.Unique) Archive(g, item);
        g.Log($"鑑定結果は「{item.Name}」。{Describe(item)}");
        return true;
    }

    public static bool Identify(Game g, Item item, bool magic)
    {
        Actor p = g.Player;
        if ((!p.Bag.Contains(item) && !Equipped(p).Contains(item)) || Markets.Unpaid(item)) return false;
        if (item.Identified) return Fail(g, "すでに鑑定済みだ。");
        int loss = 0;
        if (magic)
        {
            if (!p.Skills.Contains("鑑定")) return Fail(g, "鑑定の魔法書を読もう。");
            int cost = Talents.Cost(p, "鑑定");
            if (!p.Alive || p.Unconscious) return false;
            if (!SpellStock.Check(g, p, "鑑定")) return false;
            if (!Mana.CanPay(g, p, cost)) return Fail(g, $"鑑定には {cost}MP 必要だ。");
            loss = Mana.Reserve(g, p, "鑑定", cost);
            Talents.TrainSpell(g, p, "鑑定");
        }
        else
        {
            if (!g.Actors.Any(a => a.Alive && a.Role == Role.Merchant && !a.Hostile && a.Sleep <= 0 && !a.Unconscious && !Justice.Refuses(g, a)
                && a.Distance(p) <= 1)) return Fail(g, "営業中の商人の隣で鑑定を頼もう。");
            if (p.Gold < 8) return Fail(g, "鑑定には 8G 必要だ。");
            p.Gold -= 8;
        }
        Reveal(g, item);
        return Mana.Complete(g, loss);
    }

    const string NoScrollTarget = "この巻物を使える相手や品が見つからない。";

    static bool Invoke(Game g, string effect, int power, Item? scroll = null)
    {
        Actor p = g.Player;
        power = Talents.Power(p, effect, power);
        switch (effect)
        {
            case "鑑定":
                var unknown = p.Bag.Concat(Equipped(p)).FirstOrDefault(i => i != scroll && !i.Identified && !Markets.Unpaid(i));
                return unknown != null ? Reveal(g, unknown) : Fail(g, scroll is { Identified: false } ? NoScrollTarget : "鑑定できる品がない。");
            case "火矢":
                var target = g.Actors.Where(a => a.Alive && a.Hostile && !a.Companion &&
                    a.Distance(p) <= 8 && Sim.CanSee(g, a)).MinBy(a => a.Distance(p));
                return target != null ? Sim.Magic(g, target, scroll != null ? 12 + power * 2 : 9 + power, true) : Fail(g, "射程内に敵が見えない。");
            case "治癒":
                Sim.Heal(g, p, 8 + power * 2);
                g.Log("治癒の光が傷を包んだ。");
                return true;
            case "守護":
                Sim.Ward(p, 30 + power * 5);
                g.Log("守護の光が全身と荷物を包んだ。");
                return true;
            case "灯明":
                p.Torch += 120 + 15 * power;
                g.Log("宙に小さな火が灯った。");
                return true;
            default: return false;
        }
    }

    public static bool Cast(Game g, string skill)
    {
        Actor p = g.Player;
        if (!p.Alive || p.Unconscious) return false;
        if (!p.Skills.Contains(skill)) return Fail(g, "まだ習得していない。");
        if (!SpellStock.Check(g, p, skill)) return false;
        if (skill == Wands.ChargeSpell)
            return p.Bag.Find(Wands.NeedsCharge) is { } wand ? Wands.Recharge(g, p, wand) : Fail(g, "充填できる魔法杖がない。");
        if (Discipline.Spell(g, skill) is { } spell)
            return Arcana.Cast(g, p, Arcana.Nearest(g, spell), spell);
        int cost = Talents.Cost(p, skill);
        if (!Mana.CanPay(g, p, cost)) return Fail(g, $"魔力が足りない。必要 {cost}MP");
        if (Spellcraft.Attack(skill))
        {
            var target = g.Actors.Where(a => a.Alive && a.Hostile && a.Distance(p) <= 8 &&
                Sim.CanSee(g, a)).MinBy(a => a.Distance(p));
            return Spellcraft.Cast(g, target, skill);
        }
        if (!Invoke(g, skill, p.SpellRanks.GetValueOrDefault(skill, 1))) return false;
        if (skill != "火矢") Talents.TrainSpell(g, p, skill);
        return Mana.Pay(g, p, skill, cost);
    }

    public static bool Use(Game g, Item item)
    {
        Actor p = g.Player;
        if (!p.Alive || p.Unconscious || !p.Bag.Contains(item)) return false;
        if (Markets.Unpaid(item)) return Fail(g, "先に店主に代金を支払おう。");
        if (!TryUse(g, p, item)) return false;
        ItemKnowledge.Learn(g, item);
        return true;
    }

    static bool TryUse(Game g, Actor p, Item item)
    {
        if (item.WonderId.Length > 0) return Wonders.Use(g, item);
        if (item.Effect == "白紙") return Fail(g, "文字が消えていて読めない。");
        switch (item.Kind)
        {
            case Kind.Wand when item.Formula is { Spell: true } bound:
                return Arcana.Cast(g, p, Arcana.Nearest(g, bound), bound, item);
            case Kind.Scroll when item.Effect == Wands.ChargeSpell:
                return p.Bag.Find(Wands.NeedsCharge) is { } wand ? Wands.Recharge(g, p, wand, item) :
                    Fail(g, item.Identified ? "充填できる魔法杖がない。" : NoScrollTarget);
            case Kind.Weapon:
            case Kind.Armor:
                return Equip(g, item);
            case Kind.Food:
                if (p.Hunger >= 100) return Fail(g, "もう満腹だ。");
                p.Bag.Remove(item);
                Nutrition.Eat(g, p, item, source: p);
                break;
            case Kind.Torch:
                p.Torch += item.Power;
                g.Log($"松明に火をつけた。残り {p.Torch} ターン。");
                break;
            case Kind.Potion when item.Formula is { Spell: false } dose:
                p.Bag.Remove(item);
                g.Log($"{item.Name}を飲んだ。");
                Discipline.Apply(g, p, dose, Discipline.Bonus(item));
                return true;
            case Kind.Potion:
                if (Arrows.Oil(item.Effect)) return Fail(g, "矢に塗るための薬だ。");
                if (item.Effect is "水" or "毒液" or "変異") Sim.Drink(g, item);
                else if (item.Effect == "魔力") p.Mp = Math.Min(p.MaxMp, p.Mp + item.Power);
                else if (item.Effect == "解毒") { Sim.Detox(p, item.Power); Sim.Heal(g, p, item.Power / 2); }
                else Sim.Heal(g, p, item.Power);
                g.Log($"{item.Name}を飲んだ。");
                break;
            case Kind.Book:
                return Reading.Read(g, item);
            case Kind.Scroll:
                if (item.Formula is { Spell: true } spell)
                {
                    return Arcana.Cast(g, p, Arcana.Nearest(g, spell), spell, item);
                }
                else if (Spellcraft.Attack(item.Effect))
                {
                    var target = g.Actors.Where(a => a.Alive && a.Hostile && a.Distance(p) <= 8 &&
                        Sim.CanSee(g, a)).MinBy(a => a.Distance(p));
                    if (!Spellcraft.Cast(g, target, item.Effect, item)) return false;
                }
                else if (!Invoke(g, item.Effect, item.Power, item)) return false;
                else if (item.Effect != "火矢") Talents.TrainSpell(g, p, item.Effect);
                break;
            default: return Fail(g, Describe(item));
        }
        p.Bag.Remove(item);
        return true;
    }

    // Physical ownership is transferred, so even the rarest relic survives succession
    // as a single item at the fallen adventurer's last position.
    public static void OnDeath(Game g, Actor victim, Actor? attacker = null)
    {
        Sim.OnCitizenDeath(g, victim, attacker);
        Justice.OnDeath(g, victim, attacker);
        Errands.OnDeath(g, victim, attacker);
        Roads.OnDeath(g, victim);
        Markets.OnDeath(g, victim);
        Family.OnDeath(g, victim);
        Detention.OnDeath(g, victim);
        void Loot(Item i) => Put(g, i, victim.X, victim.Y, victim.Z);
        foreach (Item i in victim.Bag) Loot(i);
        victim.Bag.Clear();
        foreach (var item in Equipped(victim)) Loot(item);
        victim.Weapon = victim.Armor = null;
        victim.OtherGear.Clear();
        if (Cooking.Corpse(g, victim) is { } body) Loot(body);
        if (victim.Role is Role.Monster or Role.Beast or Role.Giant or Role.Demon)
        {
            if (g.Roll(3) == 0) Loot(TradeGood(g));
            if (g.Catalog.Count > 0 && (victim.Role != Role.Monster || g.Roll(2) == 0))
                Loot(Treasure(g, victim.Role == Role.Monster ? 2 : 6, victim.Level));
        }
        if ((attacker == g.Player || attacker?.Companion == true) && victim.Role != Role.Player)
        {
            int reward = victim.Gold + (victim.Role == Role.Monster ? g.Roll(4, 15) : 0);
            if (reward > 0) { g.Player.Gold += reward; victim.Gold = 0; g.Log($"{reward}G を得た。"); }
        }
        if (g.Rumors.Find(r => r.ActorId == victim.Id) is { } rumor)
        {
            rumor.Obsolete = true;
            if (attacker == g.Player || attacker?.Companion == true) rumor.Level = 3;
        }
    }
}
