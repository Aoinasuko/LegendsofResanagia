using static Resanagia.Ink;

namespace Resanagia;

internal sealed partial class Adventure
{
    sealed record SpellAim(Formula Formula, Item? Item, Action Cancel);
    SpellAim aiming = null!;
    Arcana.Aim trace = null!;

    void AimPotion(Item vial, int index) => AimSpell(vial.Formula!, vial, () => ItemMenu(vial, index));

    void AimSpell(Formula f, Item? item, Action cancel)
    {
        aiming = new(f, item, cancel);
        page = Page.Aim;
        var first = Arcana.Nearest(g, f) ?? P;
        (lookX, lookY) = (first.X, first.Y);
        trace = Arcana.Trace(g, P, f, lookX, lookY);
    }

    void AimKey(Keys k, bool shift)
    {
        var (f, item, cancel) = aiming;
        if (k == Keys.Escape) { cancel(); return; }
        if (k is Keys.Enter or Keys.Space)
        {
            if (trace.Error.Length != 0) return;
            bool concealed = item == null && SpellKnowledge.Unknown(P, f.Name);
            void Back() => page = Page.Aim;
            void Perform() => Act(() => f.Spell ? Arcana.CastAt(g, P, f, lookX, lookY, item)
                : Discipline.Throw(g, item!, lookX, lookY));
            void Prepare()
            {
                if (!concealed && f.Spell && Arcana.Heals(f) && f.Form != Shape.罠 && trace.Targets.Contains(P))
                    Healing(Perform, Back);
                else Perform();
            }
            var risk = new AttackRisk(g);
            int bonus = EffectRisk.Bonus(P, f, item);
            foreach (var target in trace.Targets)
            {
                if (f.Offensive) risk.Direct(target);
                risk.Dose(target, f, Arcana.Ground(f) ? Encounter.Drift : Encounter.Spell, bonus);
            }
            string title = concealed ? SpellKnowledge.Label(P, f.Name) + "を唱える" : f.Name + (f.Spell ? "を放つ" : "を投げる");
            risk.Resolve(this, title, Prepare, Back, !f.Spell && f.Effects.Any(d => Discipline.Harmful(d.Effect)), concealed);
            return;
        }

        if (Arcana.Centered(f)) return;
        if (k == Keys.Tab)
        {
            var choices = Visible(f.Range).Where(a => f.Offensive || a.Companion || !f.Spell)
                .OrderByDescending(a => a.Hostile == f.Offensive).Append(P).ToList();
            int current = choices.FindIndex(a => a.X == lookX && a.Y == lookY);
            var next = choices[Cycle(current + (shift ? -1 : 1), choices.Count)];
            (lookX, lookY) = (next.X, next.Y);
        }
        else if (k == Keys.Home) (lookX, lookY) = (P.X, P.Y);
        else
        {
            var (dx, dy) = Direction(k);
            lookX = ClampX(Math.Clamp(lookX + dx * (shift ? 5 : 1), P.X - f.Range, P.X + f.Range));
            lookY = ClampY(Math.Clamp(lookY + dy * (shift ? 5 : 1), P.Y - f.Range, P.Y + f.Range));
        }
        trace = Arcana.Trace(g, P, f, lookX, lookY);
    }

    void DrawAim(Grid c)
    {
        var (f, item, _) = aiming;
        bool concealed = item == null && SpellKnowledge.Unknown(P, f.Name);
        string mode = !f.Spell ? "投擲" : item?.Kind == Kind.Wand ? $"魔法杖  {item.Charges}/{item.MaxCharges}" :
            item != null ? "巻物" : $"詠唱  {CastPrice(f.Cost)}";
        string action = concealed ? "詠唱" : !f.Spell ? "投げる" : f.Form == Shape.罠 ? "設置" : "発動";
        int color = trace.Error.Length != 0 ? Coral : Aqua;
        c.Print(103, 20, Grid.Cut(concealed ? mode : $"{mode}   /   {f.Form}", 30), Gold);
        c.Print(103, 21, Grid.Cut(concealed ? SpellKnowledge.Label(P, f.Name) : f.Name, 30), White);
        if (item == null && f.Spell) c.Print(103, 22, "ストック  " + StockLabel(f.Name), Sky);
        c.Print(103, 23, $"距離 {P.Distance(lookX, lookY)} / {f.Range}    半径 {f.Radius}", Paper);
        string hint = !concealed ? Arcana.AimHint(f) : Arcana.Centered(f) ? "自分の位置で唱える。" :
            Arcana.Ground(f) ? "地点を選ぶ。" : "対象を選ぶ。";
        c.Paragraph(103, 24, 30, hint, Dim, 2);
        if (trace.Error.Length != 0) c.Paragraph(103, 27, 30, trace.Error, Coral, 3);
        else
        {
            var seen = trace.Targets.Where(a => Sim.CanSee(g, a)).ToArray();
            c.Print(103, 27, $"範囲内の対象    {seen.Length} 体", Aqua);
            int y = 28;
            foreach (var a in seen.Take(5))
            {
                string who = a == P ? "あなた" : (a.Companion ? "仲間  " : "") + a.Name;
                c.Print(103, y++, Grid.Cut(who, 30), a.Hostile ? Coral : Paper);
            }
        }
        string move = Arcana.Centered(f) ? "" : "[方向] 照準    [Tab] 標的切替    [Home] 足元    ";
        c.Print(3, 41, $"{move}[Enter] {action}    [Esc] 取り消し", color);
        if (concealed)
        {
            c.Print(3, 35, "初めて唱えるまで、魔法の名前と効果は分からない。", Gold);
            c.Print(3, 42, "範囲内にいる相手を確かめてから唱えよう。", Paper);
            return;
        }
        int line = 35;
        int rank = item?.Power ?? P.SpellRanks.GetValueOrDefault(f.Name, 1);
        int power = f.Spell ? Math.Max(1, rank + Talents.SpellBonus(P, Arcana.Skill(f))) : Discipline.Bonus(item!);
        foreach (var dose in f.Effects.Take(5))
            c.Print(3, line++, Grid.Cut(Exposure.Description(dose, power), 128), Discipline.Harmful(dose.Effect) ? Coral : Moss);
        string chance = Arcana.Aimed(f) ? $"命中率 {Talents.SpellChance(P, Arcana.Skill(f))}%    " : "";
        string linger = f.Duration > 0 ? $"持続 {f.Duration} ターン    " : "";
        c.Print(3, 42, chance + linger + "着弾点と効果範囲を色で表示。", Paper);
        if (f.Effects.Any(d => d.Effect == Essence.Blast))
            c.Print(3, 43, "爆発は着弾した相手の隣にも届き、味方を巻き込む。", Coral);
        else if (f.Effects.Any(d => d.When == Trigger.滞在))
            c.Print(3, 43, "滞在効果は範囲内で 2 ターン過ごすと発動。", Gold);
    }
}
