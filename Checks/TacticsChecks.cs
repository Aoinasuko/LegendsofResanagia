namespace Resanagia;

internal static class TacticsChecks
{
    static void Check(bool valid, string reason)
    {
        if (!valid) throw new InvalidOperationException("賢さ / " + reason);
    }

    public static void Run()
    {
        SharedChoices();
        var g = new Game { Seed = 463, Year = 501 };
        for (int x = 190; x <= 210; x++)
            for (int y = 190; y <= 210; y++)
                g.Surface[Game.Index(x, y, 0)] = new() { Terrain = Terrain.Ground };
        var p = g.Player;
        (p.Id, p.X, p.Y) = (g.Id(), 204, 200);
        var a = new Actor
        {
            Id = g.Id(),
            X = 200,
            Y = 200,
            HomeX = 200,
            HomeY = 200,
            Name = "試験役",
            Role = Role.Monster,
            Hostile = true,
            Wits = Intellect.無し,
            Speed = 100
        };
        g.Actors.Add(a);
        Item Give(string id)
        {
            var item = ItemDefinitions.Supply(g, id);
            a.Bag.Add(item); return item;
        }
        a.Hp[1] = 10;
        var heal = Give("healing");
        Check(!Tactics.Act(g, a, p) && a.Bag.Contains(heal), "賢さ無しは道具を使わない");
        a.Wits = Intellect.人間並み;
        Sim.Tick(g);
        Check(!a.Bag.Contains(heal) && a.Hp[1] > 10 && a.X == 200, "自分の手番を治療に使う");
        a.Hp[1] = a.MaxHp[1];
        var venom = Give("healing");
        venom.Effect = "毒液";
        Check(!Tactics.Act(g, a, p) && a.Bag.Contains(venom), "人間並みは毒液を飲まない");
        a.Wits = Intellect.低い;
        Check(Tactics.Act(g, a, p) && a.Poison > 0 && !a.Bag.Contains(venom), "低いと毒液も飲む");
        a.Wits = Intellect.人間並み;
        var cure = Give("antidote");
        Check(Tactics.Act(g, a) && a.Poison == 0 && !a.Bag.Contains(cure), "解毒を選ぶ");
        var harmful = new Formula("mix", "苦い薬", 10, 0, "", "",
            [new(Essence.Heal, 5, 100), new(Essence.Poison, 5, 100)], "", false, false, 0, 3, 1);
        var mixture = Discipline.Potion(harmful, g.Year, 0, g.Id());
        a.Bag.Add(mixture);
        a.Hp[1] = 10;
        Check(!Tactics.Act(g, a, p) && a.Bag.Contains(mixture), "主効果が有益でも危険な副作用を避ける");
        a.Hp[1] = a.MaxHp[1];
        a.Bag.Clear();

        var scroll = Give("fireScroll");
        p.X = 201;
        Check(!Tactics.Act(g, a, p) && a.Bag.Contains(scroll), "隣接時の黒煙を避ける");
        p.X = 204;
        g.At(202, 200).Terrain = Terrain.Wall;
        Check(!Tactics.Act(g, a, p), "壁越しに撃たない");
        g.At(202, 200).Terrain = Terrain.Ground;
        int mp = a.Mp;
        Check(Tactics.Act(g, a, p) && !a.Bag.Contains(scroll) && a.Mp == mp, "巻物は消耗しMPを使わない");

        var blast = new Formula("crystal", "砕ける水晶", 10, 0, "", "",
            [new(Essence.Blast, 4, 100)], "", true, true, 3, 7, 0, Shape.発射物);
        g.Formulas.Add(blast);
        var wand = Wands.Make(g, new Random(63));
        a.Bag.Add(wand);
        a.Mp = 0;
        int charges = wand.Charges;
        p.X = 201;
        Check(!Tactics.Act(g, a, p) && wand.Charges == charges, "爆発の巻き込みを避ける");
        p.X = 204;
        a.Wits = Intellect.低い;
        Check(!Tactics.Act(g, a, p), "低いと魔法杖を使わない");
        a.Wits = Intellect.人間並み;
        Check(Tactics.Act(g, a, p) && wand.Charges == charges - 1 && a.Bag.Contains(wand) && a.Mp == 0, "杖の使用と残量");
        wand.Charges = 0;
        Check(!Tactics.Act(g, a, p), "空の杖を使用できない");
        var fill = Spellcraft.Make(g, Wands.ChargeSpell, Kind.Scroll, 1);
        a.Bag.Add(fill);
        Check(Tactics.Act(g, a, p) && wand.Charges > 0 && !a.Bag.Contains(fill), "NPC が巻物で杖を充填");
        a.Wits = Intellect.高い;
        var friend = new Actor { Id = g.Id(), Role = Role.Monster, Hostile = true, X = 204, Y = 201 };
        g.Actors.Add(friend);
        Check(!Tactics.Act(g, a, p), "高いと仲間を爆発に巻き込まない");
        friend.X = 203; friend.Y = 200;
        Check(!Tactics.Act(g, a, p), "射線上の仲間を避ける");
        g.Actors.Remove(friend);
        a.Bag.Clear();
        p.Innate["火炎"] = 20;
        p.Innate["氷結"] = -5;
        a.Skills = ["火炎", "氷結", "治癒の歌"];
        Check(Tactics.BestSkill(g, a, p) == "氷結", "満身なら回復よりも弱点の術");
        a.Hp[0] = 4;
        Check(Tactics.BestSkill(g, a, p) == "治癒の歌", "瀕死なら治療を優先");
        a.Hp[0] = a.MaxHp[0];
        a.Mp = 20;
        a.Skills.Add(blast.Name); Arcana.Study(a, blast);
        Check(Tactics.Act(g, a, p) && a.Mp == 17 && a.Cooldown > 0, "高いと習得した歴史呪文を戦術的に使う");
        a.Cooldown = 0;
        a.Mp = 0;
        var sheet = Spellcraft.Make(g, blast.Name, Kind.Scroll, 1);
        a.Bag.Add(sheet);
        Check(Tactics.Act(g, a, p) && !a.Bag.Contains(sheet), "生成呪文の巻物を使用");
        var beast = CreatureDefinitions.Special[Role.Beast];
        var minds = Enumerable.Range(1, 32).Select(i => Sim.Create(g, beast, 300 + i, 300).Wits).ToHashSet();
        Check(minds.SetEquals([Intellect.人間並み, Intellect.高い]), "幻獣の賢さの抽選");
        Check(CreatureDefinitions.Monsters.Any(t => t.Name == "スライム" && t.Wits == Intellect.無し && !t.HasVitality),
            "意識を持たない種の定義");

        var marks = Enum.GetValues<Facility>().Skip(1).Select(Adventure.FacilityMark).ToArray();
        Check(marks.DistinctBy(m => m.Glyph).Count() == marks.Length && marks.All(m => char.IsAscii(m.Glyph) && !char.IsWhiteSpace(m.Glyph)) &&
            Construction.Plans.Values.All(f => char.IsAscii(f.Glyph)), "施設・家具の記号");
    }

    static void SharedChoices()
    {
        var g = new Game { Seed = 118, Year = 501 };
        for (int x = 48; x <= 57; x++)
            for (int y = 46; y <= 54; y++) g.Surface[Game.Index(x, y, 0)] = new() { Terrain = Terrain.Ground };
        var p = g.Player;
        (p.Id, p.X, p.Y) = (g.Id(), 54, 50);
        var a = new Actor { Id = g.Id(), X = 50, Y = 50, Hostile = true, Role = Role.Monster, Wits = Intellect.高い };
        var ally = new Actor { Id = g.Id(), X = 54, Y = 52, Hostile = true, Role = Role.Monster };
        g.Actors.AddRange([a, ally]);
        uint state = g.State, effects = g.EffectState;
        a.Skills = ["効能・Miasma", "効能・Chain", "効能・InstantHeal"];
        var fog = new Formula("fog", "試験用の霧", 3, 0, "", "", [new(Essence.Miasma, 4, 100)],
            "", true, true, 3, 7, 0, Shape.発射物);
        Check(Tactics.BestSkill(g, a, p) == null && Tactics.FormulaScore(g, a, p, fog, false) == 0,
            "十分な HP では回復せず、仲間を巻き込む連鎖雷と威力補正込みの毒霧を避ける");
        ally.Z = -1;
        Check(Tactics.BestSkill(g, a, p) == "効能・Miasma" && Tactics.FormulaScore(g, a, p, fog, false) > 0,
            "別階の味方は巻き込まない");
        p.X = 52;
        a.Wits = Intellect.人間並み;
        Check(Tactics.BestSkill(g, a, p) == null && Tactics.FormulaScore(g, a, p, fog, false) == 0,
            "自分が範囲内なら人間並みでも見送る");
        p.X = 54;
        a.Wits = Intellect.高い;
        a.Hp[0] = 4;
        Check(Tactics.BestSkill(g, a, p) == "効能・InstantHeal", "負傷時は即時回復を優先");
        a.BodyClock = new() { Doom = 2 };
        a.Skills.Add("効能・BreakCurse");
        Check(Tactics.BestSkill(g, a, p) == "効能・BreakCurse" && g.State == state && g.EffectState == effects,
            "死の宣告には解呪を優先し、思考中に乱数を消費しない");
        var cure = fog with { Spell = false, Offensive = false, Effects = [new(Essence.BreakCurse, 4, 100)] };
        var potion = Discipline.Potion(cure, g.Year, 0, g.Id());
        potion.Identified = true;
        a.Bag.Add(potion);
        a.Silenced = 2;
        Check(Tactics.BestSkill(g, a, p) == null && Tactics.Act(g, a, p) &&
            a.BodyClock == null && !a.Bag.Contains(potion), "沈黙中も解呪薬は使える");
    }
}
