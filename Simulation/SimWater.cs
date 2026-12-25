namespace Resanagia;

public partial class Actor
{
    public int Air = Sim.MaxAir;
    public bool Boat;
}

public static partial class Sim
{
    public const int MaxAir = 10;

    // The folded raft travels with the expedition. Readying it before a crossing
    // lets the group land, cross a sandbar and launch again without losing it.
    public static bool ToggleBoat(Game g)
    {
        Actor p = g.Player;
        if (!p.Alive || p.Unconscious) return false;
        if (p.Z != 0)
        {
            g.Log("筏は地表か水面で用意しよう。");
            return false;
        }
        bool wet = g.At(p.X, p.Y).Aquatic;
        p.Boat = !p.Boat;
        g.Log(p.Boat
            ? (wet ? "筏に乗り込んだ。岸に着くと自動で降りられる。" : "筏を用意した。川や海に踏み出すと乗り込める。")
            : (wet ? "筏を畳んだ。水面を移動すると沈む危険がある。" : "筏を畳んだ。"));
        return true;
    }

    public static bool CanFloat(Actor a) => a.Boat || a.Marine || CanFly(a);

    // Natural shores have solid rock underneath. A flooded passage can
    // be entered or escaped through an open side.
    internal static bool WaterPassage(Tile here, Tile next) => here.Aquatic == next.Aquatic ||
        here.Flood != null || next.Flood != null;

    // Only a step onto a surface water tile causes the initial plunge.
    // A swimmer can always work back up one level at a time without being
    // dragged down again by the act of surfacing.
    static void EnterWater(Game g, Actor a)
    {
        if (!a.Alive || a.Z != 0 || CanFloat(a) || a.Companion && g.Player.Boat) return;
        if (a == g.Player) a.Air = Talents.Breath(a);
        var here = g.At(a.X, a.Y);
        int depth = here.Flood != null ? 3 : here.Depth;
        if (depth <= 0) return;
        int limit = Math.Min(depth, 3);
        for (int z = -1; z >= -limit; z--)
        {
            if (!g.At(a.X, a.Y, z).Aquatic || g.Occupant(a.X, a.Y, z) != null ||
                (a != g.Player && g.Player.Distance(a.X, a.Y, z) == 0)) break;
            a.Z = z;
        }
        if (a == g.Player && a.Z < 0)
            g.Log($"足を取られて水面下{-a.Z}層まで沈んだ！ [PgUp] で浮上し、[Y] で筏に乗ろう。");
    }

    static bool Swim(Game g, int dz, Tile here)
    {
        Actor p = g.Player;
        int z = p.Z + dz;
        if (z > 0) { g.Log("ここは水面だ。"); return false; }
        if (p.Z == 0 && p.Boat) { g.Log("潜るには [Y] で筏を畳もう。"); return false; }
        var next = g.At(p.X, p.Y, z);
        if (dz > 0 && next.BridgeMaterial != null)
        {
            g.Log("頭上は橋だ。横に泳いでから浮上しよう。");
            return false;
        }
        bool exit = here.Flood != null && dz > 0 && next.Walkable &&
            (here.Up && next.Down || next.Terrain is Terrain.Water or Terrain.Oasis);
        var upper = dz > 0 ? next : here;
        if (!next.Aquatic && !exit || upper.Flood != null && !Drain(upper))
        {
            g.Log(dz < 0 ? "すぐ下は水底だ。" : "頭上に天井がある。横へ泳いで出口を探そう。");
            return false;
        }
        if (g.Occupant(p.X, p.Y, z) != null)
        {
            g.Log("生き物が行く手を塞いでいる。横へ泳いでみよう。");
            return false;
        }
        if (p.Z == 0) p.Air = Talents.Breath(p);
        Talents.Train(g, p, Talent.水泳);
        Stats.Gain(g, p, Stat.耐久, 3);
        p.Z = z;
        if (!next.Aquatic)
        {
            p.Air = Talents.Breath(p);
            g.Log(next.Down ? "階段を伝って水から上がった。" : "浅瀬に浮かび上がった。");
        }
        else if (z == 0)
        {
            p.Air = Talents.Breath(p);
            g.Log("水面に顔を出し、大きく息を吸った。[Y] 筏に乗る");
        }
        else if (dz < 0 && !g.At(p.X, p.Y, z - 1).Aquatic)
            g.Log($"水面下{-z}層の水底に着いた。[PgUp] 浮上");
        else g.Log($"水面下{-z}層まで{(dz < 0 ? "潜った" : "浮かんだ")}。");
        Arrive(g, p);
        if (p.Alive) EnterTile(g);
        return true;
    }

    static void Breathe(Game g, Actor a, Tile here)
    {
        if (!a.Alive) return;
        if (a.Z >= 0 || a.Marine || a.Passives.Contains("Drownproof") || !here.Aquatic)
        {
            a.Air = a == g.Player ? Talents.Breath(a) : MaxAir;
            return;
        }
        if (a == g.Player) a.Air = Math.Min(a.Air, Talents.Breath(a));
        if (a.Air > 0) a.Air--;
        if (a.Air == 0)
            Harm(g, Originator(g, here.Flood?.Owner), a, 1, 5, "溺水", impact: false);
        else if (a == g.Player && (a.Air <= 3 || a.Air == -a.Z))
            g.Log(here.Flood != null ? $"息が苦しい！ 残り {a.Air}。浮上するか横に泳いで水から出よう。" :
                $"息が苦しい！ 残り {a.Air}。水面まで{-a.Z}層。[PgUp] 浮上");
    }
}
