namespace Resanagia;

public static partial class Society
{
    static string DescribeGear(Item item)
    {
        var material = MaterialDefinitions.Of(item);
        string protection = item.Kind == Kind.Armor ? Loc.T("Text.SocietyEquipment.DescribeGear.01", Protection(item)) : "";
        int power = EquipmentPower(item);
        string stats = item.Durability > 0 ? $"{item.Effect}+{power}{protection}" : Loc.T("Text.SocietyEquipment.DescribeGear.02");
        return Loc.T("Text.SocietyEquipment.DescribeGear.03", Loc.Label(item.Material), stats, item.Durability, material?.Properties);
    }

    public static string Describe(Item item) => item.Cursed
        ? Loc.T("GearCurse.Hint") + "\n" + DescribeItem(item) : DescribeItem(item);

    static string DescribeItem(Item item)
    {
        if (item.Kind == Kind.Gold) return Loc.T("Gold.Description");
        if (Journals.IsPage(item))
        {
            string summary = (Journals.Count(item) is { Length: > 0 } count ? count + "\n" : "") + Loc.T("Journal.Hint");
            return item.Entries is { Count: > 0 } notes
                ? summary + "\n\n" + string.Join("\n", notes.Take(3).Select(n => Grid.Cut(n.Title, 44)))
                : summary;
        }
        if (!item.Identified) return (item.NameKnown ? Loc.T("Text.SocietyEquipment.Describe.01") : Loc.T("Text.SocietyEquipment.Describe.02")) +
            Loc.T("Text.SocietyEquipment.Describe.03", SocialServices.Appraisal) + Journals.Reference(item);
        if (PotionMixing.Failed(item)) return Loc.T("Mix.Inert");
        if (item.Kind == Kind.Arrow) return Arrows.Describe(item);
        if (item.Kind == Kind.Seed && item.FloraWorld is { } world)
            return PlantKnowledge.Details(world, item);
        if (item.Kind == Kind.Potion && item.Formula is { Spell: false } medicine)
            return Discipline.Describe(medicine, Discipline.Bonus(item)) +
                (Effect_Enhance.Targeted(medicine) ? "\n" + Arcana.AimHint(medicine) : Loc.T("Text.SocietyEquipment.Describe.04"));
        if (item.Kind == Kind.Corpse)
            return item.Spoiled || item.Serving == null ? Loc.T("Corpse.NoMeat") :
                Cooking.Warning(item.Serving) + Loc.T("Text.SocietyEquipment.Describe.05");
        if (item.BaseId.StartsWith(Cooking.Prefix, StringComparison.Ordinal) && item.Kind is Kind.Tool or Kind.Ingredient)
            return item.Kind == Kind.Tool ? Loc.T("Text.SocietyEquipment.Describe.06") :
                Loc.T("Text.SocietyEquipment.Describe.07");
        if (item.Kind == Kind.Sign) return item.Inscription.Length == 0 ? Loc.T("Text.SocietyEquipment.Describe.08") : item.Inscription;
        if (item.Kind == Kind.Cage) return Loc.T("Text.SocietyEquipment.Describe.09");
        if (Arrows.Oil(item.Effect)) return Loc.T("Text.SocietyEquipment.Describe.10") + Arrows.Preview(item);
        if (item.Kind == Kind.Container || item.WonderId.Length > 0) return Wonders.Describe(item);
        if (item.Effect == "白紙") return Loc.T("Text.SocietyEquipment.Describe.11");
        if (item.Kind is Kind.Book or Kind.Scroll && item.Formula is { Spell: true } spell)
            return Arcana.Describe(item, spell);
        if (item.Kind == Kind.Wand && item.Formula is { Spell: true } bound)
            return Wands.Describe(item, bound);
        string effect = item.Effect;
        return item.Kind switch
        {
            Kind.Armor or Kind.Weapon => DescribeGear(item),
            Kind.Manual => Loc.T("Manual.Hint"),
            Kind.Food => Nutrition.Describe(item),
            Kind.Torch => Loc.T("Text.SocietyEquipment.Describe.12", item.EffectivePower),
            Kind.Potion when effect == "魔力" => Loc.T("Text.SocietyEquipment.Describe.13", item.EffectivePower),
            Kind.Potion when effect == "解毒" => Loc.T("Text.SocietyEquipment.Describe.14", item.EffectivePower, item.EffectivePower / 2),
            Kind.Potion when effect == "変異" => Loc.T("Text.SocietyEquipment.Describe.15"),
            Kind.Potion when effect == "水" => Loc.T("Text.SocietyEquipment.Describe.16"),
            Kind.Potion when effect == "毒液" => Loc.T("Text.SocietyEquipment.Describe.17"),
            Kind.Potion => Loc.T("Text.SocietyEquipment.Describe.18", item.EffectivePower),
            Kind.Scroll when Spellcraft.Attack(effect) => Spellcraft.Details(effect) + Loc.T("Text.SocietyEquipment.Describe.19", item.EffectivePower),
            Kind.Scroll => effect switch
            {
                "火矢" => Loc.T("Text.SocietyEquipment.Describe.20"),
                "治癒" => Loc.T("Text.SocietyEquipment.Describe.21", 8 + item.EffectivePower * 2),
                "守護" => Loc.T("Text.SocietyEquipment.Describe.22", 30 + item.EffectivePower * 5),
                "灯明" => Loc.T("Text.SocietyEquipment.Describe.23", 120 + 15 * item.EffectivePower),
                Recall.Spell => Loc.T("Recall.Description"),
                Wands.ChargeSpell => Loc.T("Text.SocietyEquipment.Describe.24", 1 + item.EffectivePower),
                _ => Loc.T("Text.SocietyEquipment.Describe.25")
            },
            Kind.Book => Loc.T("Text.SocietyEquipment.Describe.26", Loc.Label(item.Effect), item.EffectivePower) +
                (effect == Wands.ChargeSpell ? Loc.T("Text.SocietyEquipment.Describe.27") : Spellcraft.Details(effect)),
            Kind.Material => Loc.T("Text.SocietyEquipment.Describe.28"),
            Kind.Blood => Loc.T("Text.SocietyEquipment.Describe.29"),
            Kind.Tool => Loc.Xml("Items", item.BaseId, "effect", effect).Replace("{power}",
                (ItemDefinitions.Behavior(item) is Item_Expedition tool ? tool.Strength(item) : item.EffectivePower).ToString()),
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

    internal static bool CanReachGround(Game g, int x, int y, int z)
    {
        var p = g.Player;
        if (p.Distance(x, y, z) > 1 || !g.Inside(x, y, z) || g.At(x, y, z).ClosedDoor) return false;
        return x == p.X || y == p.Y || !g.At(x, p.Y, z).Opaque || !g.At(p.X, y, z).Opaque;
    }

    public static bool Pickup(Game g, Item item)
    {
        Actor p = g.Player;
        if (!CanReachGround(g, item.X, item.Y, item.Z) || !g.Ground.Contains(item)) return false;
        if (Markets.Unpaid(item) && p.Distance(item.X, item.Y) != 0 &&
            (g.Actors.Find(a => a.Id == item.ShopId) is not { Alive: true } owner || !Markets.InsideShop(g, owner)))
            return Fail(g, Loc.T("Ground.Inside"));
        if (Detention.Locked(g, item)) return Fail(g, Loc.T("Log.SocietyEquipment.Pickup.01"));
        if (!CanCarry(p, [item])) return Fail(g, Inventory.Full);
        if (item.Kind == Kind.Gold && !Markets.Unpaid(item))
        {
            string label = item.Label;
            if (!Coinage.Move(g, g.Ground, p.Bag, item, item.Coins, Coinage.Matching(p.Bag, item))) return false;
            g.Log(Loc.T("Log.SocietyEquipment.Pickup.03", label));
            return true;
        }
        g.Ground.Remove(item);
        ItemKnowledge.Track(g, item);
        p.ReceiveItem(item);
        if (Markets.Unpaid(item))
        {
            g.Log(Loc.T("Log.SocietyEquipment.Pickup.02", item.Label));
            return true;
        }
        if (Smithing.IsBench(item)) BaseKnowledge.Learn(p, item);
        item.ShopMade = false; // Claimed before a raid ended, even if later dropped in the shop.
        if (item.Rarity == Rarity.Unique) Archive(g, item);
        g.Log(Loc.T("Log.SocietyEquipment.Pickup.03", item.Label));
        return true;
    }

    public static bool Drop(Game g, Item item, int? coins = null)
    {
        Actor p = g.Player;
        if (item.Kind == Kind.Blood) return Fail(g, Loc.T("Log.SocietyEquipment.Drop.01"));
        if (Markets.Unpaid(item)) return Markets.Return(g, item);
        if (item.Kind == Kind.Gold)
        {
            int amount = coins ?? item.Coins;
            if (!Coinage.Move(g, p.Bag, g.Ground, item, amount, Coinage.Matching(g.Ground, item, p))) return false;
            g.Log(Loc.T("Log.SocietyEquipment.Drop.02", Loc.T("Gold.Amount", amount)));
            return true;
        }
        if (!p.Bag.Remove(item)) return false;
        Put(g, item, p.X, p.Y, p.Z);
        g.Log(Loc.T("Log.SocietyEquipment.Drop.02", item.Label));
        return true;
    }

    internal static bool Reveal(Game g, Item item)
    {
        item.Identified = true;
        PlantKnowledge.Learn(g, item, appraisal: true);
        ItemKnowledge.Learn(g, item);
        if (item.Rarity == Rarity.Unique) Archive(g, item);
        g.Log(Loc.T("Log.SocietyEquipment.Reveal.01", item.Label), LogTone.Notice);
        return true;
    }

    public static bool Identify(Game g, Item item, bool magic)
    {
        Actor p = g.Player;
        if ((!p.Bag.Contains(item) && !Equipped(p).Contains(item)) || Markets.Unpaid(item)) return false;
        if (!PlantKnowledge.NeedsAppraisal(g, item)) return Fail(g, Loc.T("Log.SocietyEquipment.Identify.01"));
        int loss = 0;
        if (magic)
        {
            if (!p.Skills.Contains("鑑定")) return Fail(g, Loc.T("Log.SocietyEquipment.Identify.02"));
            int cost = Talents.Cost(p, "鑑定");
            if (!p.Alive || p.Unconscious) return false;
            if (!SpellStock.Check(g, p, "鑑定")) return false;
            if (!Mana.CanPay(g, p, cost)) return Fail(g, Loc.T("Log.SocietyEquipment.Identify.03", cost));
            loss = Mana.Reserve(g, p, "鑑定", cost);
            Talents.TrainSpell(g, p, "鑑定");
        }
        else
        {
            if (!g.Actors.Any(a => a.Alive && a.Role == Role.Merchant && !a.Hostile && a.Sleep <= 0 && !a.Unconscious && !Justice.Refuses(g, a)
                && !Doors.ShopClosed(g, a) && a.Distance(p) <= 1)) return Fail(g, Loc.T("Log.SocietyEquipment.Identify.04"));
            if (p.Gold < 8) return Fail(g, Loc.T("Log.SocietyEquipment.Identify.05"));
            p.Gold -= 8;
        }
        Reveal(g, item);
        return Mana.Complete(g, loss);
    }

    static readonly string NoScrollTarget = Loc.T("Text.SocietyEquipment.NoScrollTarget.01");

    static bool Invoke(Game g, string effect, int power, Item? scroll = null)
    {
        Actor p = g.Player;
        int strength = SpellAmplification.Strength(p, effect, Talents.Power(p, effect, power), scroll != null);
        switch (effect)
        {
            case "鑑定":
                var unknown = p.Bag.Concat(Equipped(p)).FirstOrDefault(i => i != scroll && !Markets.Unpaid(i) && PlantKnowledge.NeedsAppraisal(g, i));
                return unknown != null ? Reveal(g, unknown) : Fail(g, scroll is { Identified: false } ? NoScrollTarget : Loc.T("Log.SocietyEquipment.Invoke.01"));
            case "火矢":
                var target = g.PreferredEnemy(8);
                return target != null ? Sim.Magic(g, target, strength, true) : Fail(g, Loc.T("Log.SocietyEquipment.Invoke.02"));
            case "治癒":
                Sim.Heal(g, p, strength);
                CombatVisuals.Spell(g, p, p, effect);
                g.Log(Loc.T("Log.SocietyEquipment.Invoke.03"), LogTone.Recovery);
                return true;
            case "守護":
                Sim.Ward(p, strength);
                CombatVisuals.Spell(g, p, p, effect);
                g.Log(Loc.T("Log.SocietyEquipment.Invoke.04"));
                return true;
            case "灯明":
                p.Torch += strength;
                CombatVisuals.Spell(g, p, p, effect);
                g.Log(Loc.T("Log.SocietyEquipment.Invoke.05"));
                return true;
            default: return false;
        }
    }

    public static bool Cast(Game g, string skill)
    {
        Actor p = g.Player;
        if (!p.Alive || p.Unconscious) return false;
        if (!p.Skills.Contains(skill)) return Fail(g, Loc.T("Log.SocietyEquipment.Cast.01"));
        if (!SpellStock.Check(g, p, skill)) return false;
        if (skill == Recall.Spell) return Fail(g, Loc.T("Recall.Select"));
        if (skill == Wands.ChargeSpell)
            return p.Bag.Find(Wands.NeedsCharge) is { } wand ? Wands.Recharge(g, p, wand) : Fail(g, Loc.T("Log.SocietyEquipment.Cast.02"));
        if (Discipline.Spell(g, skill) is { } spell)
            return Arcana.Cast(g, p, Arcana.Nearest(g, spell), spell);
        int cost = Talents.Cost(p, skill);
        if (!Mana.CanPay(g, p, cost)) return Fail(g, Loc.T("Log.SocietyEquipment.Cast.03", cost));
        if (Spellcraft.Attack(skill))
        {
            var target = g.PreferredEnemy(8);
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
        if (Markets.Unpaid(item)) return Fail(g, Loc.T("Log.SocietyEquipment.Use.01"));
        if (!TryUse(g, p, item)) return false;
        ItemKnowledge.Learn(g, item);
        if (ModHooks.Active) ModHooks.Used(g, p, item);
        return true;
    }

    static bool TryUse(Game g, Actor p, Item item)
    {
        if (Journals.IsPage(item)) return Journals.Read(g, item);
        if (item.WonderId.Length > 0) return Wonders.Use(g, item);
        if (item.Effect == "白紙") return Fail(g, Loc.T("Log.SocietyEquipment.TryUse.01"));
        if (ItemDefinitions.Behavior(item) is Item_Usable handler)
            return ModHooks.Use(g, p, item, handler);
        switch (item.Kind)
        {
            case Kind.Wand when item.Formula is { Spell: true } bound:
                return Arcana.Cast(g, p, Arcana.Nearest(g, bound), bound, item);
            case Kind.Scroll when item.Effect == Recall.Spell:
                return Fail(g, Loc.T("Recall.Select"));
            case Kind.Scroll when item.Effect == Wands.ChargeSpell:
                return p.Bag.Find(Wands.NeedsCharge) is { } wand ? Wands.Recharge(g, p, wand, item) :
                    Fail(g, item.Identified ? Loc.T("Log.SocietyEquipment.TryUse.02") : NoScrollTarget);
            case Kind.Weapon:
            case Kind.Armor:
                return Equip(g, item);
            case Kind.Food:
                if (p.Hunger >= 100) return Fail(g, Loc.T("Log.SocietyEquipment.TryUse.03"));
                p.Bag.Remove(item);
                Nutrition.Eat(g, p, item, source: p);
                break;
            case Kind.Potion when item.Formula is { Spell: false } dose:
                bool coating = Effect_Enhance.Targeted(dose);
                if (coating && Effect_Enhance.Resolve(p, item) == null) return Fail(g, Loc.T("Infusion.Empty"));
                p.Bag.Remove(item);
                g.Log(Loc.T(coating ? "Infusion.Coated" : "Log.SocietyEquipment.TryUse.04", item.Label));
                Discipline.Apply(g, p, dose, Discipline.Bonus(item));
                return true;
            case Kind.Potion:
                if (PotionMixing.Failed(item)) { g.Log(Loc.T("Mix.Inert")); break; }
                if (Arrows.Oil(item.Effect)) return Fail(g, Loc.T("Log.SocietyEquipment.TryUse.05"));
                if (item.Effect is "水" or "毒液" or "変異") Sim.Drink(g, item);
                else if (item.Effect == "魔力") p.Mp = Math.Min(p.MaxMp, p.Mp + item.EffectivePower);
                else if (item.Effect == "解毒") { Sim.Detox(p, item.EffectivePower); Sim.Heal(g, p, item.EffectivePower / 2); }
                else Sim.Heal(g, p, item.EffectivePower);
                g.Log(Loc.T("Log.SocietyEquipment.TryUse.04", item.Label));
                break;
            case Kind.Manual:
                return MartialArts.Read(g, item);
            case Kind.Book:
                return Reading.Read(g, item);
            case Kind.Scroll:
                if (item.Formula is { Spell: true } spell)
                {
                    return Arcana.Cast(g, p, Arcana.Nearest(g, spell), spell, item);
                }
                else if (Spellcraft.Attack(item.Effect))
                {
                    var target = g.PreferredEnemy(8);
                    if (!Spellcraft.Cast(g, target, item.Effect, item)) return false;
                }
                else if (!Invoke(g, item.Effect, item.EffectivePower, item)) return false;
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
        var removed = Equipped(victim).Select(item => (Slot: Gear.WornAt(victim, item), Item: item)).ToArray();
        foreach (var pair in removed) Loot(pair.Item);
        victim.Weapon = victim.Armor = null;
        victim.OtherGear.Clear();
        foreach (var (slot, item) in removed) ModHooks.Equipment(g, victim, item, slot, false);
        if (Cooking.Corpse(g, victim) is { } body) Loot(body);
        if (victim.Role is Role.Monster or Role.Beast or Role.Giant or Role.Demon)
        {
            if (LootData.Chance(g, LootData.EnemyTradeEvery)) Loot(TradeGood(g));
            if (g.Catalog.Count > 0 && (victim.Role != Role.Monster || LootData.Chance(g, LootData.MonsterEvery)))
                foreach (var item in Treasure(g, new(LootSource.Enemy, g.Site(g.At(victim.X, victim.Y, victim.Z).SiteId),
                    victim.Z, victim.Role == Role.Monster ? 2 : 6, victim.Level, victim, attacker))) Loot(item);
        }
        if ((attacker == g.Player || attacker?.Companion == true) && victim.Role != Role.Player)
        {
            int reward = victim.Gold + (victim.Role == Role.Monster ? g.Roll(4, 15) : 0);
            if (reward > 0) { g.Player.ReceiveGold(g, reward); victim.Gold = 0; g.Log(Loc.T("Log.SocietyEquipment.OnDeath.01", reward)); }
        }
        if (g.Rumors.Find(r => r.ActorId == victim.Id) is { } rumor)
        {
            rumor.Obsolete = true;
            if (attacker == g.Player || attacker?.Companion == true) rumor.Level = 3;
        }
    }
}
