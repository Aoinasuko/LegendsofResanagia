namespace Resanagia;

internal static class ReadingChecks
{
    static void Check(bool ok, string reason)
    {
        if (!ok) throw new InvalidOperationException("魔法書 / " + reason);
    }

    static Game Room()
    {
        var g = new Game { Seed = 71, Year = 10 };
        g.Player.Id = g.Id();
        g.Player.X = g.Player.Y = 32;
        for (int x = 29; x <= 35; x++)
            for (int y = 29; y <= 35; y++)
                g.Surface[Game.Index(x, y, 0)] = new() { Terrain = Terrain.Floor };
        return g;
    }

    static void Repeat()
    {
        var g = Room();
        var p = g.Player;
        var book = Spellcraft.Make(g, "灯明", Kind.Book, 5);
        book.Identified = false;
        p.Bag.Add(book);
        int limit = book.MaxReads;
        Check(limit is >= 3 and <= 5 && Reading.Chance(p, book) == 100, "一般書の難易度と回数");
        for (int i = 1; i <= limit; i++)
        {
            int before = p.SpellStocks.GetValueOrDefault("灯明");
            var range = Reading.StockRange(p, book);
            Check(Society.Use(g, book) && p.Bag.Contains(book) == (i < limit) && book.ReadsLeft == limit - i,
                "最後の一回まで手元に残る");
            int added = p.SpellStocks["灯明"] - before;
            Check(added is >= 5 and <= 30 && added >= range.Min && added <= range.Max &&
                p.Skills.Count(s => s == "灯明") == 1 && p.UntriedSpells["灯明"] == 1 && book.NameKnown &&
                !book.Identified && p.SpellRanks["灯明"] == 5, "未鑑定書の再読、未知の術と加算");
        }
        Check(!Society.Use(g, book) && Talents.Points(p, Talent.読書) == limit, "崩れた本は使えない");
        var lower = Spellcraft.Make(g, "灯明", Kind.Book, 1);
        p.Bag.Add(lower);
        p.SpellStocks["灯明"] = 0;
        Check(Society.Use(g, lower) && p.SpellStocks["灯明"] is >= 5 and <= 30 && p.SpellRanks["灯明"] == 5 &&
            Talents.Level(p, Talent.読書) > 1, "弱い版でも補充でき、術の強さを保つ");
        var strong = Spellcraft.Make(g, "治癒", Kind.Book, 9);
        var novice = new Actor();
        p.ActionUses["読書"] = 600;
        Check(strong.MaxReads is 1 or 2 && Reading.Chance(p, strong) == 100 &&
            Reading.Chance(novice, strong) < 100 && Reading.StockRange(novice, strong).Max < Reading.StockRange(p, strong).Max &&
            Reading.StockRange(novice, strong).Min < Reading.StockRange(novice, lower).Min, "強力な術と技能差");
        p.Bag.Add(strong);
        for (int i = 0; i < strong.MaxReads; i++) Check(Society.Use(g, strong), "強力な術を読む");
        Check(!p.Bag.Contains(strong) && strong.ReadsLeft == 0, "強力な術の崩壊");
        var future = new Formula("future", "未発見の星", 11, 0, "", "", [new(Essence.Light, 1, 100)], "", true, false, 9, 0, 0);
        var invalid = Spellcraft.Inscribe(future.Name, Kind.Book, 1, g.Year, g.Id(), future);
        p.Bag.Add(invalid);
        Check(!Society.Use(g, invalid) && invalid.ReadCount == 0 && p.Bag.Contains(invalid), "読めない術式の回数を保つ");
    }

    // Select the exact boundary of each conditional outcome, using the
    // production generator for the failed check and the subsequent draw.
    static uint Failure(int chance, int outcome)
    {
        var draw = new Game();
        for (uint seed = 1; seed <= 100_000; seed++)
        {
            draw.State = seed;
            if (draw.Roll(100) >= chance && draw.Roll(100) == outcome) return seed;
        }
        throw new InvalidOperationException("読書失敗の検査用乱数が見つからない。");
    }

    static void Misread(int outcome)
    {
        var g = Room();
        var p = g.Player;
        var spell = new Formula("aurora", "夜空の閃光", 2, 0, "", "", [new(Essence.Light, 2, 100)], "", true, false, 10, 0, 0);
        g.Formulas.Add(spell);
        var book = Spellcraft.Make(g, spell.Name, Kind.Book, 3);
        p.Bag.Add(book);
        p.Attributes[(int)Stat.知力] = 1;
        p.Attributes[(int)Stat.魔力] = 1;
        p.Skills.Add(spell.Name);
        p.SpellStocks[spell.Name] = 7;
        p.UntriedSpells[spell.Name] = 1;
        var near = new Actor { Id = g.Id(), X = 33, Y = 32 };
        var below = new Actor { Id = g.Id(), X = 32, Y = 32, Z = -1 };
        var hidden = new Actor { Id = g.Id(), X = 30, Y = 32 };
        g.Actors.AddRange([near, below, hidden]);
        g.At(31, 32).Terrain = Terrain.Wall;
        int chance = Reading.Chance(p, book);
        Check(chance < 100 && book.MaxReads is 1 or 2, "高コストの歴史上の術の難度");
        g.State = Failure(chance, outcome);
        int accuracy = Sim.Accuracy(p), aim = Talents.SpellChance(p, "火矢");
        Check(Society.Use(g, book) && book.ReadCount == 1 && p.Bag.Contains(book) == (book.ReadsLeft > 0) &&
            Talents.Points(p, Talent.読書) == 1 && p.SpellStocks[spell.Name] == 7 && p.Mp == 20 &&
            p.UntriedSpells[spell.Name] == 1 && p.SpellRanks.Count == 0 && p.SpellUses.Count == 0 &&
            p.Schools == null, "失敗時も本を消耗、術の習得・開示・詠唱はなし");
        Check((p.Confusion > 0) == (outcome is >= 50 and < 80), "混乱する境界");
        Check(outcome < 80 ? p.Torch + near.Torch == 0 :
            p.Torch > 0 && near.Torch > 0 && (p.Torch + near.Torch) / 60 is >= 2 and <= 4 &&
            hidden.Torch == 0 && below.Torch == 0, "暴走した術が周囲で複数回発動し、遮蔽と階層を守る");
        if (p.Confusion <= 0) return;
        Check(Sim.Accuracy(p) < accuracy && Talents.SpellChance(p, "火矢") < aim, "混乱中の命中率");
        g.Actors.Clear();
        g.State = 1;
        Check(Sim.Move(g, 0, 1) && p.X == 33 && p.Y == 32, "混乱中に足がそれる");
        int remaining = p.Confusion;
        Sim.Tick(g);
        Check(p.Confusion == remaining - 1, "混乱の経時回復");
    }

    static void MisreadField()
    {
        var g = Room();
        var p = g.Player;
        var spell = new Formula("mist", "蒼の帳", 1, 0, "", "", [new(Essence.Light, 2, 100)], "",
            true, false, 10, 3, 1, Shape.霧, 4);
        g.Formulas.Add(spell);
        var book = Spellcraft.Make(g, spell.Name, Kind.Book, 9);
        book.Identified = false;
        p.Bag.Add(book);
        g.State = Failure(Reading.Chance(p, book), 80);
        Check(Society.Use(g, book) && g.Fields.Count is >= 2 and <= 4 && !p.Skills.Contains(spell.Name) &&
            g.Fields.All(f => f.Owner == p.Id && f.Formula.Name != spell.Name && f.Formula.Form == Shape.霧) &&
            !g.Messages.Any(m => m.Contains(spell.Name)), "暴走した複数の霧から未判明の術名を漏らさない");
    }

    public static void Run()
    {
        Repeat();
        foreach (int roll in new[] { 0, 49, 50, 79, 80, 99 }) Misread(roll);
        MisreadField();
    }
}
