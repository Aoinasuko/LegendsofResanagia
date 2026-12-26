using System.Text.Json.Serialization;

namespace Resanagia;

public enum TrapKind
{
    Arrow, Stone, Acid, PoisonDart, Firebolt, Frostbolt, Lightning, Drain,
    Pit, EquipmentCurse, Teleport, SpellBurst, Quicksand, BlackWind, Silence
}

public sealed class Trap
{
    public string Id = nameof(TrapKind.Arrow);
    [JsonIgnore]
    public TrapKind Kind
    {
        get => Enum.TryParse<TrapKind>(Id, out var kind) ? kind : (TrapKind)(-1);
        set { Id = value.ToString(); Spell = null; }
    }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public Formula? Spell;
    public int Power = 7;
    public bool Found;
    internal TrapDefinitions.Rule Rule => TrapDefinitions.All[Id];
    public string Name => Spell == null ? Rule.Name : Loc.T("Traps.Inscribed", Rule.Name, Spell.Name);
    public string Description => Loc.T("Text.Traps.Description.01", Power, Rule.Info) +
        (Spell == null ? "" : "\n" + string.Join("\n", Spell.Effects.Select(d => Exposure.Description(d))));
}

public partial class Tile
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool SecretDoor;
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public Trap? Trap;
}

public partial class Item
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public Trap? Trap;
}

// Keep the actual mechanism and container in the selection. Another trap in
// the same square, or one installed afterwards, must never be disarmed by it.
internal sealed record TrapTarget(int X, int Y, int Z, Item? Box, Trap Trap);

internal static class Traps
{
    public static int Radius => TrapDefinitions.Radius;

    static int Skill(Actor p) => Talents.Level(p, Talent.探知) - 1 + 2 * Stats.Delta(p, Stat.器用);

    public static int Chance(Game g, Trap trap) => Math.Clamp(70 + Skill(g.Player) - 2 * trap.Power - trap.Rule.Disarm, 5, 100);

    static bool Attempt(Game g, int chance) => chance >= 100 || g.Roll(100) < Math.Max(5, chance);

    static IEnumerable<TrapTarget> Targets(Game g, int cx, int cy, int radius, bool found)
    {
        var p = g.Player;
        for (int y = cy - radius; y <= cy + radius; y++)
            for (int x = cx - radius; x <= cx + radius; x++)
                if (g.At(x, y, p.Z).Trap is { } trap && trap.Found == found && Sim.CanSee(g, x, y))
                    yield return new(x, y, p.Z, null, trap);
        foreach (var box in g.Ground)
            if (box.Z == p.Z && Math.Abs(box.X - cx) <= radius && Math.Abs(box.Y - cy) <= radius &&
                box.Trap is { } trap && trap.Found == found && box.Kind == Kind.Container && !Markets.Unpaid(box) &&
                Sim.CanSee(g, box.X, box.Y))
                yield return new(box.X, box.Y, box.Z, box, trap);
        if (p.Distance(cx, cy) > radius) yield break;
        foreach (var box in p.Bag)
            if (box.Trap is { } trap && trap.Found == found && box.Kind == Kind.Container && !Markets.Unpaid(box))
                yield return new(p.X, p.Y, p.Z, box, trap);
    }

    public static IEnumerable<TrapTarget> Nearby(Game g) => Targets(g, g.Player.X, g.Player.Y, 1, true);

    internal static IEnumerable<TrapTarget> At(Game g, int x, int y) =>
        g.Player.Distance(x, y) <= 1 && g.Inside(x, y, g.Player.Z) ? Targets(g, x, y, 0, true) : [];

    public static bool Search(Game g) => Search(g, 0);

    internal static bool Search(Game g, int bonus)
    {
        var p = g.Player;
        if (!p.Alive || Sim.Immobilized(p)) return false;
        int skill = Skill(p) + bonus, found = 0;
        bool Spot(int x, int y, int power, int penalty = 0) =>
            Attempt(g, 64 + skill - penalty - 2 * power - 6 * p.Distance(x, y));
        string Where(int x, int y) => p.Distance(x, y) == 0 ? Loc.T("Text.Traps.Where.01") : Game.BearingFrom(p.X, p.Y, x, y);
        foreach (var target in Targets(g, p.X, p.Y, Radius, false))
        {
            if (!Spot(target.X, target.Y, target.Trap.Power, target.Trap.Rule.Search)) continue;
            target.Trap.Found = true;
            var box = target.Box;
            string source = box != null && p.Bag.Contains(box) ? Loc.T("UI.Traps.DisarmMenu.02") : Where(target.X, target.Y);
            g.Log(Loc.T("Log.Traps.Search.02", source, box?.Label ?? Loc.T("Log.Traps.Search.01"), target.Trap.Name));
            found++;
        }

        // Finish the visibility checks first. A door discovered on this turn
        // cannot reveal a second hidden mechanism behind it in the same sweep.
        List<(int X, int Y)> doors = [];
        for (int y = p.Y - Radius; y <= p.Y + Radius; y++)
            for (int x = p.X - Radius; x <= p.X + Radius; x++)
                if (g.At(x, y, p.Z) is { SecretDoor: true, Terrain: Terrain.Wall or Terrain.Rock } &&
                    Sim.CanSee(g, x, y) && Spot(x, y, TrapDefinitions.DoorDifficulty))
                    doors.Add((x, y));
        foreach (var (x, y) in doors)
        {
            var door = g.At(x, y, p.Z);
            door.SecretDoor = false;
            door.Terrain = Terrain.Door;
            g.Remember(x, y, p.Z, door);
            g.Log(Loc.T("Log.Traps.Search.03", Where(x, y)));
        }
        if (found == 0 && doors.Count == 0) g.Log(Loc.T("Log.Traps.Search.04"));
        Talents.Train(g, p, Talent.探知);
        Stats.Gain(g, p, Stat.器用, 2);
        return true;
    }

    public static bool Disarm(Game g, TrapTarget target)
    {
        var p = g.Player;
        if (!p.Alive || Sim.Immobilized(p) || !At(g, target.X, target.Y).Contains(target)) return false;
        var trap = target.Trap;
        int chance = Chance(g, trap);
        if (target.Box != null) target.Box.Trap = null;
        else g.At(target.X, target.Y, target.Z).Trap = null;
        bool safe = Attempt(g, chance);
        Talents.Train(g, p, Talent.探知);
        Stats.Gain(g, p, Stat.器用, 5);
        if (safe)
        {
            g.Log(Loc.T("Log.Traps.Disarm.01", trap.Name));
            TrapDefinitions.Notify(g, p, trap, false);
        }
        else
        {
            g.Log(Loc.T("Log.Traps.Disarm.02"));
            Sim.FireTrap(g, p, trap, target);
        }
        return true;
    }

    // Opening is distinct from picking up a closed chest. Returning true
    // means the trap spent the action and the contents must stay closed.
    public static bool Open(Game g, Item box)
    {
        if (box.Trap is not { } trap || !Inventory.Accessible(g, box) ||
            !g.Player.Alive || Sim.Immobilized(g.Player)) return false;
        box.Trap = null;
        Sim.FireTrap(g, g.Player, trap);
        return true;
    }

    internal static void Step(Game g, Actor a)
    {
        var tile = g.At(a.X, a.Y, a.Z);
        if (tile.Trap is not { } trap) return;
        tile.Trap = null;
        Sim.FireTrap(g, a, trap);
    }
}

public static partial class Sim
{
    internal static void FireTrap(Game g, Actor a, Trap trap, TrapTarget? target = null)
    {
        var rule = trap.Rule;
        if (Witnessed(g, null, a))
            g.Log($"【{trap.Name}】{Loc.T(rule.Message, Who(g, a))}");
        if (rule.Action == TrapDefinitions.Mechanism.Pit)
            OpenPit(g, a, target);
        else if (rule.Action == TrapDefinitions.Mechanism.EquipmentCurse)
            EquipmentCurse.Apply(g, a);
        else if (rule.Action == TrapDefinitions.Mechanism.SpellBurst && trap.Spell is { } spell)
            DetonateSpell(g, a, spell);
        else if (rule.Action == TrapDefinitions.Mechanism.Acid) Discipline.SpillAcid(g, a, trap.Power);
        else if (rule.Effect is { } effect)
        {
            Flora.Apply(g, a, effect, trap.Power, null, rule.Magic, SharedEffects.Seed(g, trap.Id, a.Id));
            if (effect == Essence.Teleport) g.PositionsChanged = true;
        }
        else if (rule.Action is TrapDefinitions.Mechanism.Cut or TrapDefinitions.Mechanism.Impact || rule.Attack != null)
        {
            int slot = HitLocation(g, a);
            if (rule.Attack is { } attack) ElementHit(g, null, a, slot, trap.Power, attack, trap.Name, rule.Magic);
            else
            {
                bool stone = rule.Action == TrapDefinitions.Mechanism.Impact;
                if (stone) ExposeGear(g, a, Hazard.Impact, trap.Power * 3);
                Harm(g, null, a, slot, trap.Power, trap.Name, "物理", stone ? "打撲" : "切傷");
            }
        }
        TrapDefinitions.Notify(g, a, trap, true);
    }

    static void OpenPit(Game g, Actor trigger, TrapTarget? at)
    {
        int x = at?.X ?? trigger.X, y = at?.Y ?? trigger.Y, z = trigger.Z;
        var floor = g.At(x, y, z);
        var site = g.Site(floor.SiteId);
        bool visible = Witnessed(g, null, trigger);
        // A failed attempt from next door opens the trapdoor, not the floor
        // under the person who tried to disarm it.
        var falling = trigger.Distance(x, y) == 0 ? trigger : g.Occupant(x, y, z);
        var landing = (X: x, Y: y);
        if (falling != null && z > Game.MinZ)
            landing = LandingArea(g, x, y, z - 1, 2).FirstOrDefault(c =>
                (!g.Player.Alive || g.Player.Distance(c.X, c.Y, z - 1) != 0) &&
                g.Occupant(c.X, c.Y, z - 1) == null, (X: -1, Y: -1));
        if (site == null || !WorldGen.CanOpenPit(g, site, x, y, z) || landing.X < 0)
        {
            if (visible) g.Log(Loc.T("Traps.PitJammed"));
            return;
        }
        floor.Terrain = Terrain.Chasm;
        if (visible) g.Log(Loc.T("Traps.PitOpen"));
        foreach (var i in g.Ground)
            if (i.X == x && i.Y == y && i.Z == z) i.Z--;
        for (int i = 0; i < g.Corpses.Count; i++)
            if (g.Corpses[i] is { } body && body.X == x && body.Y == y && body.Z == z)
                g.Corpses[i] = body with { Z = z - 1 };
        FlowChanged(g, x, y, z);
        if (falling == null) return;
        (falling.X, falling.Y, falling.Z) = (landing.X, landing.Y, z - 1);
        g.PositionsChanged = true;
        if (falling == g.Player) WitnessTransition(g, x, y, z);
        if (visible || Witnessed(g, null, falling))
            g.Log(Loc.T("Traps.PitFall", Who(g, falling), Game.LevelName(z - 1)));
        LandFall(g, falling, 1);
    }

    static void DetonateSpell(Game g, Actor trigger, Formula spell)
    {
        int x = trigger.X, y = trigger.Y, z = trigger.Z;
        List<(int X, int Y)> cells = [];
        for (int v = y - 2; v <= y + 2; v++)
        for (int u = x - 2; u <= x + 2; u++)
            if (g.Inside(u, v, z) && !g.At(u, v, z).Opaque && Clear(g, x, y, u, v, z))
                cells.Add((u, v));
        CombatVisuals.Burst(g, z, cells, Ink.Lilac);
        // Capture everyone before displacements or summons can change the
        // set of victims. An unowned trap has no friendly-fire exemption.
        var victims = g.Actors.Append(g.Player).Where(a => a.Alive && a.Distance(x, y, z) <= 2 &&
            cells.Contains((a.X, a.Y))).ToArray();
        using var impact = new ItemGuard.Impact(g);
        foreach (var victim in victims)
            foreach (var dose in spell.Effects)
                Exposure.Apply(g, victim, dose, Encounter.Spell);
        g.PositionsChanged = true;
    }

    internal static void Corrode(Game g, Actor a, int amount) => ExposeGear(g, a, Hazard.Corrosion, amount);
}

internal static partial class Discipline
{
    // Environmental liquid has no attacker. As with thrown potions, it drains
    // through openings, moves with water and affects each new entrant once.
    internal static void SpillAcid(Game g, Actor victim, int power)
    {
        var acid = new Formula("trap-acid", "腐食薬", g.Year, 0, "", "",
            [new(Essence.Pain, power, 100, Delivery.薬液)], "", false, true, 0, 0, 0, Shape.液溜まり, 4);
        var field = new Residue
        {
            X = victim.X,
            Y = victim.Y,
            Z = victim.Z,
            Owner = -1,
            Corrosion = power * 3,
            Formula = acid,
            End = g.Turn + acid.Duration
        };
        g.Fields.Add(field);
        Visit(g, field, victim);
        Sim.DrainPotion(g, field);
    }
}
