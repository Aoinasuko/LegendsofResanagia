namespace Resanagia;

// No generated names are registered globally. Even a one-use scroll leaves
// a record of its school so that fractional practice survives save / reload.
public sealed record SpellSchool(string Basis, int Cost);

public partial class Actor
{
    public Dictionary<string, SpellSchool>? Schools;
}

internal static class Arcana
{
    public static bool Heals(Formula f) => !f.Offensive && f.Effects.Any(d => d.When != Trigger.滞在 && d.Effect == Essence.Heal);

    static string Basis(Formula f) => f.Effects[0].Effect switch
    {
        Essence.Heal or Essence.Food => "治癒",
        Essence.Mana => "魔力吸収",
        Essence.Antidote => "浄化の光",
        Essence.Light => "灯明",
        Essence.Ward => "守護",
        Essence.Poison => "毒",
        Essence.Paralysis => "神経毒の霧",
        Essence.Pain => "目眩の呪文",
        Essence.Fire or Essence.Ignite or Essence.Blast => "火矢",
        Essence.Frost => "氷結",
        Essence.Shock => "電撃",
        Essence.Mutation => "歪みの呪い",
        Essence.Sleep or Essence.Drowsy => "眠れる毒煙",
        _ => "火矢"
    };

    public static SkillDefinition Skill(Formula f) => SkillDefinitions.Spell(Basis(f)).Variation(f.Name);

    public static void Study(Actor actor, Formula f) =>
        (actor.Schools ??= [])[f.Name] = new(Basis(f), f.Cost);

    public static bool Ground(Formula f) => !f.Spell || f.Form is Shape.罠 or Shape.霧;
    public static bool Centered(Formula f) => f.Form == Shape.自己中心 || f.Form == Shape.通常 && !f.Offensive;
    public static bool Aimed(Formula f) => f.Offensive && !Ground(f) && !Centered(f);
    public static string AimHint(Formula f) => !f.Spell ? "地面を選ぶ。味方も巻き込む。" : f.Form switch
    {
        Shape.罠 => "地面に置く。対象が踏むと周囲に発動。",
        Shape.霧 => "視界内の一地点に霧を出す。",
        Shape.自己中心 => f.Offensive ? "周囲の敵に作用。" : "自分と周囲の仲間に作用。",
        Shape.接触 => f.Offensive ? "隣の相手に触れる。" : "自分か隣の仲間に触れる。",
        Shape.発射物 => "射線上で最初の相手に当たる。",
        Shape.光線 => "射程の端か壁まで直進し、生物を貫く。",
        _ => f.Offensive ? "視界内の相手に放つ。" : "自分にかける。"
    };

    public static string Summary(Game g, Formula f, int bonus = 0)
    {
        var parent = g.Formulas.Find(p => p.Id == f.Parent);
        string origin = $"{f.Year} 年    {g.Site(f.SiteId)?.Name ?? "失われた工房"}";
        if (parent != null) origin += $"\n研究のもと    {parent.Name}";
        string aim = AimHint(f);
        if (f.Effects.Any(d => d.Effect == Essence.Blast))
            aim += "\n爆発は隣の仲間や術者も巻き込む。";
        return $"{origin}\n適性    {Basis(f)}系\n\n{Discipline.Describe(f, bonus)}\n{aim}";
    }

    public static string Describe(Item item, Formula f)
    {
        string action = item.Kind == Kind.Book ? "読んで術を習得する。" : "一度だけ使う。MP 消費なし。";
        return $"{action}\n{AimHint(f)}\n原典 {item.Power}    適性 {Basis(f)}系\n\n詠唱時の基礎効果\n{Discipline.Describe(f, item.Power)}";
    }

    public static Actor? Nearest(Game g, Formula f) => !f.Offensive || Centered(f) ? g.Player :
        g.Actors.Where(a => a.Alive && a.Hostile && !a.Companion && a.Distance(g.Player) <= f.Range &&
            Sim.CanSee(g, a)).MinBy(a => a.Distance(g.Player));

    static bool Matches(Game g, Actor caster, Actor a, Formula f) =>
        Discipline.Affects(g, f, caster == g.Player || caster.Companion, caster.Hostile, a);

    // The keyboard preview and the simulation trace the very same path.
    // X and Y denote the actual impact, which can be short of the cursor.
    internal sealed class Aim(int x, int y)
    {
        public int X = x, Y = y;
        public string Error = "";
        public List<Actor> Targets = [];
        public HashSet<(int, int)> Cells = [];
        public Aim Fail(string reason) { Error = reason; return this; }
    }

    public static Aim Trace(Game g, Actor caster, Formula f, int x, int y)
    {
        int z = caster.Z;
        if (Centered(f)) (x, y) = (caster.X, caster.Y);
        var aim = new Aim(x, y);
        if (!g.Inside(x, y, z) || caster.Distance(x, y) > f.Range ||
            f.Form == Shape.接触 && caster.Distance(x, y) > 1)
            return aim.Fail("射程外。");
        if (caster == g.Player ? !Sim.CanSee(g, x, y, z) : !Sim.Clear(g, caster.X, caster.Y, x, y, z))
            return aim.Fail("そこは見えない。");
        var tile = g.At(x, y, z);
        if (tile.Terrain is Terrain.Wall or Terrain.Rock) return aim.Fail("壁や岩に遮られている。");
        if (!f.Spell && !Discipline.CanThrow(g, f, x, y) ||
            f.Form == Shape.罠 && (!tile.Walkable || tile.Aquatic || tile.Terrain is Terrain.Lava or Terrain.Water or Terrain.Oasis))
            return aim.Fail("地面を選んでください。");

        Actor? At(int cx, int cy) => g.Player.Distance(cx, cy, z) == 0 && g.Player.Alive
            ? g.Player : g.Occupant(cx, cy, z);
        if (!Ground(f) && !Centered(f))
        {
            var target = At(x, y);
            if (target == null || Perception.Hidden(caster, target) || target == caster && f.Offensive)
                return aim.Fail("標的を選んでください。");
            if (f.Form is Shape.発射物 or Shape.光線 && target != caster)
            {
                int scale = f.Form == Shape.光線 ? f.Range : 1;
                int tx = caster.X + scale * (x - caster.X), ty = caster.Y + scale * (y - caster.Y);
                foreach (var (cx, cy) in Sim.Line(caster.X, caster.Y, tx, ty))
                {
                    if (caster.Distance(cx, cy) > f.Range || !g.Inside(cx, cy, z) ||
                        g.At(cx, cy, z).Terrain is Terrain.Wall or Terrain.Rock) break;
                    aim.Cells.Add((cx, cy));
                    if (At(cx, cy) is not { } body) continue;
                    aim.Targets.Add(body);
                    if (f.Form != Shape.発射物) continue;
                    (aim.X, aim.Y) = (cx, cy);
                    break;
                }
            }
            else aim.Targets.Add(target);
            if (!f.Offensive && aim.Targets.Any(a => !Matches(g, caster, a, f)))
                return aim.Fail("味方だけに届く位置を選んでください。");
        }

        for (int dx = -f.Radius; dx <= f.Radius; ++dx)
            for (int dy = -f.Radius; dy <= f.Radius; ++dy)
            {
                int cx = aim.X + dx, cy = aim.Y + dy;
                if (g.Inside(cx, cy, z) && Sim.Clear(g, aim.X, aim.Y, cx, cy, z) &&
                    g.At(cx, cy, z).Terrain is not (Terrain.Wall or Terrain.Rock)) aim.Cells.Add((cx, cy));
            }
        if (f.Radius > 0 || Ground(f) || Centered(f))
        {
            foreach (var a in g.Actors.Append(g.Player))
                if (a.Alive && a.Distance(aim.X, aim.Y, z) <= f.Radius && aim.Cells.Contains((a.X, a.Y)) &&
                    !aim.Targets.Contains(a) && Matches(g, caster, a, f)) aim.Targets.Add(a);
        }
        if (!Ground(f) && aim.Targets.Count == 0 && (Aimed(f) || f.Duration == 0)) return aim.Fail("範囲内に対象がいない。");
        return aim;
    }

    public static bool Cast(Game g, Actor caster, Actor? target, Formula f, Item? source = null)
    {
        if (Centered(f) || caster != g.Player && !f.Offensive || target == null && Ground(f)) target = caster;
        if (target == null || !target.Alive || target.Z != caster.Z)
        {
            if (caster == g.Player) g.Log("同じ階に標的がいない。");
            return false;
        }
        return CastAt(g, caster, f, target.X, target.Y, source);
    }

    public static bool CastAt(Game g, Actor caster, Formula f, int x, int y, Item? source = null)
    {
        bool player = caster == g.Player;
        bool Fail(string reason) { if (player) g.Log(reason); return false; }
        if (!caster.Alive || caster.Unconscious || !f.Spell || f.Year > g.Year) return false;
        if (source == null)
        {
            if (!caster.Skills.Contains(f.Name)) return Fail("まだ習得していない。");
            if (!SpellStock.Check(g, caster, f.Name)) return false;
            if (!Mana.CanPay(g, caster, f.Cost)) return Fail($"魔力が足りない。必要 {f.Cost} MP");
        }
        else
        {
            if (!caster.Bag.Contains(source) || source.Kind is not (Kind.Scroll or Kind.Wand) ||
                (!player && !source.Identified) || Markets.Unpaid(source) || source.Formula is not { Spell: true } bound ||
                bound.Id != f.Id || source.Effect != bound.Name || bound.Year > g.Year) return false;
            if (source.Kind == Kind.Wand && source.Charges <= 0)
                return Fail("この魔法杖は空だ。魔力充填か魔術師への依頼で補充しよう。");
            f = bound;
        }
        var aim = Trace(g, caster, f, x, y);
        if (aim.Error != "") return Fail(aim.Error);
        if (!player && f.Offensive && aim.Targets.Any(a => !Matches(g, caster, a, f))) return false;

        if (player && source != null) ItemKnowledge.Learn(g, source);
        Study(caster, f);
        int power = Talents.Power(caster, f.Name, source?.Power ?? caster.SpellRanks.GetValueOrDefault(f.Name, 1));
        bool witnessed = Sim.Witnessed(g, caster, aim.Targets.FirstOrDefault() ?? caster);
        // A blast can kill the user and scatter the items. Charge the source
        // after validation, before rolling accuracy or applying any effect.
        int loss = 0;
        if (source == null) loss = Mana.Reserve(g, caster, f.Name, f.Cost);
        else if (source.Kind == Kind.Wand)
        {
            source.Charges--;
            if (witnessed) g.Log($"{(player ? "あなた" : caster.DisplayName(g))}は{source.Name}を振った。残り {source.Charges} / {source.MaxCharges} 回。");
        }
        else caster.Bag.Remove(source);
        if (Aimed(f))
        {
            if (player) Sim.Provoke(g, aim.Targets[0]);
            else CreatureLore.Engage(g, caster, aim.Targets[0]);
            if (!Talents.AimSpell(g, caster, f.Name, witnessed)) return Mana.Complete(g, loss);
        }
        else Talents.TrainSpell(g, caster, f.Name);

        if (witnessed)
        {
            string action = Ground(f) ? f.Form == Shape.罠 ? "罠を仕掛けた。" : "霧が広がった。" : $"対象 {aim.Targets.Count} 体";
            g.Log($"{(player ? "あなた" : caster.DisplayName(g))}の「{f.Name}」   {action}");
        }
        // Traps and mists let the field handle first contact. Other shapes
        // apply now, with only the dwell condition left for later turns.
        if (!Ground(f))
            foreach (var body in aim.Targets)
            {
                if (!body.Alive) continue;
                if (player && f.Offensive && (!Aimed(f) || body != aim.Targets[0])) Sim.Provoke(g, body);
                if (!player && f.Offensive) CreatureLore.Engage(g, caster, body);
                Discipline.Apply(g, body, f, power, caster);
            }
        if (f.Duration > 0)
        {
            if (f.Form == Shape.光線)
            {
                foreach (var (cx, cy) in aim.Cells) Discipline.Place(g, f, power, caster, cx, cy, caster.Z);
            }
            else Discipline.Place(g, f, power, caster, aim.X, aim.Y, caster.Z);
        }
        return Mana.Complete(g, loss);
    }
}
