namespace Resanagia;

internal static class AnatomyChecks
{
    static void Check(bool ok, string why)
    {
        if (!ok) throw new InvalidOperationException("部位欠損 / " + why);
    }

    internal static Game Field(string race = "人間")
    {
        var g = new Game { Seed = 2027 };
        var a = g.Player;
        a.Id = g.Id();
        CreatureDefinitions.Playable.Single(r => r.Type.Name == race).Type.Apply(a);
        g.Sites.Add(new Site { Id = g.Id(), Kind = SiteKind.Town, X = 200, Y = 200 });
        a.X = a.Y = 200;
        for (int y = 196; y <= 204; y++)
            for (int x = 196; x <= 204; x++)
                g.Surface[Game.Index(x, y, 0)] = new Tile { Terrain = Terrain.Floor };
        return g;
    }

    static void Lose(Game g, BodySlot part)
    {
        int i = AnatomyRules.Index(g.Player, part);
        Check(i >= 0 && g.Player.Hp[i] > 0, "事前条件 " + part);
        Sim.BodyHit(g, null, g.Player, i, g.Player.Hp[i], "検査", "切傷");
        Check(AnatomyRules.Lost(g.Player, part), "欠損 " + part);
    }

    public static void Run()
    {
        var g = Field();
        var a = g.Player;
        Check(a.Hp.Length == 25 && a.Parts!.Distinct().Count() == 25, "人間の部位");
        a.Armor = new Item { Kind = Kind.Armor, BaseId = "armor", Affixes = [new(AffixKind.Resist, "物理", 6)] };
        Check(Sim.Resistance(a, AnatomyRules.Index(a, BodySlot.Heart), "物理") == 6 &&
            Sim.Resistance(a, a.BrainSlot, "物理") == 0, "胴防具の局所耐性");
        var helmet = new Item { Kind = Kind.Armor, BaseId = "helmet" };
        var amulet = new Item { Kind = Kind.Armor, BaseId = "amulet" };
        Check(Society.Covers(a, helmet, a.NeckSlot) && Society.Covers(a, amulet, a.NeckSlot)
            && !Society.Covers(a, a.Armor, a.NeckSlot), "頭防具と首飾りは首を覆う");
        a.Hp[a.NeckSlot] = a.MaxHp[a.NeckSlot] / 2;
        a.Hp[2] = 1;
        Check(AnatomyRules.Urgent(a).First() == a.NeckSlot, "瀕死の首を優先");
        Lose(g, BodySlot.Brain);
        Check(a.Dead && !a.Alive && a.VitalHp > 0, "脳は全体HPにかかわらず即死");

        g = Field(); a = g.Player;
        Lose(g, BodySlot.LeftEye);
        Check(Sim.Radius(g) == 10, "片目の視界");
        a.Torch = 60;
        Lose(g, BodySlot.RightEye);
        Check(Sim.Radius(g) == 1 && Sim.CanSee(g, 201, 201) && !Sim.CanSee(g, 202, 200), "失明と灯火");
        Flora.Apply(g, a, Essence.Regrow, 1, magic: true);
        Check(Sim.Radius(g) == 10, "片目を再生");
        int before = Sim.Accuracy(a);
        Lose(g, BodySlot.LeftArm);
        Stats.Mutate(a, Stat.耐久, 2);
        Stats.Mutate(a, Stat.耐久, -2);
        Sim.NaturalHeal(a);
        Sim.Heal(a, 100);
        Flora.Apply(g, a, Essence.InstantHeal, 1);
        Check(AnatomyRules.Lost(a, BodySlot.LeftHand) && a.Hp[2] == 0 && Sim.Accuracy(a) < before, "腕と手の連動欠損は通常治療不可");
        Lose(g, BodySlot.Heart);
        int drain = (a.MaxVitalHp + 4) / 5, hp = a.VitalHp;
        Sim.Tick(g);
        Check(a.VitalHp == hp - drain && a.Alive && !a.Unconscious, "心臓喪失後の猶予");
        var store = new Store(Path.Combine(Path.GetTempPath(), $"lor-organs-{Guid.NewGuid():N}.lor"));
        try
        {
            store.Save(g);
            var copy = store.Load();
            var b = copy.Player;
            Check(b.Parts!.SequenceEqual(a.Parts!) && b.Hp.SequenceEqual(a.Hp) && AnatomyRules.LossPerTurn(b) == drain, "臓器不全の再開");
            for (int i = 0; i < 5 && b.Alive; i++) Sim.Tick(copy);
            Check(b.Dead && !b.Unconscious && b.VitalHp <= 0 && b.Hp[1] > 0, "臓器不全は気絶でなく死亡");
        }
        finally { File.Delete(store.FilePath); }
        Flora.Apply(g, a, Essence.Regrow, 1);
        Sim.Tick(g);
        Check(!AnatomyRules.Failing(a) && a.VitalHp == hp - drain && a.Hp[2] == 0, "生命維持を優先して再生");
        Flora.Apply(g, a, Essence.Regrow, 1);
        Check(a.Hp[2] > 0 && !AnatomyRules.Lost(a, BodySlot.LeftHand), "前腕と手を再生");

        g = Field(); a = g.Player;
        Lose(g, BodySlot.LeftLung);
        Lose(g, BodySlot.RightKidney);
        Check(!AnatomyRules.Failing(a), "両方の器官が片側ずつ残る");
        Lose(g, BodySlot.LeftKidney);
        Lose(g, BodySlot.RightLung);
        Check(AnatomyRules.LossPerTurn(a) == drain * 2, "腎不全と呼吸不全の併発");
        a.Innate.Clear();
        Flora.Apply(g, a, Essence.Sleep, 3);
        Check(a.Dead, "臓器不全中の昏睡はその場で死亡");
        g = Field(); a = g.Player;
        a.HasVitality = false;
        Lose(g, BodySlot.Liver);
        Sim.Tick(g);
        Check(a.Alive && a.Hp[1] == a.MaxHp[1] - AnatomyRules.LossPerTurn(a), "全体HPがない種の中心部に反映");

        g = Field("フェアリー"); a = g.Player;
        Check(Sim.CanFly(a), "健全な翼");
        Lose(g, BodySlot.RightWing);
        Check(!Sim.CanFly(a) && !AnatomyRules.CanFit(a, 3), "片翼喪失と義手の区別");
        Flora.Apply(g, a, Essence.Regrow, 1);
        Check(Sim.CanFly(a), "翼の再生");

        foreach (var type in Sim.Wildlife.SelectMany(set => set).Concat(Sim.Enemies))
        {
            var mob = new Actor { Role = type.Role };
            type.Apply(mob);
            Check(mob.Parts!.Length > 6 && mob.Anatomy!.Length == mob.Hp.Length &&
                mob.Parts.Distinct().Count() == mob.Hp.Length && mob.Hp.All(h => h > 0), type.Name + " の部位");
            int wing = AnatomyRules.Index(mob, BodySlot.LeftWing);
            if (!type.Flies || wing < 0) continue;
            mob.Hp[wing] = 0;
            Check(!Sim.CanFly(mob), type.Name + " の飛行停止");
        }

        g = new Game { Seed = 4321 };
        WorldGen.Generate(g);
        var remedy = g.Formulas.First(f => !f.Spell && !f.Offensive && f.Effects.Any(d => d.Effect == Essence.Regrow));
        var spell = g.Formulas.First(f => f.Spell && f.Parent == remedy.Id && f.Effects.Any(d => d.Effect == Essence.Regrow));
        a = g.Player;
        a.Id = g.Id();
        CreatureDefinitions.Playable[0].Type.Apply(a);
        (a.X, a.Y) = (g.Sites[0].X, g.Sites[0].Y);
        Lose(g, BodySlot.Heart);
        var vial = Discipline.Potion(remedy, g.Year, 0, g.Id());
        a.Bag.Add(vial);
        Check(Society.Use(g, vial) && !a.Bag.Contains(vial) && !AnatomyRules.Failing(a), "歴史上の欠損再生薬を飲む");
        Lose(g, BodySlot.RightEye);
        Discipline.Apply(g, a, spell, 1, a);
        Check(AnatomyRules.Sight(a) == 20, "派生呪文の効果");
    }
}
