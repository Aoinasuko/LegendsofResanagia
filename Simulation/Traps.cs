using System.Text.Json.Serialization;

namespace Resanagia;

public enum TrapKind { Arrow, Stone, Acid, PoisonDart, Firebolt, Frostbolt, Lightning, Drain }

public sealed class Trap
{
    public TrapKind Kind;
    public int Power = 7;
    public bool Found;

    (string Name, string Effect) Type => Kind switch
    {
        TrapKind.Arrow => ("仕掛け矢", "矢が飛び出す。深い切傷は出血する。"),
        TrapKind.Stone => ("投石の罠", "石が飛んで打撲を負う。衝撃でもろい装備が傷む。"),
        TrapKind.Acid => ("腐食薬の罠", "小瓶が割れて腐食液が残る。触れると装備が腐食し、激痛でめまいを起こす。"),
        TrapKind.PoisonDart => ("麻痺毒の吹き矢", "神経毒を塗った矢が飛び出す。しばらく動けなくなる。"),
        TrapKind.Firebolt => ("火炎の魔法弾", "炎が燃え移ることがあり、着弾点から黒煙が広がる。"),
        TrapKind.Frostbolt => ("氷結の魔法弾", "凍傷を負う恐れがある。水に弱い持ち物にも注意。"),
        TrapKind.Lightning => ("雷光の魔法弾", "水や導電性の装備を伝わる。宝石が壊れることがある。"),
        TrapKind.Drain => ("魔力吸収の魔法弾", "HPとともにMPを奪う。"),
        _ => throw new ArgumentOutOfRangeException(nameof(Kind))
    };

    public string Name => Type.Name;
    public string Description => $"威力 {Power}\n{Type.Effect}";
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
    public const int Radius = 2;

    static int Skill(Actor p) => Talents.Level(p, Talent.探知) - 1 + 2 * Stats.Delta(p, Stat.器用);

    public static int Chance(Game g, Trap trap) => Math.Clamp(70 + Skill(g.Player) - 2 * trap.Power, 5, 100);

    static bool Attempt(Game g, int chance) => chance >= 100 || g.Roll(100) < Math.Max(5, chance);

    static IEnumerable<TrapTarget> Targets(Game g, int radius, bool found)
    {
        var p = g.Player;
        for (int y = p.Y - radius; y <= p.Y + radius; y++)
            for (int x = p.X - radius; x <= p.X + radius; x++)
                if (g.At(x, y, p.Z).Trap is { } trap && trap.Found == found && Sim.CanSee(g, x, y))
                    yield return new(x, y, p.Z, null, trap);
        foreach (var box in g.Ground)
            if (box.Trap is { } trap && trap.Found == found && box.Kind == Kind.Container && !Markets.Unpaid(box) &&
                p.Distance(box.X, box.Y, box.Z) <= radius && Sim.CanSee(g, box.X, box.Y))
                yield return new(box.X, box.Y, box.Z, box, trap);
        foreach (var box in p.Bag)
            if (box.Trap is { } trap && trap.Found == found && box.Kind == Kind.Container && !Markets.Unpaid(box))
                yield return new(p.X, p.Y, p.Z, box, trap);
    }

    public static IEnumerable<TrapTarget> Nearby(Game g) => Targets(g, 1, true);

    public static bool Search(Game g)
    {
        var p = g.Player;
        if (!p.Alive || Sim.Immobilized(p)) return false;
        int skill = Skill(p), found = 0;
        bool Spot(int x, int y, int power) =>
            Attempt(g, 64 + skill - 2 * power - 6 * p.Distance(x, y));
        string Where(int x, int y) => p.Distance(x, y) == 0 ? "足元" : Game.BearingFrom(p.X, p.Y, x, y);
        foreach (var target in Targets(g, Radius, false))
        {
            if (!Spot(target.X, target.Y, target.Trap.Power)) continue;
            target.Trap.Found = true;
            var box = target.Box;
            string source = box != null && p.Bag.Contains(box) ? "手持ち" : Where(target.X, target.Y);
            g.Log($"【探知】{source}の{box?.Label ?? "床"}に{target.Trap.Name}を発見。近くで [c] 解除。");
            found++;
        }

        // Finish the visibility checks first. A door discovered on this turn
        // cannot reveal a second hidden mechanism behind it in the same sweep.
        List<(int X, int Y)> doors = [];
        for (int y = p.Y - Radius; y <= p.Y + Radius; y++)
            for (int x = p.X - Radius; x <= p.X + Radius; x++)
                if (g.At(x, y, p.Z) is { SecretDoor: true, Terrain: Terrain.Wall or Terrain.Rock } &&
                    Sim.CanSee(g, x, y) && Spot(x, y, 7))
                    doors.Add((x, y));
        foreach (var (x, y) in doors)
        {
            var door = g.At(x, y, p.Z);
            door.SecretDoor = false;
            door.Terrain = Terrain.Door;
            g.Remember(x, y, p.Z, door);
            g.Log($"【探知】{Where(x, y)}に隠し扉を発見。通り抜けられる。");
        }
        if (found == 0 && doors.Count == 0) g.Log("辺りを探ったが、新しい仕掛けは見つからなかった。");
        Talents.Train(g, p, Talent.探知);
        Stats.Gain(g, p, Stat.器用, 2);
        return true;
    }

    public static bool Disarm(Game g, TrapTarget target)
    {
        var p = g.Player;
        if (!p.Alive || Sim.Immobilized(p) || !Nearby(g).Contains(target)) return false;
        var trap = target.Trap;
        int chance = Chance(g, trap);
        if (target.Box != null) target.Box.Trap = null;
        else g.At(target.X, target.Y, target.Z).Trap = null;
        bool safe = Attempt(g, chance);
        Talents.Train(g, p, Talent.探知);
        Stats.Gain(g, p, Stat.器用, 5);
        if (safe) g.Log($"{trap.Name}を解除した。");
        else
        {
            g.Log($"解除失敗！ 成功率 {chance}%");
            Sim.FireTrap(g, p, trap);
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
    internal static void FireTrap(Game g, Actor a, Trap trap)
    {
        if (Witnessed(g, null, a))
        {
            string shot = trap.Kind switch
            {
                TrapKind.Acid => $"{Who(g, a)}の足元で小瓶が割れ、腐食液が広がった！",
                TrapKind.Stone => $"{Who(g, a)}に石が飛んできた！",
                TrapKind.Arrow or TrapKind.PoisonDart => $"{Who(g, a)}に矢が飛んできた！",
                _ => $"{Who(g, a)}に魔法弾が飛んできた！"
            };
            g.Log($"【{trap.Name}】{shot}");
        }
        if (trap.Kind == TrapKind.Acid)
        {
            Discipline.SpillAcid(g, a, trap.Power);
            return;
        }
        int slot = HitLocation(g, a);
        switch (trap.Kind)
        {
            case TrapKind.Arrow:
                Harm(g, null, a, slot, trap.Power, trap.Name, "物理", "切傷");
                break;
            case TrapKind.Stone:
                ExposeGear(g, a, Hazard.Impact, trap.Power * 3);
                Harm(g, null, a, slot, trap.Power, trap.Name, "物理", "打撲");
                break;
            default:
                string attack = trap.Kind switch
                {
                    TrapKind.PoisonDart => "麻痺毒の矢",
                    TrapKind.Firebolt => "火炎",
                    TrapKind.Frostbolt => "氷結",
                    TrapKind.Lightning => "雷光",
                    TrapKind.Drain => "魔力吸収",
                    _ => throw new ArgumentOutOfRangeException(nameof(trap))
                };
                ElementHit(g, null, a, slot, trap.Power, attack, trap.Name, trap.Kind != TrapKind.PoisonDart);
                break;
        }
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
