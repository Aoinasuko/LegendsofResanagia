namespace Resanagia;

public sealed record EffectEcho(long Due, int X, int Y, int Z, int? Owner, Essence Effect, int Power, int Seed);

public partial class Game
{
    public List<EffectEcho> Echoes = [];
    public Dictionary<long, Essence> Payloads = [];
}

internal static partial class Discipline
{
    // Environmental pools are neutral. They can affect the creator, bypass
    // party filtering, flow to lower floors, and keep attribution for deaths.
    internal static void ResidualEffect(Game g, Actor? source, int x, int y, int z, Formula f, bool repeat)
    {
        var field = new Residue
        {
            X = x,
            Y = y,
            Z = z,
            Owner = source?.Id ?? -1,
            Formula = f,
            End = g.Turn + f.Duration,
            Repeating = repeat
        };
        g.Fields.RemoveAll(r => r.X == x && r.Y == y && r.Z == z && r.Formula.Id == f.Id);
        g.Fields.Add(field);
        Sim.DrainPotion(g, field);
        Pulse(g, field);
    }
}

public static partial class Sim
{
    // Only terminal effects go into secondary discharges. The chosen effect
    // belongs to the original dose, never to a particular hit or victim.
    internal static long PayloadKey(Essence effect, int seed) => ((long)effect << 32) | (uint)seed;

    internal static Essence? Payload(Game g, Essence effect, int seed)
    {
        if (effect is not (Essence.Pillar or Essence.Spill or Essence.Nova or Essence.Echo)) return null;
        long key = PayloadKey(effect, seed);
        if (g.Payloads.TryGetValue(key, out var existing)) return existing;
        Essence[] options = effect switch
        {
            Essence.Pillar => [Essence.Ignite, Essence.Scorch, Essence.Dizzy, Essence.BurnPaper, Essence.Acid, Essence.Cut],
            Essence.Spill => [Essence.Poison, Essence.Soak, Essence.Acid, Essence.SlowPoison, Essence.Drowsy, Essence.Taint],
            Essence.Nova => [Essence.Stun, Essence.Drain, Essence.Shatter, Essence.Dizzy, Essence.SnuffLight],
            _ => [Essence.Heal, Essence.Light, Essence.Mana, Essence.Food, Essence.Air, Essence.Antidote]
        };
        return g.Payloads[key] = SharedEffects.Pick(new Random(seed), options);
    }

    internal static void TickEchoes(Game g)
    {
        if (g.Echoes.Count == 0) return;
        var due = g.Echoes.Where(e => e.Due <= g.Turn).ToArray();
        g.Echoes.RemoveAll(e => e.Due <= g.Turn);
        foreach (var e in due)
        {
            var source = Originator(g, e.Owner);
            var at = g.Occupant(e.X, e.Y, e.Z);
            if (g.Player.Distance(e.X, e.Y, e.Z) == 0) at = g.Player;
            if (e.Effect != Essence.Blast)
            {
                if (at != null) Flora.Apply(g, at, e.Effect, e.Power, source, true, e.Seed);
                continue;
            }
            foreach (var victim in g.Actors.Append(g.Player).Where(a => a.Alive && a.Distance(e.X, e.Y, e.Z) <= 1).ToArray())
            {
                if (source == g.Player && victim != source && !victim.Companion && !victim.Hostile) Provoke(g, victim);
                Harm(g, source, victim, 1, victim == at ? e.Power : (e.Power + 1) / 2, "余震", "物理", "打撲");
            }
        }
    }

    internal static int TeleportRadius(int power) => 2 + Math.Clamp(power, 1, 35);

    internal static void FieldEffect(Game g, Actor a, Essence effect, int power, Actor? source, bool magic, int seed)
    {
        int x = a.X, y = a.Y, z = a.Z, radius = Math.Clamp(1 + power / 5, 1, 4);
        var tile = g.At(x, y, z);
        var rng = new Random(seed);
        string label = Flora.Label(effect);
        int Dist(int u, int v) => Math.Max(Math.Abs(x - u), Math.Abs(y - v));
        bool Near(int u, int v, int w) => z == w && Dist(u, v) <= radius && Clear(g, x, y, u, v, z);
        bool Party(Actor t) => t == g.Player || t.Companion;
        bool Friend(Actor t) => Party(a) ? Party(t) : !Party(t) && t.Hostile == a.Hostile;
        Actor[] Around() => g.Actors.Append(g.Player).Where(t => t != a && t.Alive && Near(t.X, t.Y, t.Z))
            .OrderBy(t => a.Distance(t)).ThenBy(t => t.Id).ToArray();
        IEnumerable<(int X, int Y)> Cells(int range)
        {
            for (int v = y - range; v <= y + range; v++)
                for (int u = x - range; u <= x + range; u++)
                    if (g.Inside(u, v, z) && Clear(g, x, y, u, v, z)) yield return (u, v);
        }
        bool Floor(int u, int v) => g.Inside(u, v, z) && g.At(u, v, z) is
        { Passable: true, Aquatic: false, Terrain: not (Terrain.Lava or Terrain.Water or Terrain.Fall) };
        bool Free(int u, int v) => Floor(u, v) && g.Player.Distance(u, v, z) != 0 && g.Occupant(u, v, z) == null;
        void MoveTo(Actor t, int u, int v)
        {
            if (!t.Alive || t.Z != z || !Free(u, v)) return;
            (t.X, t.Y) = (u, v);
            Arrive(g, t);
        }
        void Shift(Actor t, int u, int v, int sign, int steps)
        {
            int dx = sign * Math.Sign(t.X - u), dy = sign * Math.Sign(t.Y - v);
            if (dx == 0 && dy == 0) dx = (seed & 1) == 0 ? 1 : -1;
            for (int n = 0; n < steps && t.Alive && t.Z == z; n++)
            {
                int tx = t.X + dx, ty = t.Y + dy;
                if (!Free(tx, ty))
                {
                    if (effect == Essence.Shove) Harm(g, source, t, 1, steps - n, label, "物理", "打撲");
                    break;
                }
                MoveTo(t, tx, ty);
                if (t.X != tx || t.Y != ty) break;
            }
        }
        void Apply(Actor target, Essence id, int n) => Flora.Apply(g, target, id, Math.Max(1, n), source, magic, seed);
        Dose Part(Essence id, int amount, Trigger trigger = Trigger.接触) =>
            new(id, Math.Max(1, amount), 100, Delivery.霧, trigger) { Seed = seed };
        void Field(int u, int v, int r, Shape form, int turns, bool repeat, params Dose[] doses)
        {
            var f = new Formula($"field-{effect}-{seed}", label, g.Year, 0, "", "", doses, "", false, Discipline.Harmful(effect),
                0, 0, r, form, turns);
            Discipline.ResidualEffect(g, source, u, v, z, f, repeat);
        }
        void Give(Item item)
        {
            (item.X, item.Y, item.Z) = (x, y, z);
            g.Ground.Add(item);
        }
        switch (effect)
        {
            case Essence.Pillar:
                Field(x, y, 0, Shape.霧, 3, true, Part(Essence.Ignite, 2), Part(Payload(g, effect, seed)!.Value, power / 2));
                break;
            case Essence.Spill:
                Field(x, y, 1, Shape.液溜まり, 6, false, Part(Payload(g, effect, seed)!.Value, power));
                break;
            case Essence.Nova:
                foreach (var t in Around().Prepend(a))
                {
                    Apply(t, Essence.Shock, power / 2);
                    Apply(t, Payload(g, effect, seed)!.Value, power / 3);
                }
                break;
            case Essence.Briar:
                foreach (var c in Cells(1).Where(c => Dist(c.X, c.Y) == 1 && Floor(c.X, c.Y)))
                    Field(c.X, c.Y, 0, Shape.霧, 4, false, Part(Essence.Cut, power / 2));
                break;
            case Essence.Rime:
                int dx = Math.Sign((source?.X ?? x + 1) - x), dy = Math.Sign((source?.Y ?? y) - y);
                if (dx == 0 && dy == 0) dx = 1;
                for (int i = 0; i <= radius && Floor(x + i * dx, y + i * dy); i++)
                    Field(x + i * dx, y + i * dy, 0, Shape.霧, 4, false, Part(Essence.Frostbite, power / 2));
                break;
            case Essence.Miasma:
                Field(x, y, radius, Shape.霧, 5, false, Part(Essence.Poison, power, Trigger.吸入), Part(Essence.Paralysis, 3, Trigger.滞在));
                break;
            case Essence.Mine:
            case Essence.Caltrops:
                if (effect == Essence.Caltrops) Harm(g, source, a, 4, power, label, wound: "切傷");
                if (tile.Terrain is Terrain.Floor or Terrain.Ground or Terrain.Grass)
                {
                    var t = z == 0 ? g.Pin(x, y) : tile;
                    t.Trap ??= new()
                    {
                        Kind = effect == Essence.Mine ? TrapKind.Lightning : TrapKind.Stone,
                        Power = power,
                        Found = source == g.Player || CanSee(g, x, y, z)
                    };
                }
                break;
            case Essence.Spring:
                Field(x, y, 0, Shape.液溜まり, 8, false, Part(Essence.Heal, power), Part(Essence.Antidote, power, Trigger.滞在));
                break;
            case Essence.Refuge:
                Field(x, y, 1, Shape.霧, 5, true, Part(Essence.Ward, 2)); break;
            case Essence.Glitter:
                Field(x, y, 2, Shape.霧, 6, false, Part(Essence.Light, 2), Part(Essence.Mana, power)); break;
            case Essence.Exchange:
                if (source != null && source != a && source.Z == z && source.Alive && Floor(x, y) && Floor(source.X, source.Y))
                {
                    (a.X, a.Y, source.X, source.Y) = (source.X, source.Y, x, y);
                    Arrive(g, a); Arrive(g, source);
                }
                break;
            case Essence.Shove: Shift(a, source?.X ?? x, source?.Y ?? y, 1, radius); break;
            case Essence.Reel: if (source != null && a != source) Shift(a, source.X, source.Y, -1, radius); break;
            case Essence.Vortex:
            case Essence.Scatter:
                foreach (var t in Around()) Shift(t, x, y, effect == Essence.Vortex ? -1 : 1, radius);
                break;
            case Essence.Rally:
                foreach (var t in Around().Where(t => Friend(t) && t.Distance(a) > 1))
                    foreach (var c in Cells(1).Where(c => Free(c.X, c.Y)).Take(1)) MoveTo(t, c.X, c.Y);
                break;
            case Essence.Teleport:
                // Sample the whole landing area, including squares beyond walls.
                int reach = TeleportRadius(power);
                var taken = g.Actors.Append(g.Player).Where(t => t.Alive && t.Z == z)
                    .Select(t => (t.X, t.Y)).ToHashSet();
                int options = 0, landingX = x, landingY = y;
                for (int v = y - reach; v <= y + reach; v++)
                    for (int u = x - reach; u <= x + reach; u++)
                    {
                        if (!Floor(u, v) || taken.Contains((u, v)) || !Recall.Safe(g, u, v, z)) continue;
                        if (g.Roll(++options) == 0) (landingX, landingY) = (u, v);
                    }
                if (options > 0) MoveTo(a, landingX, landingY);
                break;
            case Essence.Blink:
            case Essence.Escape:
            case Essence.StairCall:
            case Essence.Ambush:
                var cells = Cells(6).Where(c => Free(c.X, c.Y) && !Cooking.Burning(g, c.X, c.Y, z) &&
                    g.At(c.X, c.Y, z).Trap == null && Discipline.At(g, c.X, c.Y, z) == null);
                var foe = Around().FirstOrDefault(t => !Friend(t));
                if (effect == Essence.StairCall) cells = cells.Where(c => g.At(c.X, c.Y, z).Terrain == Terrain.Stairs).OrderBy(c => Dist(c.X, c.Y));
                else if (effect == Essence.Ambush) cells = cells.Where(c => foe?.Distance(c.X, c.Y, z) == 1);
                else if (effect == Essence.Escape && foe != null) cells = cells.OrderByDescending(c => foe.Distance(c.X, c.Y));
                else cells = cells.OrderBy(_ => g.Roll(10000));
                foreach (var c in cells.Take(1)) MoveTo(a, c.X, c.Y);
                break;
            case Essence.Chain:
                var struck = new HashSet<Actor>();
                Actor? next = a;
                for (int i = 0; i < 4 && next != null; i++)
                {
                    var t = next;
                    struck.Add(t);
                    Apply(t, Essence.Shock, power - i * 2);
                    next = g.Actors.Append(g.Player).Where(b => b.Alive && !struck.Contains(b) && b.Distance(t) <= 3 &&
                        Clear(g, t.X, t.Y, b.X, b.Y, z)).MinBy(b => b.Distance(t));
                }
                break;
            case Essence.Cinder:
                int flame = Math.Max(1, a.Burning);
                Apply(a, Essence.Ignite, power);
                foreach (var t in Around().Take(flame)) Apply(t, Essence.Ignite, flame);
                break;
            case Essence.Steam:
                if (tile.Aquatic || tile.Terrain is Terrain.Oasis or Terrain.Water) Blast(g, a, power, source, magic);
                else Apply(a, Essence.Ignite, 2);
                break;
            case Essence.Thunder:
                foreach (var t in Around().Prepend(a)) { t.Sleep = 0; if (Dist(t.X, t.Y) <= 1) Apply(t, Essence.Dizzy, 3); }
                break;
            case Essence.Solar: Harm(g, source, a, 1, z == 0 && g.Minute is >= 360 and < 1080 ? power * 2 : power / 2, label, wound: "火傷"); break;
            case Essence.Lunar: Apply(a, z < 0 || g.Minute is < 360 or >= 1080 ? Essence.Mana : Essence.Food, power); break;
            case Essence.Avalanche: Harm(g, source, a, 0, z < 0 || tile.Biome is Biome.Mountain or Biome.Alpine ? power * 2 : power, label, wound: "打撲"); break;
            case Essence.Aftershock: g.Echoes.Add(new(g.Turn + 3, x, y, z, source?.Id, Essence.Blast, power, seed)); break;
            case Essence.Lure:
                if (Floor(x, y)) Cooking.StartFire(g, x, y, z, 2 * power);
                ExposeGear(g, a, Hazard.Fire, power, magic);
                break;
            case Essence.Ripen:
            case Essence.Blight:
                if (z == 0) foreach (var c in Cells(radius))
                {
                    long key = Game.Index(c.X, c.Y, z);
                    if (g.Plots.TryGetValue(key, out var plot))
                        g.Plots[key] = plot with { Ready = effect == Essence.Ripen ? g.Turn : Math.Max(plot.Ready, g.Turn) + power * 12L };
                }
                break;
            case Essence.SeedRain:
                if (g.Plants.Count > 0) Give(Flora.Seed(g, g.Plants[rng.Next(g.Plants.Count)]));
                break;
            case Essence.WildGift:
                if (z == 0) foreach (var c in Cells(radius))
                    if (Farming.At(g, c.X, c.Y, z) is { } stand && stand.Mature(g)) { Give(Flora.Harvest(g, stand.Species)); break; }
                break;
            case Essence.Thaw:
                foreach (var cloud in g.Clouds.Where(c => c.Frozen && Near(c.X, c.Y, c.Z)))
                { cloud.Frozen = false; cloud.Start = g.Turn; cloud.End = g.Turn + 3; }
                break;
            case Essence.StillAir:
                g.Clouds.RemoveAll(c => Near(c.X, c.Y, c.Z));
                g.Fields.RemoveAll(f => f.Formula.Form == Shape.霧 && Near(f.X, f.Y, f.Z)); break;
            case Essence.WashAway:
                g.Fields.RemoveAll(f => !f.Formula.Spell && f.Formula.Form != Shape.霧 && Near(f.X, f.Y, f.Z));
                foreach (var t in Around().Prepend(a)) Extinguish(g, t);
                break;
            case Essence.Feast:
                foreach (var t in Around().Where(Friend).Prepend(a)) Apply(t, Essence.Food, power * 2);
                break;
            case Essence.Famine: a.Hunger = Math.Max(0, a.Hunger - power * 3); break;
            case Essence.FloodLungs: if (tile.Aquatic || z < 0 && tile.Terrain == Terrain.Water) a.Air = Math.Max(0, a.Air - power); break;
            case Essence.Foresight:
            case Essence.DispelTraps:
                if (effect == Essence.DispelTraps) g.Fields.RemoveAll(f => f.Armed && Near(f.X, f.Y, f.Z));
                foreach (var c in Cells(radius))
                {
                    var t = g.At(c.X, c.Y, z);
                    if (effect == Essence.DispelTraps) t.Trap = null;
                    else
                    {
                        if (t.Trap != null && Party(a)) t.Trap.Found = true;
                        if (t.SecretDoor && t.Terrain is Terrain.Wall or Terrain.Rock)
                        { t.SecretDoor = false; t.Terrain = Terrain.Door; if (Party(a)) g.Remember(c.X, c.Y, z, t); }
                    }
                }
                if (effect == Essence.Foresight && Party(a))
                    foreach (var i in g.Ground.Where(i => Near(i.X, i.Y, i.Z)).Concat(a.Bag))
                        if (i.Trap != null) i.Trap.Found = true;
                break;
            case Essence.Magnet:
                foreach (var i in g.Ground.Where(i => Near(i.X, i.Y, i.Z) && !Markets.Unpaid(i) &&
                    i.Kind is Kind.Weapon or Kind.Armor or Kind.Arrow && MaterialDefinitions.Of(i)?.Group == "metal"))
                    (i.X, i.Y) = (x, y);
                break;
            case Essence.Alarm:
                foreach (var t in Around().Where(t => !Friend(t))) { t.Sleep = 0; t.Alert = Math.Max(t.Alert, power); }
                break;
            case Essence.Silence: a.Silenced = Math.Max(a.Silenced, power); break;
            case Essence.Confuse: a.Confusion = Math.Max(a.Confusion, power); break;
            case Essence.Veil:
                foreach (var t in Around().Prepend(a)) t.Torch = 0;
                foreach (var c in Cells(radius)) g.Campfires.Remove(Game.Index(c.X, c.Y, z));
                break;
            case Essence.Echo:
                var op = Payload(g, effect, seed)!.Value;
                g.Echoes.Add(new(g.Turn + 2, x, y, z, source?.Id, op, power, seed));
                Apply(a, op, power);
                break;
            case Essence.MirrorPool:
                var field = g.Fields.LastOrDefault(f => f.Formula.Form == Shape.液溜まり && Near(f.X, f.Y, f.Z) &&
                    Dist(f.X, f.Y) > 0 && !f.Formula.Effects.Any(d => d.Effect == Essence.MirrorPool));
                if (field != null) Discipline.ResidualEffect(g, source, x, y, z, field.Formula, false);
                break;
            case Essence.Offering:
                var allies = Around().Where(t => Friend(t) && t.Mp < t.MaxMp).ToArray();
                if (allies.Length == 0) return;
                int amount = Math.Min(a.Mp, power) / allies.Length;
                foreach (var t in allies) { int gift = Math.Min(amount, t.MaxMp - t.Mp); t.Mp += gift; a.Mp -= gift; }
                break;
            default: throw new ArgumentOutOfRangeException(nameof(effect));
        }
    }
}
