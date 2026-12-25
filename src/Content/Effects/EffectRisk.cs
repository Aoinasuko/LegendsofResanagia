namespace Resanagia;

// Estimate possible side effects on the current positions. Never roll hit,
// resistance or trigger chances, or reveal the identity of unseen actors.
internal class EffectRisk(Game world)
{
    protected readonly Game game = world;
    protected readonly HashSet<Actor> exposed = [];
    protected readonly HashSet<string> causes = [];

    internal bool Threatens(Actor caster, Actor intended) => exposed.Contains(caster) || caster.Wits == Intellect.高い &&
        exposed.Any(a => a != intended && (a == game.Player ? caster.Companion : a.Hostile == caster.Hostile));

    // A wand or scroll can be used before its owner knows the school. Inspect
    // the formula directly rather than registering a skill just for a preview.
    internal static int Bonus(Actor caster, Formula formula, Item? source)
    {
        if (!formula.Spell) return source == null ? 0 : Discipline.Bonus(source);
        int rank = source?.EffectivePower ?? caster.SpellRanks.GetValueOrDefault(formula.Name, 1);
        return Math.Max(1, rank + Talents.SpellBonus(caster, Arcana.Skill(formula)));
    }

    public void Direct(Actor target) => exposed.Add(target);

    public void Element(Actor target, string effect, int power = 1, int itemId = 0)
    {
        if (SharedEffects.Skill(effect, out var shared))
        {
            Shared(target, shared, power, SharedEffects.Seed(game, effect, itemId));
            return;
        }
        if (!ElementData.Attacks.TryGetValue(effect, out var attack)) return;
        if (attack.Cloud != "" && attack.Inhale.Length != 0)
        {
            causes.Add(attack.Cloud);
            foreach (var a in game.Actors.Prepend(game.Player))
                if (a.Alive && a.Distance(target) <= attack.Radius &&
                    Sim.Clear(game, target.X, target.Y, a.X, a.Y, target.Z)) exposed.Add(a);
        }
        if (attack.Touch.Any(rule => rule.Op == EffectOp.Conduct))
            foreach (var (a, _) in Sim.Conducted(game, target))
            {
                causes.Add("通電");
                exposed.Add(a);
            }
    }

    internal void Shared(Actor target, Essence effect, int power, int seed)
    {
        if (!Discipline.Harmful(effect)) return;
        exposed.Add(target);
        if (effect is Essence.Fire or Essence.Frost or Essence.Shock)
            Element(target, Flora.Label(effect));
        if (effect == Essence.Conduct)
            foreach (var (a, _) in Sim.Conducted(game, target)) { causes.Add("通電"); exposed.Add(a); }
        if (effect == Essence.Chain)
        {
            HashSet<Actor> struck = [];
            Actor? next = target;
            for (int i = 0; i < 4 && next != null; i++)
            {
                var t = next;
                struck.Add(t);
                exposed.Add(t);
                Element(t, "電撃");
                next = game.Actors.Append(game.Player).Where(b => b.Alive && !struck.Contains(b) &&
                    b.Distance(t) <= 3 && Sim.Clear(game, t.X, t.Y, b.X, b.Y, t.Z)).MinBy(b => b.Distance(t));
            }
            causes.Add(Flora.Label(effect));
            return;
        }
        int radius = effect switch
        {
            Essence.Blast or Essence.Spill or Essence.Briar or Essence.Steam or Essence.Thunder or Essence.Aftershock => 1,
            Essence.EraseSpecies => 3,
            Essence.Nova or Essence.Rime or Essence.Miasma or Essence.Vortex or Essence.Scatter or Essence.Cinder =>
                Math.Clamp(1 + power / 5, 1, 4),
            _ => 0
        };
        if (radius == 0) return;
        causes.Add(effect == Essence.Blast ? "爆発（隣接マスも対象）" : Flora.Label(effect));
        string? race = effect == Essence.EraseSpecies && seed != 0 ? BodyEffects.Species(seed) : null;
        foreach (var a in game.Actors.Prepend(game.Player))
        {
            if (!a.Alive || a.Distance(target) > radius || race != null && a.Species != race) continue;
            exposed.Add(a);
            if (effect == Essence.Nova) Element(a, "電撃");
        }
    }

    public void Dose(Actor target, Formula formula, Encounter via, int bonus = 0)
    {
        foreach (var d in formula.Effects)
        {
            if (!Discipline.Harmful(d.Effect)) continue;
            if (via == Encounter.Swallow && !Exposure.Enters(game, target, d, via)) continue;
            if (via == Encounter.Arrow && d.When is Trigger.滞在 or Trigger.吸入) continue;
            Shared(target, d.Effect, Math.Clamp(d.Power + bonus, 1, 35), d.Seed);
        }
    }
}
