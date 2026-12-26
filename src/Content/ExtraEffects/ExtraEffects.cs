namespace Resanagia;

// Retain the point of origin, the instigator and the exact modifier that was
// applied. Other equipment and mutations may change before an effect ends.
public sealed class ExtraPulse
{
    public int Left, X, Y, Z, Baseline, Change, Power;
    public int? Source;
}

public partial class Actor
{
    public int Infrared, Telepathy, Invisibility;
    public Dictionary<Essence, ExtraPulse>? Pulses;
}

public partial class Item
{
    public bool Feathered;
}

internal static class ExtraEffects
{
    public static string Status(Actor a) => a.Pulses == null ? "" :
        string.Join(" ", a.Pulses.Select(p => Flora.Label(p.Key) + p.Value.Left));

    static void Clear(Actor a, Essence id, ExtraPulse p)
    {
        switch (id)
        {
            case Essence.Deadeye: a.Precision -= p.Change; break;
            case Essence.EvasionDance: a.Dodge -= p.Change; break;
            case Essence.FaminePact: Stats.Mutate(a, Stat.筋力, -p.Change); break;
            case Essence.Snare or Essence.BorrowedTime: a.MutationSpeed -= p.Change; break;
            case Essence.Shiver: a.MinTemp -= p.Change; break;
        }
    }

    internal static void ClearHarmful(Actor a)
    {
        if (a.Pulses is not { } pulses) return;
        foreach (var (id, pulse) in pulses.ToArray())
        {
            if (!Discipline.Harmful(id)) continue;
            Clear(a, id, pulse);
            pulses.Remove(id);
        }
        if (pulses.Count == 0) a.Pulses = null;
    }

    static void Begin(Actor a, Essence id, int n, Actor? source)
    {
        var pulses = a.Pulses ??= [];
        if (pulses.Remove(id, out var old)) Clear(a, id, old);
        var p = pulses[id] = new() { X = a.X, Y = a.Y, Z = a.Z, Left = Math.Clamp(n + 2, 3, 32), Source = source?.Id, Power = n };
        switch (id)
        {
            case Essence.Deadeye: a.Precision += p.Change = 30; break;
            case Essence.EvasionDance: a.Dodge += p.Change = 20; break;
            case Essence.FaminePact: Stats.Mutate(a, Stat.筋力, p.Change = 6); break;
            case Essence.BorrowedTime: a.MutationSpeed += p.Change = 50; break;
            case Essence.ManaDebt: p.Baseline = a.Mp; break;
            case Essence.Sanctuary: p.Baseline = a.Hunger; break;
            case Essence.Shiver:
                p.Change = Math.Clamp(a.MaxTemp - a.MinTemp, 0, 15);
                a.MinTemp += p.Change;
                break;
        }
    }

    static bool SafeReturn(Game g, Actor a, ExtraPulse p) =>
        a.Z == p.Z && g.Inside(p.X, p.Y, p.Z) &&
        g.At(p.X, p.Y, p.Z) is { Passable: true, Aquatic: false, Terrain: not (Terrain.Lava or Terrain.Water) } &&
        g.Player.Distance(p.X, p.Y, p.Z) != 0 && g.Occupant(p.X, p.Y, p.Z) == null;

    public static void Tick(Game g, Actor a)
    {
        if (!a.Alive) return;
        if (a.Infrared > 0) a.Infrared--;
        if (a.Telepathy > 0) a.Telepathy--;
        if (a.Invisibility > 0) a.Invisibility--;
        if (a.Pulses is not { Count: > 0 } pulses) return;
        // Returning can itself trigger a new effect. A replacement must not
        // be decremented or have its modifier removed in the same tick.
        foreach (var (id, p) in pulses.ToArray())
        {
            if (!a.Alive) return;
            if (pulses.GetValueOrDefault(id) != p) continue;
            int distance = a.Distance(p.X, p.Y, p.Z);
            p.Left--;
            switch (id)
            {
                case Essence.Anchor:
                    if (p.Left == 0 && distance > 0 && SafeReturn(g, a, p))
                    {
                        (a.X, a.Y) = (p.X, p.Y);
                        Sim.Arrive(g, a);
                    }
                    break;
                case Essence.Tripwire:
                    if (distance > 0)
                        Sim.BodyHit(g, Sim.BodySource(g, p.Source), a, 4 + p.Left % 2,
                            Math.Min(distance, Math.Min(6, p.Power)), Flora.Label(id), "打撲");
                    break;
                case Essence.Snare:
                    if (distance > 0) p.Left = 0;
                    else if (p.Change > -50) { p.Change -= 10; a.MutationSpeed -= 10; }
                    break;
                case Essence.FaminePact:
                    a.Hunger = Math.Max(0, a.Hunger - 2);
                    if (a.Hunger == 0) p.Left = 0;
                    break;
                case Essence.Deadeye:
                    if (distance > 0) p.Left = 0;
                    break;
                case Essence.EvasionDance:
                    // Casting spends a turn. Allow that tick to pass before
                    // requiring the dancer to change position.
                    if (distance == 0 && p.Baseline != 0) p.Left = 0;
                    p.Baseline = 1;
                    (p.X, p.Y, p.Z) = (a.X, a.Y, a.Z);
                    break;
                case Essence.BorrowedTime:
                    a.MutationSpeed -= p.Change;
                    p.Change = p.Change == 50 ? -30 : 50;
                    a.MutationSpeed += p.Change;
                    break;
                case Essence.ManaDebt:
                    a.Mp = Math.Max(0, a.Mp - Math.Max(0, p.Baseline - a.Mp));
                    p.Baseline = a.Mp;
                    break;
                case Essence.Sanctuary:
                    if (a.Hunger > p.Baseline) p.Left = 0;
                    else
                    {
                        p.Baseline = a.Hunger;
                        a.NervePoison = a.Onset = 0;
                        a.LatentToxins = null;
                    }
                    break;
                case Essence.Nightmare:
                    if (a.Sleep > 0)
                    {
                        a.Sleep = 0;
                        Sim.BodyHit(g, Sim.BodySource(g, p.Source), a, 0, Math.Max(1, p.Power / 2), Flora.Label(id), "悪夢", impact: false);
                        p.Left = 0;
                    }
                    break;
            }
            if (p.Left <= 0 && pulses.GetValueOrDefault(id) == p)
            {
                Clear(a, id, p);
                pulses.Remove(id);
            }
        }
        if (pulses.Count == 0) a.Pulses = null;
    }

    static IEnumerable<(int X, int Y)> Area(Game g, Actor a, int range)
    {
        for (int y = a.Y - range; y <= a.Y + range; y++)
            for (int x = a.X - range; x <= a.X + range; x++)
                if (g.Inside(x, y, a.Z)) yield return (x, y);
    }

    static bool Ordinary(Item item) => item.Rarity != Rarity.Unique && !Markets.Unpaid(item);

    static bool Discover(Game g, Actor a, Essence id, int n)
    {
        if (a != g.Player) return false;
        int radius = Math.Clamp(n + 3, 4, 16);
        string Bearing(int x, int y) => Game.BearingFrom(a.X, a.Y, x, y);
        switch (id)
        {
            case Essence.Survey:
                foreach (var (x, y) in Area(g, a, radius))
                    g.Remember(x, y, a.Z, g.At(x, y, a.Z));
                break;
            case Essence.Dowsing:
                var water = Area(g, a, radius).Where(c => g.At(c.X, c.Y, a.Z).Terrain is Terrain.Water or Terrain.Oasis)
                    .OrderBy(c => a.Distance(c.X, c.Y)).Take(1).ToArray();
                if (water.Length == 0) return false;
                g.Log(Loc.T("Log.ExtraEffects.Discover.01", Bearing(water[0].X, water[0].Y)));
                break;
            case Essence.TreasureHunt:
                var treasure = g.Ground.Where(i => !Markets.Unpaid(i) && a.Distance(i.X, i.Y, i.Z) <= radius).MaxBy(i => i.Price);
                if (treasure == null) return false;
                g.Log(Loc.T("Log.ExtraEffects.Discover.02", Bearing(treasure.X, treasure.Y)));
                break;
            case Essence.TrapSense:
                var box = g.Ground.Where(i => i.Kind == Kind.Container && a.Distance(i.X, i.Y, i.Z) <= radius)
                    .MinBy(i => a.Distance(i.X, i.Y, i.Z));
                if (box == null) return false;
                int grams = (int)Math.Min(int.MaxValue, box.Contents.Sum(i => (long)Inventory.Mass(i)));
                g.Log(Loc.T("Log.ExtraEffects.Discover.03", Bearing(box.X, box.Y), box.Contents.Count, Inventory.Kg(grams)));
                break;
            case Essence.Heritage:
                int site = g.At(a.X, a.Y, a.Z).SiteId;
                if (site == 0 || g.History.LastOrDefault(h => h.SiteId == site && h.Year <= g.Year) is not { } record) return false;
                g.Log(Loc.T("Log.ExtraEffects.Discover.04", record.Year, record.Text));
                break;
            case Essence.Trail:
                if (g.Sites.Where(s => s.IsTown && !s.Discovered).MinBy(s => a.Distance(s.X, s.Y)) is not { } town) return false;
                town.Discovered = true;
                g.Log(Loc.T("Log.ExtraEffects.Discover.05", town.Name, Bearing(town.X, town.Y)));
                break;
        }
        return true;
    }

    public static void Apply(Game g, Actor a, Essence effect, int power, Actor? source)
    {
        int n = Math.Clamp(power, 1, 35);
        string name = Flora.Label(effect);
        void Hit(int part, int amount, string wound = "打撲")
        {
            if (amount > 0) Sim.BodyHit(g, source, a, part, amount, name, wound);
        }
        void Miss() { if (a == g.Player) g.Log(Loc.T("Log.ExtraEffects.Miss.01", name)); }

        switch (effect)
        {
            case Essence.Infrared: a.Infrared = Math.Max(a.Infrared, n * 5); break;
            case Essence.Telepathy: a.Telepathy = Math.Max(a.Telepathy, n * 4); break;
            case Essence.Invisibility: a.Invisibility = Math.Max(a.Invisibility, n * 3); break;
            case Essence.SensoryShock:
                int stun = Math.Min(n, (a.Infrared + a.Telepathy + 2) / 3);
                a.Dizziness = Math.Max(a.Dizziness, stun);
                a.Infrared = a.Telepathy = 0;
                break;
            case >= Essence.Survey and <= Essence.Trail:
                if (!Discover(g, a, effect, n)) Miss();
                break;
            case >= Essence.Anchor and <= Essence.Nightmare or Essence.Shiver:
                Begin(a, effect, n, source);
                break;
            case Essence.Reprieve:
                if (a.BodyClock is not { Doom: > 0 } b || b.Doom >= 60) { Miss(); break; }
                b.Doom = Math.Min(60, b.Doom + n);
                a.Silenced = Math.Max(a.Silenced, n);
                break;
            case Essence.BurningWill:
                if (a.Burning <= 0) { Miss(); break; }
                a.NervePoison = a.Paralysis = a.Sleep = 0;
                if (a.HasVitality && a.Unconscious)
                {
                    a.VitalLoss = a.MaxVitalHp / 2;
                    Sim.SyncVitality(a);
                }
                break;
            case Essence.Crystallize:
                if (a.Poison < 3 || !Workshop.Parts.TryGetValue("venom", out var venom)) { Miss(); break; }
                Sim.Detox(a, Math.Min(a.Poison, n + 2));
                Society.DropAt(g, a, venom.Create(g));
                break;
            case Essence.Molt:
                foreach (var w in a.Wounds.Where(w => w.Permanent)) { w.Name = "脱皮痕"; a.Exposure += 2; }
                break;
            case Essence.Panic:
                if (a.Confusion <= 0) { Miss(); break; }
                a.Paralysis = Math.Max(a.Paralysis, Math.Min(n, a.Confusion));
                a.Confusion = 0;
                break;
            case Essence.TransmutePain:
                int hurt = Enumerable.Range(0, a.Hp.Length).Count(i => a.Hp[i] < a.MaxHp[i]);
                a.Mp = Math.Min(a.MaxMp, a.Mp + hurt * ((n + 2) / 3));
                break;
            case Essence.MindOverBody:
                for (int i = 2; i <= 5 && a.Mp > 0; i++)
                    if (a.Hp[i] == 0) { a.Mp--; a.MindLimb = Math.Max(a.MindLimb, n * 4); }
                break;
            case Essence.Catalysis:
                var cut = a.Wounds.Where(w => w.Bleeding).MaxBy(w => w.Loss);
                if (cut == null || a.Poison == 0) { Miss(); break; }
                cut.InflictedBy = source?.Id;
                Sim.ReopenCut(g, source, a, cut, Math.Min(n, a.Poison));
                break;
            case Essence.Afterglow:
                if (a.Protection < 2) { Miss(); break; }
                var other = g.Actors.Prepend(g.Player).FirstOrDefault(t => t.Alive && t != a && t.Distance(a) <= 1 &&
                    (t == g.Player || t.Companion) == (a == g.Player || a.Companion) && t.Hostile == a.Hostile && t.Protection < a.Protection / 2);
                if (other == null) { Miss(); break; }
                Sim.Ward(other, a.Protection / 2);
                a.Protection -= a.Protection / 2;
                break;
            case Essence.Execution:
                if (a.Hp[1] * 2 <= a.MaxHp[1]) Hit(1, n * 2, "切傷");
                break;
            case Essence.Mercy:
                int limb = Enumerable.Range(2, 4).MaxBy(i => a.Hp[i]);
                Sim.MercifulHit(g, source, a, limb, n, name);
                break;
            case Essence.Shackle:
                Hit(1, 1 + Math.Min(n * 2, Society.LoadGrams(a) / 3000));
                break;
            case Essence.MirrorStrike:
                if (Gear.At(a, WearSlot.Shield) is { Durability: > 0 } shield)
                {
                    if (Ordinary(shield)) ItemGuard.Damage(g, a, shield, n * 3);
                }
                else Hit(3, n);
                break;
            case Essence.CoinShot:
                int coins = Math.Clamp(a.Gold, 0, n * 2);
                a.Gold -= coins;
                Hit(4, (coins + 1) / 2, "切傷");
                break;
            case Essence.DreamFeast:
                if (a.Sleep == 0 && a.Drowsy == 0) { Miss(); break; }
                if (source is { Alive: true }) source.Hunger = Math.Min(100, source.Hunger + n * 2);
                a.Sleep = a.Drowsy = 0;
                a.Mp = Math.Max(0, a.Mp - n);
                break;
            case Essence.NullStrike: Hit(1, Math.Clamp(a.MaxMp - a.Mp, 0, 2 * n)); break;
            case Essence.PackStrike:
                if (!g.Actors.Prepend(g.Player).Any(t => t != a && t.Alive && t.Species == a.Species && t.Distance(a) <= 4))
                    Hit(0, n, "孤独");
                break;
            case Essence.WallPin:
                int walls = Area(g, a, 1).Count(c => g.At(c.X, c.Y, a.Z).Terrain is Terrain.Wall or Terrain.Rock);
                Hit(1, Math.Min(n * 2, walls * ((n + 1) / 2)));
                break;
            case Essence.FrostShock:
                if (a.Burning > 0)
                {
                    int harm = Math.Min(a.Burning, n * 2);
                    int slot = a.BurnSlot;
                    Sim.Extinguish(g, a);
                    Hit(slot, harm, "凍傷");
                }
                break;
            case >= Essence.Rescribe and <= Essence.TreasureTax:
                if (!GearAndFood(g, a, effect, n)) Miss();
                break;
            default:
                if (!Surroundings(g, a, effect, n)) Miss();
                break;
        }
    }

    // Protect shop goods and relics. Conversion preserves ownership and uses
    // the normal inventory limit, including a full pack and matching stacks.
    static bool GearAndFood(Game g, Actor a, Essence effect, int n)
    {
        var goods = a.Bag.Where(Ordinary);
        bool Replace(Item old, params Item[] items)
        {
            if (!Society.CanCarry(a, items, [old])) return false;
            if (old.Stolen) foreach (var item in items) item.Stolen = true;
            a.Bag.Remove(old);
            foreach (var result in items) a.ReceiveItem(result);
            return true;
        }

        switch (effect)
        {
            case Essence.Rescribe:
                var book = goods.FirstOrDefault(i => i.Kind == Kind.Book && i.ReadCount > 0 && i.ReadsLeft > 0);
                if (book == null || goods.FirstOrDefault(i => i.BaseId == "stock-paper") is not { } paper) return false;
                book.ReadCount--;
                book.Stolen |= paper.Stolen;
                a.Bag.Remove(paper);
                break;
            case Essence.SpellTrade:
                if (a.SpellStocks.Count < 2) return false;
                var full = a.SpellStocks.MaxBy(p => p.Value);
                if (full.Value < 2 || a.SpellStocks.FirstOrDefault(p => p.Value == 0).Key is not { } empty) return false;
                int count = Math.Min(n, full.Value / 2);
                a.SpellStocks[full.Key] -= count;
                a.SpellStocks[empty] += count;
                break;
            case Essence.Unbind:
                if (goods.FirstOrDefault(i => i.Kind == Kind.Scroll && i.Effect != "白紙") is not { } scroll ||
                    !Workshop.Parts.TryGetValue("paper", out var sheet) || !Workshop.Parts.TryGetValue("ink", out var ink)) return false;
                return Replace(scroll, sheet.Create(g), ink.Create(g));
            case Essence.Temper:
                if (goods.FirstOrDefault(Mining.IsOre) is not { } ore) return false;
                return Replace(ore, Workshop.Parts[ore.MaterialId].Create(g));
            case Essence.Featherweight:
                if (goods.Where(i => i.Kind == Kind.Tool && !i.Feathered && i.Weight > 1).MaxBy(i => i.Weight) is not { } tool) return false;
                tool.Feathered = true;
                tool.Weight = (tool.Weight + 1) / 2;
                break;
            case Essence.BrittleWand:
                if (goods.FirstOrDefault(i => i.Kind == Kind.Wand && i.MaxCharges > 1) is not { } wand) return false;
                if (ItemGuard.Blocks(g, a, wand)) break;
                wand.MaxCharges--;
                wand.Charges = Math.Min(wand.MaxCharges, wand.Charges);
                break;
            case Essence.CollectTithe:
                int fee = Math.Min(n, Math.Min(a.Gold, a.Poison + a.NervePoison + a.HiddenPoison));
                if (fee <= 0) return false;
                a.Gold -= fee;
                Sim.Detox(a, fee);
                break;
            case Essence.DryRation:
                var meal = goods.FirstOrDefault(i => !i.Spoiled && Cooking.Food(i) is { Raw: true });
                if (meal == null || Cooking.Food(meal) is not { } fresh) return false;
                meal.Serving = fresh with { Raw = false, Detox = false, Poison = fresh.Detox ? 0 : fresh.Poison };
                meal.Weight = Math.Max(1, meal.Weight / 2);
                meal.Name = "干した" + meal.Name;
                break;
            case Essence.Germinate:
                var seed = goods.FirstOrDefault(i => i.Kind == Kind.Seed);
                if (seed == null || g.Plants.Find(p => p.Id == seed.PlantId) is not { } plant) return false;
                return Replace(seed, Flora.Harvest(g, plant));
            case Essence.Distill:
                if (!Area(g, a, 1).Any(c => g.At(c.X, c.Y, a.Z).Terrain is Terrain.Water or Terrain.Sea or Terrain.Oasis) ||
                    !Workshop.Parts.TryGetValue("water", out var water)) return false;
                Society.DropAt(g, a, water.Create(g));
                break;
            case Essence.TreasureTax:
                if (goods.FirstOrDefault(i => !i.Stolen && i.Kind == Kind.Resource && MaterialDefinitions.Of(i)?.Group == "gem")
                    is not { } gem) return false;
                a.ReceiveGold(g, (int)Math.Clamp((long)gem.Price * 2, 1, 200));
                a.Bag.Remove(gem);
                break;
            default: throw new ArgumentOutOfRangeException(nameof(effect));
        }
        return true;
    }

    static bool Surroundings(Game g, Actor a, Essence effect, int n)
    {
        int r = Math.Clamp(n, 2, 6);
        bool Near(int x, int y, int z) => a.Distance(x, y, z) <= r && Sim.Clear(g, a.X, a.Y, x, y, z);
        bool changed = false;
        switch (effect)
        {
            case Essence.Kindling:
                long? key = Area(g, a, r).Where(c => Near(c.X, c.Y, a.Z)).Select(c => (long?)Game.Index(c.X, c.Y, a.Z))
                    .Where(k => g.Campfires.GetValueOrDefault(k!.Value) > g.Turn).OrderBy(k => g.Campfires[k!.Value]).FirstOrDefault();
                if (key == null) return false;
                g.Campfires[key.Value] += n * 4;
                return true;
            case Essence.Fumigate or Essence.Pollinate or Essence.Mildew:
                if (a.Z != 0) return false;
                foreach (var (k, p) in g.Plots.Where(pair => Near(pair.Value.X, pair.Value.Y, 0)).ToArray())
                {
                    if (effect == Essence.Fumigate)
                        g.Plots[k] = p with { ProtectedUntil = Math.Max(p.ProtectedUntil, g.Turn + n * Farming.Day) };
                    else if (p.Ready <= g.Turn) continue;
                    else if (effect == Essence.Pollinate)
                    {
                        if (g.Plants.Find(plant => plant.Id == p.PlantId) is not { } crop || p.Amount >= crop.Yield + 5) continue;
                        g.Plots[k] = p with { Amount = p.Amount + 1 };
                    }
                    else
                    {
                        if (!p.Watered) continue;
                        long remaining = p.Ready - g.Turn;
                        g.Plots[k] = p with { Watered = false, Ready = p.Ready + Math.Min((long)p.Hours * Game.TurnsPerHour / 3, remaining / 3) };
                    }
                    changed = true;
                }
                break;
            case Essence.FallFruit:
                foreach (var (x, y) in Area(g, a, r))
                    if (Near(x, y, a.Z) && g.Regrows.Remove(Game.Index(x, y, a.Z))) changed = true;
                break;
            case Essence.Prolong:
                foreach (var field in g.Fields.Where(f => Near(f.X, f.Y, f.Z) && !f.Armed && f.End >= g.Turn &&
                    f.Formula.Form is Shape.霧 or Shape.液溜まり && f.Formula.Effects.Any(d => Discipline.Harmful(d.Effect))))
                {
                    // The field that caused this effect cannot extend itself.
                    if (field.Formula.Effects.Any(d => d.Effect == effect)) continue;
                    field.End += n;
                    changed = true;
                }
                break;
            case Essence.Inversion:
                bool party = a == g.Player || a.Companion;
                foreach (var trap in g.Fields.Where(f => f.Armed && f.Formula.Spell && f.Formula.Offensive && Near(f.X, f.Y, f.Z)
                    && Discipline.Affects(g, f.Formula, f.Party, f.Hostile, a)))
                {
                    trap.Party = party;
                    trap.Hostile = a.Hostile;
                    trap.Owner = a.Id;
                    changed = true;
                }
                break;
            case Essence.Discharge:
                for (int i = 0; i < g.Echoes.Count; i++)
                {
                    var pending = g.Echoes[i];
                    if (!Near(pending.X, pending.Y, pending.Z) || pending.Due <= g.Turn + 1) continue;
                    g.Echoes[i] = pending with { Due = g.Turn + 1 };
                    changed = true;
                }
                break;
            case Essence.Deflection:
                foreach (var (x, y) in Area(g, a, r).OrderBy(c => a.Distance(c.X, c.Y)))
                {
                    if (!Near(x, y, a.Z) || g.At(x, y, a.Z).Trap is not { Found: true } trap ||
                        trap.Kind == TrapKind.Stone && trap.Power == 1) continue;
                    trap.Kind = TrapKind.Stone;
                    trap.Power = 1;
                    return true;
                }
                break;
            default: throw new ArgumentOutOfRangeException(nameof(effect));
        }
        return changed;
    }
}
