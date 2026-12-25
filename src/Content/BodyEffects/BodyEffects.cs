namespace Resanagia;

// Allocated only while a timed effect is active. The amounts applied to
// mutable stats are saved too, so unrelated gains survive expiry and reload.
public sealed class BodyClock
{
    public int Doom, Fever, Still, Haste, Wither, Lifeline, Grounded, Shield, Barrier;
    public int? DoomSource, FeverSource;
    public bool Flies, WingFlight;
    internal bool Empty => (Doom | Fever | Still | Haste | Wither | Lifeline | Grounded | Shield) == 0;
}

public partial class Actor
{
    public BodyClock? BodyClock;
    internal bool Erased; // Used only when producing a corpse.
}

public static partial class Sim
{
    // SharedEffects has already applied resistance. Use the regular injury and
    // kill path for credit, drops, crime, history and the dragon's reward.
    internal static void BodyHit(Game g, Actor? source, Actor a, int slot, int amount, string name, string wound = "", bool impact = true) =>
        Harm(g, source, a, slot, amount, name, wound: wound, impact: impact);

    internal static Actor? BodySource(Game g, int? id) => Originator(g, id);
    internal static void HealPart(Actor a, int slot, int amount) => Treat(a, slot, amount, false);
    internal static void ReopenCut(Game g, Actor? source, Actor a, Wound cut, int n) =>
        Harm(g, source, a, cut.Slot, n, "古傷裂き", continuing: cut);
}

public static partial class Society
{
    internal static void DropAt(Game g, Actor a, Item item) => Put(g, item, a.X, a.Y, a.Z);
    internal static void RecallName(Game g, Actor a, Item item)
    {
        if (a == g.Player) Reveal(g, item);
        else item.Identified = true;
    }
}

internal static class BodyEffects
{
    // XML/BodyEffects.xml: ShatterGear, InstantHeal, InstantDeath, DeathClock, EraseSpecies,
    // BreakCurse, Staunch, PurgeStone, DeepScar, LifeDrain, ShareWounds, VitalSurge, LastBreath,
    // ManaBurn, ManaSiphon, BloodPrice, Dispel, ToxicBloom, Petrify, Vertigo, Lacerate,
    // Knockout, SnuffLight, Disarm, MendGear, InvertAffix, StripRune, Appraise, BlankPage,
    // Dilute, SealBag, ScatterPack, RechargeWand, DrainWand, Fletching, SpoilFood, HoneBlade,
    // TemperArmor, Salvage, NullPoison, Awaken, Haste, Wither, Fever, StillBlood, TrainTalent,
    // Amnesia, Growth, Reforge, ManaShield.
    static readonly Talent[] talents = Enum.GetValues<Talent>();
    static int Index(int seed, int count) => (int)(WorldGen.Sample(seed, 83, 107) % (uint)count);
    static Talent TalentOf(int seed) => talents[Index(seed, talents.Length)];
    public static string Skill(int seed) => TalentOf(seed).ToString();

    public static string Species(int seed)
    {
        var species = CreatureDefinitions.Playable.Select(p => p.Type.Name)
            .Concat(CreatureDefinitions.Monsters.Select(c => c.Name))
            .Concat(CreatureDefinitions.Special.Values.Select(c => c.Name))
            .Concat(CreatureDefinitions.Wildlife.SelectMany(b => b).Select(c => c.Name))
            .Distinct().ToArray();
        return species[Index(seed, species.Length)];
    }

    public static string Status(Actor a)
    {
        if (a.BodyClock is not { } b) return "";
        List<string> states = [];
        void Show(string name, int turns) { if (turns > 0) states.Add(name + turns); }
        Show(Loc.T("Log.BodyEffects.Status.01"), b.Doom);
        Show(Loc.T("Log.BodyEffects.Status.02"), b.Fever);
        Show(Loc.T("Log.BodyEffects.Status.03"), b.Still);
        Show(Loc.T("Log.BodyEffects.Status.04"), b.Wither);
        Show(Loc.T("Log.BodyEffects.Status.05"), b.Grounded);
        Show(Loc.T("Log.BodyEffects.Status.06"), b.Lifeline);
        Show(Loc.T("Log.BodyEffects.Status.07"), b.Haste);
        Show(Loc.T("Log.BodyEffects.Status.08"), b.Shield);
        return string.Join(" ", states);
    }

    static void RestoreFlight(Actor a, BodyClock b)
    {
        a.Flies = b.Flies;
        a.WingFlight = b.WingFlight;
        b.Grounded = 0;
    }

    static void ReleaseShield(Actor a, BodyClock b)
    {
        int prior = a.Innate.GetValueOrDefault("魔法") - b.Barrier;
        if (prior == 0) a.Innate.Remove("魔法");
        else a.Innate["魔法"] = prior;
        b.Shield = b.Barrier = 0;
    }

    public static void Tick(Game g, Actor a)
    {
        if (a.BodyClock is not { } b || !a.Alive) return;
        if (b.Doom > 0)
        {
            if (--b.Doom == 0)
            {
                Sim.BodyHit(g, Sim.BodySource(g, b.DoomSource), a, 1, a.Hp[1], "死の宣告");
                return;
            }
            if (a == g.Player && b.Doom <= 3) g.Log(Loc.T("Log.BodyEffects.Tick.01", b.Doom));
        }
        if (b.Fever > 0)
        {
            if (g.At(a.X, a.Y, a.Z).Terrain is Terrain.Water or Terrain.Sea or Terrain.Oasis) b.Fever = 0;
            else if (--b.Fever % 3 == 0)
            {
                Sim.BodyHit(g, Sim.BodySource(g, b.FeverSource), a, 0, 1, "熱病", "高熱", impact: false);
                if (!a.Alive) return;
            }
        }
        if (b.Lifeline > 0)
        {
            b.Lifeline--;
            int slot = a.Hp[0] * 4 <= a.MaxHp[0] ? 0 : a.Hp[1] * 4 <= a.MaxHp[1] ? 1 : -1;
            if (slot >= 0)
            {
                Sim.HealPart(a, slot, a.MaxHp[slot]);
                b.Lifeline = 0;
                if (a == g.Player || a.Companion) g.Log(Loc.T("Log.BodyEffects.Tick.02", a.DisplayName(g), Loc.Label(Sim.BodyPart(a, slot))));
            }
        }
        if (b.Still > 0) b.Still--;
        if (b.Haste > 0 && --b.Haste == 0) a.MutationSpeed -= 30;
        if (b.Wither > 0 && --b.Wither == 0) Stats.Mutate(a, Stat.筋力, 5);
        if (b.Grounded > 0 && --b.Grounded == 0) RestoreFlight(a, b);
        if (b.Shield > 0 && --b.Shield == 0) ReleaseShield(a, b);
        if (b.Empty) a.BodyClock = null;
    }

    // Death can modify the actor collection. Take one snapshot per wave and
    // resolve collateral resistance separately, never twice on the centre.
    static void Erase(Game g, Actor center, Actor? source, bool magic, int seed)
    {
        string race = Species(seed);
        var victims = g.Actors.Prepend(g.Player).Prepend(center)
            .Where(a => a.Alive && a.Species == race && a.Distance(center) <= 3).Distinct().ToArray();
        foreach (var a in victims)
        {
            if (Passives.Blocks(a, Essence.EraseSpecies)) continue;
            if (a != center)
            {
                int ward = Sim.Resistance(a, 1, SharedEffects.Of(Essence.EraseSpecies).Element);
                if (!Sim.Applies(g, 100, ward, magic ? Sim.Resistance(a, 1, "魔法") : 0)) continue;
                CreatureLore.Engage(g, source, a);
                if (source == g.Player && source != a && !a.Hostile && !a.Companion) Sim.Provoke(g, a);
            }
            a.Erased = true;
            Sim.BodyHit(g, source, a, 1, a.Hp[1], $"種族消滅（{race}）");
        }
    }

    static void ShareWound(Actor a, int n)
    {
        var w = a.Wounds.Where(w => w.Slot < 2).MaxBy(w => w.Loss);
        if (w == null) return;
        int leg = Enumerable.Range(2, 4).MaxBy(i => a.Hp[i]);
        int shift = Math.Min(Math.Min(n, w.Loss), Math.Min(a.Hp[leg] - 1, a.MaxHp[w.Slot] - a.Hp[w.Slot]));
        if (shift <= 0) return;
        a.Hp[w.Slot] += shift;
        a.Hp[leg] -= shift;
        w.Loss -= shift;
        if (w.Loss == 0) a.Wounds.Remove(w);
        a.Wounds.Add(new() { Name = w.Name, Source = w.Source, Turn = w.Turn, InflictedBy = w.InflictedBy, Slot = leg, Loss = shift });
    }

    static void ChangeVitality(Actor a, int amount)
    {
        if (!a.Alive || !a.HasVitality) return;
        a.VitalLoss = Math.Max(0, a.VitalLoss - amount);
        Sim.SyncVitality(a);
    }

    public static void Apply(Game g, Actor target, Essence effect, int power, Actor? source, bool magic, int seed)
    {
        if (!target.Alive || power <= 0 || Passives.Blocks(target, effect)) return;
        Actor a = target;
        int n = Math.Min(power, 100);
        int turns = Math.Clamp(n, 2, 60);
        BodyClock Clock() => a.BodyClock ??= new();
        string name = SharedEffects.Of(effect).Name;
        void Hit(int slot, int damage, string wound = "") => Sim.BodyHit(g, source, a, slot, damage, name, wound);
        void Tell(string text) { if (Sim.Witnessed(g, source, a)) g.Log(text); }

        switch (effect)
        {
            case Essence.InstantHeal:
                if (a.Passives.Contains("Undead")) { Sim.Heal(g, a, a.MaxHp[1], source); return; }
                for (int i = 0; i < a.Hp.Length; i++) if (a.Hp[i] > 0) a.Hp[i] = a.MaxHp[i];
                a.Wounds.Clear();
                a.CareSlot = -1;
                a.CareWound = null;
                a.VitalLoss = 0;
                Sim.SyncVitality(a);
                break;
            case Essence.InstantDeath:
                Hit(1, a.Hp[1]);
                return;
            case Essence.DeathClock:
                if (!Cooking.HasFlesh(a)) return;
                var clock = Clock();
                int delay = Math.Min(60, n);
                if (clock.Doom > 0 && clock.Doom <= delay) return;
                clock.Doom = delay;
                clock.DoomSource = source?.Id;
                Tell(Loc.T("Log.BodyEffects.Apply.01", a.DisplayName(g), delay));
                return;
            case Essence.EraseSpecies:
                Erase(g, a, source, magic, seed);
                return;
            case Essence.BreakCurse:
                if (a.BodyClock is not { } cursed) return;
                if (cursed.Wither > 0) Stats.Mutate(a, Stat.筋力, 5);
                cursed.Doom = cursed.Still = cursed.Fever = cursed.Wither = 0;
                cursed.DoomSource = cursed.FeverSource = null;
                if (cursed.Empty) a.BodyClock = null;
                break;
            case Essence.Staunch:
                foreach (var w in a.Wounds.Where(w => w.Bleeding)) w.Name = "縫合傷";
                break;
            case Essence.PurgeStone:
                if (a.Stone <= 0) return;
                Sim.Ward(a, a.Stone);
                a.Stone = 0;
                break;
            case Essence.DeepScar:
                if (a.Wounds.Where(w => !w.Permanent).MaxBy(w => w.Loss) is not { } scar) return;
                scar.Name = "凍傷";
                break;
            case Essence.LifeDrain:
                if (!a.HasVitality) return;
                int stolen = Math.Min(Math.Max(0, a.VitalHp), n * 2);
                ChangeVitality(a, -stolen);
                if (source != null && source != a) ChangeVitality(source, stolen);
                break;
            case Essence.ShareWounds:
                ShareWound(a, n);
                break;
            case Essence.VitalSurge:
                ChangeVitality(a, a.VitalLoss);
                break;
            case Essence.LastBreath:
                Clock().Lifeline = Math.Max(Clock().Lifeline, turns);
                break;
            case Essence.ManaBurn:
                int burn = Math.Min(a.Mp, n * 2);
                a.Mp -= burn;
                Hit(1, (burn + 1) / 2, "火傷");
                return;
            case Essence.BloodPrice:
                if (!a.HasVitality || a.SpellStocks.Count == 0) return;
                string spell = a.SpellStocks.MinBy(p => p.Value).Key;
                int stock = Math.Min(n, 10);
                a.SpellStocks[spell] += stock;
                ChangeVitality(a, -3 * stock);
                break;
            case Essence.Dispel:
                a.Protection = 0;
                if (a.BodyClock is { } blessed)
                {
                    if (blessed.Haste > 0) a.MutationSpeed -= 30;
                    blessed.Haste = blessed.Lifeline = 0;
                    ReleaseShield(a, blessed);
                    if (blessed.Empty) a.BodyClock = null;
                }
                break;
            case Essence.ToxicBloom:
                if (a.LatentToxins != null) (a.Toxins ??= []).AddRange(a.LatentToxins);
                a.LatentToxins = null;
                a.Onset = 0;
                a.NervePoison = Math.Max(a.NervePoison, Math.Min(a.Poison, turns));
                break;
            case Essence.Petrify:
                a.Stone = Math.Max(a.Stone, turns);
                break;
            case Essence.Vertigo:
                if (!a.Flies && !a.WingFlight && a.BodyClock is not { Grounded: > 0 }) return;
                var flight = Clock();
                if (flight.Grounded == 0) (flight.Flies, flight.WingFlight) = (a.Flies, a.WingFlight);
                flight.Grounded = Math.Max(flight.Grounded, turns);
                a.Flies = a.WingFlight = false;
                break;
            case Essence.Lacerate:
                if (a.Wounds.Where(w => !w.Permanent && w.Loss < 6 && a.Hp[w.Slot] > 0).MaxBy(w => w.Loss) is not { } cut) return;
                cut.Name = "切傷";
                cut.InflictedBy = source?.Id;
                Sim.ReopenCut(g, source, a, cut, n);
                return;
            case Essence.Knockout:
                Hit(0, Math.Max(1, n / 3), "打撲");
                ChangeVitality(a, -(a.MaxHp[0] - a.Hp[0]) * 2);
                break;
            case Essence.SnuffLight:
                if (source != null) source.Mp = Math.Min(source.MaxMp, source.Mp + (a.Torch + 9) / 10);
                a.Torch = 0;
                break;
            case Essence.NullPoison:
                a.Hunger = Math.Min(100, a.Hunger + a.Poison + a.HiddenPoison);
                a.Toxins = a.LatentToxins = null;
                a.Onset = 0;
                break;
            case Essence.Awaken:
                foreach (var sleeper in g.Actors.Prepend(g.Player).Prepend(a))
                    if (sleeper.Alive && sleeper.Distance(a) <= 2)
                        sleeper.Drowsy = sleeper.Sleep = 0;
                break;
            case Essence.Haste:
                if (Clock().Haste == 0) a.MutationSpeed += 30;
                Clock().Haste = Math.Max(Clock().Haste, turns);
                break;
            case Essence.Wither:
                if (Clock().Wither == 0) Stats.Mutate(a, Stat.筋力, -5);
                Clock().Wither = Math.Max(Clock().Wither, turns);
                break;
            case Essence.Fever:
                if (Clock().Fever < turns * 3)
                {
                    Clock().Fever = turns * 3;
                    Clock().FeverSource = source?.Id;
                }
                break;
            case Essence.StillBlood:
                Clock().Still = Math.Max(Clock().Still, turns);
                break;
            case Essence.TrainTalent:
                SkillDefinitions.Action(TalentOf(seed)).Practice(g, a, n);
                break;
            case Essence.Amnesia:
                if (a.ActionUses.Count == 0) return;
                var most = a.ActionUses.MaxBy(p => p.Value);
                a.ActionUses[most.Key] = Math.Max(0, most.Value - n);
                break;
            case Essence.Growth:
                Stats.Gain(g, a, Stats.All.MinBy(s => Stats.Base(a, s)), n * 3);
                break;
            case Essence.ManaShield:
                if (a.Mp <= 0) return;
                var shield = Clock();
                if (shield.Shield == 0)
                {
                    shield.Barrier = Math.Min(10, a.Mp);
                    a.Mp -= shield.Barrier;
                    a.Innate["魔法"] = a.Innate.GetValueOrDefault("魔法") + shield.Barrier;
                }
                shield.Shield = Math.Max(shield.Shield, turns);
                break;
            default:
                if (!InventoryEffect(g, a, effect, n, source, seed) && a == g.Player)
                    g.Log(Loc.T("Log.BodyEffects.Apply.02", name));
                break;
        }
    }

    // No manipulation of a trader's unpaid stock or of protected relics.
    // Containers block direct access; water uses the usual permeability rule.
    static bool InventoryEffect(Game g, Actor a, Essence effect, int n, Actor? source, int seed)
    {
        static bool Ordinary(Item i) => i.Rarity != Rarity.Unique && !Markets.Unpaid(i);
        var worn = Gear.Equipped(a).Where(Ordinary);
        var bag = a.Bag.Where(Ordinary);
        var wands = bag.Where(i => i.Kind == Kind.Wand);
        Item? Pick(IEnumerable<Item> items)
        {
            var pool = items.ToArray();
            return pool.Length == 0 ? null : pool[Index(seed, pool.Length)];
        }
        bool AlterRune(Predicate<GearEffect> match, Func<GearEffect, GearEffect?> replace, bool armor = false)
        {
            var gear = Pick(worn.Where(i => (!armor || i.Kind == Kind.Armor) && Array.Exists(i.Affixes, match)));
            if (gear == null) return false;
            // Catalog templates and their copies can share an array.
            var list = gear.Affixes.ToList();
            int at = list.FindIndex(match);
            if (effect == Essence.StripRune && ItemGuard.Blocks(g, a, gear)) return true;
            if (replace(list[at]) is { } rune) list[at] = rune;
            else list.RemoveAt(at);
            gear.Affixes = list.ToArray();
            Stats.Refresh(a);
            return true;
        }
        switch (effect)
        {
            case Essence.ShatterGear:
                if (Pick(worn.Where(i => i.Durability > 0)) is not { } broken) return false;
                if (!ItemGuard.Damage(g, a, broken, broken.Durability)) break;
                if (a == g.Player || a.Companion) g.Log(Loc.T("Log.BodyEffects.InventoryEffect.01", broken.Label));
                break;
            case Essence.Disarm:
                if (Pick(worn.Where(i => i.Kind == Kind.Weapon)) is not { } weapon) return false;
                var slot = Gear.WornAt(a, weapon);
                Gear.Set(a, slot, null);
                Society.DropAt(g, a, weapon);
                Stats.Refresh(a);
                ModHooks.Equipment(g, a, weapon, slot, false);
                break;
            case Essence.MendGear:
                var best = worn.MaxBy(i => i.Durability);
                var worst = worn.MinBy(i => i.Durability);
                if (best == null || worst == null) return false;
                int transfer = Math.Min(n * 2, (best.Durability - worst.Durability) / 2);
                if (transfer <= 0) return false;
                ItemGuard.Damage(g, a, best, transfer);
                worst.Durability += transfer;
                Stats.Refresh(a);
                break;
            case Essence.InvertAffix:
                return AlterRune(e => e.Value < 0, e => e with { Value = -e.Value });
            case Essence.StripRune:
                return AlterRune(e => e.Value > 0, _ => null);
            case Essence.Appraise:
                var learned = a.Bag.Concat(Gear.Equipped(a))
                    .Where(i => !Markets.Unpaid(i) && i.NameKnown &&
                        (a == g.Player ? PlantKnowledge.NeedsAppraisal(g, i) : !i.Identified)).ToArray();
                foreach (var i in learned) Society.RecallName(g, a, i);
                return learned.Length > 0;
            case Essence.BlankPage:
                if (Pick(bag.Where(i => i.Kind is Kind.Scroll or Kind.Book &&
                    (i.Effect != "白紙" || i.Entries is { Count: > 0 }))) is not { } page) return false;
                if (source != null) source.Mp = Math.Min(source.MaxMp, source.Mp + Math.Min(n, page.Power));
                Journals.Blank(page);
                break;
            case Essence.Dilute:
                bool diluted = false;
                foreach (var vial in Inventory.Exposed(a, true).Where(i => Ordinary(i) && i.Kind == Kind.Potion && i.Power > 1))
                {
                    diluted = true;
                    if (!ItemGuard.Blocks(g, a, vial)) vial.Power /= 2;
                }
                return diluted;
            case Essence.SealBag:
                if (Pick(bag.Where(i => i.Kind == Kind.Container && !i.Waterproof)) is not { } box) return false;
                box.Waterproof = true;
                break;
            case Essence.ScatterPack:
                var loose = bag.Where(i => i.Kind is not (Kind.Blood or Kind.Container) && !Detention.Locked(g, i))
                    .Take(Math.Clamp(n / 2, 1, 5)).ToArray();
                foreach (var i in loose)
                {
                    a.Bag.Remove(i);
                    if (a.QuiverId == i.Id) a.QuiverId = 0;
                    Society.DropAt(g, a, i);
                }
                return loose.Length > 0;
            case Essence.RechargeWand:
                var donor = wands.MaxBy(i => i.Charges);
                var empty = wands.FirstOrDefault(i => i.Charges == 0 && i.MaxCharges > 0);
                if (donor == null || empty == null || donor.Charges < 2) return false;
                int give = Math.Min(n, Math.Min(donor.Charges / 2, empty.MaxCharges));
                donor.Charges -= give;
                empty.Charges += give;
                break;
            case Essence.DrainWand:
                if (Pick(wands.Where(i => i.Charges > 0)) is not { } discharge) return false;
                int lost = Math.Min(n, discharge.Charges);
                discharge.Charges -= lost;
                a.Paralysis = Math.Max(a.Paralysis, lost);
                break;
            case Essence.ManaSiphon:
                if (a.Mp == 0 || Pick(wands.Where(i => i.Charges < i.MaxCharges)) is not { } siphon) return false;
                int spent = Math.Min(a.Mp, Math.Min(n, siphon.MaxCharges - siphon.Charges));
                a.Mp -= spent;
                siphon.Charges += spent;
                break;
            case Essence.Fletching:
                Society.DropAt(g, a, Arrows.Make(g, Index(seed, int.MaxValue)));
                break;
            case Essence.SpoilFood:
                if (Pick(bag.Where(i => i.Kind == Kind.Food && !i.Name.StartsWith("腐敗した", StringComparison.Ordinal))) is not { } meal) return false;
                var portion = Cooking.Food(meal) ?? new Portion("料理", meal.Name, false, false, 0);
                meal.Serving = portion with { Poison = portion.Poison + n };
                meal.Power = Math.Max(1, meal.Power / 2);
                meal.Name = "腐敗した" + meal.Name;
                meal.Appearance = "異臭のする食料";
                break;
            case Essence.HoneBlade:
                if (Pick(worn.Where(i => i.Kind == Kind.Weapon && Gear.Cuts(i) && !Gear.Bow(i) &&
                    i.Durability > 5 && i.Level < ItemLevels.MaxLevel)) is not { } blade) return false;
                ItemGuard.Damage(g, a, blade, 5);
                ItemLevels.Apply(blade, blade.Level + n);
                Stats.Refresh(a);
                break;
            case Essence.TemperArmor:
                return AlterRune(e => e.Kind == AffixKind.Resist && !e.Whole && e.Value > 0,
                    e => e with { Whole = true }, armor: true);
            case Essence.Salvage:
                if (Pick(bag.Where(i => i.Durability == 0 && Smithing.Salvageable(i))) is not { } scrap) return false;
                if (ItemGuard.Blocks(g, a, scrap)) break;
                var part = Workshop.Parts[scrap.MaterialId].Create(g);
                part.Stolen = scrap.Stolen;
                a.Bag[a.Bag.IndexOf(scrap)] = part;
                break;
            case Essence.Reforge:
                if (Pick(worn) is not { } relic) return false;
                if (ItemGuard.Blocks(g, a, relic)) break;
                var copy = relic.MakeCopy(g, relic.Identified);
                Gear.Enchant(g, copy);
                relic.Affixes = copy.Affixes;
                Stats.Refresh(a);
                break;
            default: throw new ArgumentOutOfRangeException(nameof(effect));
        }
        return true;
    }
}
