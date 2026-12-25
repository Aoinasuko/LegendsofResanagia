namespace Resanagia;

public partial class Item
{
    // Shop copies, crafted volumes and historical editions acquire their final
    // rank at different stages. Derive the limit from the finished volume.
    public int ReadCount;
    public int MaxReads => Kind == Kind.Book && WonderId.Length == 0 && Effect != "白紙" ? Reading.Limit(this) : 0;
    public int ReadsLeft => Math.Max(0, MaxReads - ReadCount);
}

internal static class Reading
{
    static bool Strong(Item book) => book.Power >= 6 || book.Rarity >= Rarity.Epic || book.Formula?.Cost >= 8;

    internal static int Limit(Item book)
    {
        uint binding = unchecked((uint)(book.Id * 1664525 + book.Year * 1013904223));
        binding ^= binding >> 16;
        return Strong(book) ? 1 + (int)(binding % 2) : 3 + (int)(binding % 3);
    }

    static int Difficulty(Item book) => (Strong(book) ? 6 : 3) + Math.Clamp(book.Power, 1, 16) +
        Math.Clamp((book.Formula?.Cost ?? 4) - 5, 0, 10) / 2;

    public static int Chance(Actor actor, Item book)
    {
        int understanding = (2 * Stats.Value(actor, Stat.知力) + Stats.Value(actor, Stat.魔力)) / 3 +
            (Talents.Level(actor, Talent.読書) - 1) / 2;
        return Math.Clamp(100 - 8 * (Difficulty(book) - understanding), 5, 100);
    }

    public static (int Min, int Max) StockRange(Actor actor, Item book)
    {
        int focus = Stats.Value(actor, Stat.知力) + (Talents.Level(actor, Talent.読書) - 1) / 3;
        int min = Math.Clamp(8 + focus - Difficulty(book), 5, 25);
        return (min, Math.Min(30, min + 4 + focus / 6));
    }

    public static bool Read(Game g, Item book)
    {
        var p = g.Player;
        if (book.ReadsLeft == 0 || book.Effect.Length == 0) return false;
        if (book.Formula is { } formula && (!formula.Spell || Discipline.Spell(g, book.Effect)?.Id != formula.Id))
        {
            g.Log(Loc.T("Log.Reading.Read.01"));
            return false;
        }

        var range = StockRange(p, book);
        int chance = Chance(p, book);
        bool success = chance == 100 || g.Roll(100) < chance;
        // Pay first. A surge may damage the book or kill its reader.
        book.ReadCount++;
        bool last = book.ReadsLeft == 0;
        if (last) p.Bag.Remove(book);
        Talents.Train(g, p, Talent.読書);
        if (success) Learn(g, book, range);
        else
        {
            int roll = g.Roll(100);
            if (roll < 50) g.Log(Loc.T("Log.Reading.Read.02"));
            else if (roll < 80)
            {
                p.Confusion = Math.Max(p.Confusion, g.Roll(6, 11));
                g.Log(Loc.T("Log.Reading.Read.03"));
            }
            else Surge(g, book);
        }
        if (last) g.Log(Loc.T("Log.Reading.Read.04"));
        return true;
    }

    static void Learn(Game g, Item book, (int Min, int Max) range)
    {
        var p = g.Player;
        string spell = book.Effect;
        if (book.Formula is { } formula) Arcana.Study(p, formula);
        p.SpellRanks[spell] = Math.Max(book.Power, p.SpellRanks.GetValueOrDefault(spell));
        Stats.Gain(g, p, Stat.知力, 12);
        if (!p.Skills.Contains(spell))
        {
            var plans = Discipline.Plans(g).Where(r => r.Spell == spell && !Smithing.Knows(p, r))
                .Select(r => r.Binding ? "製本" : r.Name).Distinct().ToArray();
            p.Skills.Add(spell);
            p.SpellStocks[spell] = 0;
            if (!book.Identified) p.UntriedSpells.Add(spell, ++p.LastUntriedSpell);
            else if (plans.Length > 0) g.Log(Loc.T("Log.Reading.Learn.01", string.Join("・", plans)));
        }
        // A pre-existing innate spell has no counter and remains unrestricted.
        string note = "";
        if (p.SpellStocks.TryGetValue(spell, out int previous))
        {
            var rng = new Random(unchecked(g.Seed * 997 + book.Id * 337 + book.ReadCount));
            int gain = rng.Next(range.Min, range.Max + 1);
            p.SpellStocks[spell] = previous + gain;
            note = $" ストック +{gain}（計 {previous + gain} 回）";
        }
        g.Log(SpellKnowledge.Unknown(p, spell)
            ? Loc.T("Log.Reading.Learn.02", SpellKnowledge.Label(p, spell), note)
            : Loc.T("Log.Reading.Learn.03", spell, p.SpellRanks[spell], note));
    }

    // A book discharges its own magic. It never invokes the player's learned
    // version, which would spend MP and stock, train it and reveal its name.
    static void Surge(Game g, Item book)
    {
        var p = g.Player;
        int bursts = g.Roll(2, 5);
        g.Log(Loc.T("Log.Reading.Surge.01", bursts));
        // Snapshot the text before the first discharge. Later pages can be
        // blanked by the initial hit, and a visible field must not reveal a
        // still-untried spell through its name in a trap or mist message.
        var formula = book.Formula;
        if (formula != null && (!book.Identified || SpellKnowledge.Unknown(p, formula.Name)))
            formula = formula with { Name = "魔法書の暴走" };
        string spell = book.Effect;
        int power = book.Power;
        var bodies = g.Actors.Where(a => a.Alive && a.Distance(p) <= 3 &&
            Sim.Clear(g, p.X, p.Y, a.X, a.Y, p.Z)).Append(p).ToList();
        int start = g.Roll(bodies.Count);
        for (int i = 0; i < bursts && p.Alive; i++)
        {
            var target = bodies[(start + i) % bodies.Count];
            if (!target.Alive) target = p;
            if (formula is { } f)
            {
                if (Arcana.Ground(f))
                {
                    // Scatter traps and mists instead of replacing one at the reader's feet.
                    var (x, y) = Ground(g, p);
                    Discipline.Place(g, f, power, p, x, y, p.Z);
                    continue;
                }
                int cx = target.X, cy = target.Y;
                var hit = f.Radius == 0 ? [target] : g.Actors.Append(p).Where(a => a.Alive &&
                    a.Distance(cx, cy, p.Z) <= f.Radius && Sim.Clear(g, cx, cy, a.X, a.Y, p.Z)).ToArray();
                foreach (var body in hit)
                {
                    if (!body.Alive) continue;
                    if (body != p && f.Offensive) Sim.Provoke(g, body);
                    Discipline.Apply(g, body, f, power, p);
                }
                if (f.Duration > 0) Discipline.Place(g, f, power, p, cx, cy, p.Z);
            }
            else Discharge(g, book, spell, power, target);
        }
    }

    static (int X, int Y) Ground(Game g, Actor p)
    {
        for (int attempt = 0; attempt < 12; attempt++)
        {
            int x = p.X + g.Roll(-2, 3), y = p.Y + g.Roll(-2, 3);
            if (g.Inside(x, y, p.Z) && g.At(x, y, p.Z).Walkable && Sim.Clear(g, p.X, p.Y, x, y, p.Z) &&
                !g.Fields.Any(field => field.X == x && field.Y == y && field.Z == p.Z)) return (x, y);
        }
        return (p.X, p.Y);
    }

    static void Discharge(Game g, Item book, string spell, int power, Actor target)
    {
        var p = g.Player;
        if (spell == "火矢" || Spellcraft.Attack(spell))
        {
            if (target != p) Sim.Provoke(g, target);
            Sim.ElementHit(g, p, target, 1, spell == "火矢" ? 9 + power : 7 + power * 2,
                spell == "火矢" ? "火炎" : spell, "魔法書の暴走", true);
        }
        else if (spell == "治癒") Sim.Heal(g, target, 8 + power * 2, g.Player);
        else if (spell == "守護") Sim.Ward(target, 30 + power * 5);
        else if (spell == "灯明") target.Torch += 120 + 15 * power;
        else if (spell == "鑑定")
        {
            var unknown = p.Bag.Concat(Society.Equipped(p)).Concat(g.Ground.Where(i => p.Distance(i.X, i.Y, i.Z) <= 3))
                .FirstOrDefault(i => i != book && !Markets.Unpaid(i) && PlantKnowledge.NeedsAppraisal(g, i));
            if (unknown != null) Society.Reveal(g, unknown);
        }
        else if (spell == Wands.ChargeSpell && p.Bag.Find(Wands.NeedsCharge) is { } wand)
            wand.Charges = Math.Min(wand.MaxCharges, wand.Charges + Wands.Recovery(p, power, fromItem: true));
    }
}
