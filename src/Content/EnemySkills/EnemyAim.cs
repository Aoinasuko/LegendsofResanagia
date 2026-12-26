namespace Resanagia;

internal static partial class EnemySkills
{
    // The same footprint drives the AI's safety check, animation and impacts.
    private static Arcana.Aim Trace(Game g, Actor a, Actor foe, Technique r)
    {
        var target = r.Self ? a : foe;
        var aim = new Arcana.Aim(target.X, target.Y);
        if (r.Shape == Pattern.Direct)
        {
            aim.Targets.Add(target);
            return aim;
        }
        bool Open(int x, int y) => g.Inside(x, y, a.Z) && !g.At(x, y, a.Z).Opaque;
        if (r.Shape is Pattern.Ray or Pattern.Projectile)
        {
            int scale = r.Shape == Pattern.Ray ? r.Range : 1;
            int tx = a.X + (foe.X - a.X) * scale, ty = a.Y + (foe.Y - a.Y) * scale;
            foreach (var (x, y) in Sim.Line(a.X, a.Y, tx, ty).Take(r.Range))
            {
                if (!Open(x, y)) break;
                aim.Path.Add((x, y));
                if (r.Shape == Pattern.Ray) aim.Cells.Add((x, y));
                else if (g.Player.Distance(x, y, a.Z) == 0 || g.Occupant(x, y, a.Z) != null)
                {
                    (aim.X, aim.Y) = (x, y);
                    break;
                }
            }
        }
        if (r.Shape != Pattern.Ray)
        {
            bool cone = r.Shape == Pattern.Cone;
            int cx = cone ? a.X : aim.X, cy = cone ? a.Y : aim.Y;
            int dx = foe.X - a.X, dy = foe.Y - a.Y, extent = cone ? r.Range : r.Radius;
            for (int y = -extent; y <= extent; y++)
            for (int x = -extent; x <= extent; x++)
            {
                if (cone)
                {
                    int dot = x * dx + y * dy;
                    if (dot <= 0 || r.Range * Math.Abs(x * dy - y * dx) > r.Radius * dot) continue;
                }
                if (Open(cx + x, cy + y) && Sim.Clear(g, cx, cy, cx + x, cy + y, a.Z))
                    aim.Cells.Add((cx + x, cy + y));
            }
        }
        foreach (var victim in g.Actors.Append(g.Player))
            if (victim.Alive && victim.Z == a.Z && (!r.Self || victim != a) && aim.Cells.Contains((victim.X, victim.Y)))
                aim.Targets.Add(victim);
        return aim;
    }

    internal static bool Unsafe(Game g, Actor a, Actor foe, IEnumerable<Actor> targets)
    {
        if (a.Wits < Intellect.人間並み && !a.Companion) return false;
        return targets.Any(t => t != foe && (t == a || (t == g.Player ? a.Companion : t.Hostile == a.Hostile)));
    }
}
