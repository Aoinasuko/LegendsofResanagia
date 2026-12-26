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
            g.Log(Loc.T("Log.SimWater.ToggleBoat.01"));
            return false;
        }
        bool wet = g.At(p.X, p.Y).Aquatic;
        p.Boat = !p.Boat;
        WaterContact(g, p, g.At(p.X, p.Y));
        g.Log(p.Boat
            ? (wet ? Loc.T("Log.SimWater.ToggleBoat.02") : Loc.T("Log.SimWater.ToggleBoat.03"))
            : (wet ? Loc.T("Log.SimWater.ToggleBoat.04") : Loc.T("Log.SimWater.ToggleBoat.05")));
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
            g.Log(Loc.T("Log.SimWater.EnterWater.01", -a.Z));
    }

    static bool Swim(Game g, int dz, Tile here)
    {
        Actor p = g.Player;
        int z = p.Z + dz;
        if (z > 0) { g.Log(Loc.T("Log.SimWater.Swim.01")); return false; }
        if (p.Z == 0 && p.Boat) { g.Log(Loc.T("Log.SimWater.Swim.02")); return false; }
        var next = g.At(p.X, p.Y, z);
        if (dz > 0 && next.BridgeMaterial != null)
        {
            g.Log(Loc.T("Log.SimWater.Swim.03"));
            return false;
        }
        bool exit = here.Flood != null && dz > 0 && next.Walkable &&
            (here.Up && next.Down || next.Terrain is Terrain.Water or Terrain.Oasis);
        var upper = dz > 0 ? next : here;
        if (!next.Aquatic && !exit || upper.Flood != null && !Drain(upper))
        {
            g.Log(dz < 0 ? Loc.T("Log.SimWater.Swim.04") : Loc.T("Log.SimWater.Swim.05"));
            return false;
        }
        if (g.Occupant(p.X, p.Y, z) != null)
        {
            g.Log(Loc.T("Log.SimWater.Swim.06"));
            return false;
        }
        if (p.Z == 0) p.Air = Talents.Breath(p);
        Talents.Train(g, p, Talent.水泳);
        Stats.Gain(g, p, Stat.耐久, 3);
        p.Z = z;
        if (!next.Aquatic)
        {
            p.Air = Talents.Breath(p);
            g.Log(next.Down ? Loc.T("Log.SimWater.Swim.07") : Loc.T("Log.SimWater.Swim.08"));
        }
        else if (z == 0)
        {
            p.Air = Talents.Breath(p);
            g.Log(Loc.T("Log.SimWater.Swim.09"));
        }
        else if (dz < 0 && !g.At(p.X, p.Y, z - 1).Aquatic)
            g.Log(Loc.T("Log.SimWater.Swim.10", -z));
        else g.Log(Loc.T("Log.SimWater.Swim.13", -z, (dz < 0 ? Loc.T("Log.SimWater.Swim.11") : Loc.T("Log.SimWater.Swim.12"))));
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
        if (a.Air > 0 && --a.Air == 0 && Ally(a)) Afflicted(g, a, "Drowning");
        if (a.Air == 0)
            Harm(g, Originator(g, here.Flood?.Owner), a, 1, 5, "溺水", impact: false);
        else if (a == g.Player && (a.Air <= 3 || a.Air == -a.Z))
            g.Log(here.Flood != null ? Loc.T("Log.SimWater.Breathe.01") :
                Loc.T("Log.SimWater.Breathe.02", -a.Z), LogTone.Danger);
    }
}
