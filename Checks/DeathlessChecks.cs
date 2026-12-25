namespace Resanagia;

internal static class DeathlessChecks
{
    static void Check(bool ok, string why)
    {
        if (!ok) throw new InvalidOperationException("首と頭部の致命傷 / " + why);
    }

    static void Destroy(Game g, Actor a, BodySlot part)
    {
        int slot = AnatomyRules.Index(a, part);
        Check(slot >= 0 && a.Hp[slot] > 0, "破壊前の " + part);
        Sim.BodyHit(g, a == g.Player ? null : g.Player, a, slot, a.Hp[slot], "検査", impact: false);
        Check(AnatomyRules.Lost(a, part), "欠損した " + part);
    }

    public static void Run()
    {
        NormalNeck();
        UnlivingBody();
        SurviveEffects();
        SurviveAndReload();
    }

    static void NormalNeck()
    {
        var g = AnatomyChecks.Field();
        var p = g.Player;
        int neck = AnatomyRules.Index(p, BodySlot.Neck);
        Check(neck >= 0 && p.Parts!.Count(part => part == BodySlot.Neck) == 1 &&
            Sim.BodyPart(p, neck) == "首" && AnatomyRules.Surface(p, neck) == neck &&
            AnatomyRules.Vital(p, neck), "首は外層の重要部位");
        Check(Enumerable.Range(0, 2000).Any(_ => Sim.HitLocation(g, p) == neck), "攻撃が首に直接当たる");
        Sim.ElementHit(g, null, p, neck, p.Hp[neck] - 1, "物理", "斬撃");
        Check(p.Hp[neck] == 1 && p.Alive && p.Wounds.Any(w => w.Slot == neck) &&
            p.VitalLoss == 2 * (p.MaxHp[neck] - 1), "首の損傷は全体HPの倍損、部位が残れば生存");
        Sim.ElementHit(g, null, p, neck, 1, "物理", "斬撃");
        Check(p.Dead && !p.Alive && !p.Unconscious && p.VitalHp > 0 && p.Hp[0] > 0 && p.Hp[1] > 0,
            "頭・胴・全体HPが残っても首の欠損で即死");

        g = AnatomyChecks.Field();
        p = g.Player;
        p.HasVitality = false;
        p.Passives.Add("Undead");
        Destroy(g, p, BodySlot.Neck);
        Check(p.Dead, "全体HPの免除やアンデッドの体質だけでは首の欠損を防げない");
    }

    static Actor Spawn(Game g, string name)
    {
        var type = CreatureDefinitions.Monsters.Single(m => m.Name == name);
        var enemy = Sim.Create(g, type, g.Player.X + 1, g.Player.Y);
        Check(enemy.Passives.Contains("HeadOnly"), name + " の先天能力");
        return enemy;
    }

    static void UnlivingBody()
    {
        foreach (var name in new[] { "骸骨", "スケルトンの騎士" })
        {
            var g = AnatomyChecks.Field();
            var enemy = Spawn(g, name);
            Destroy(g, enemy, BodySlot.Neck);
            Check(enemy.Alive && !enemy.Dead, name + " は首を失っても生存");
            if (enemy.BrainSlot >= 0)
            {
                Destroy(g, enemy, BodySlot.Brain);
                Check(enemy.Alive && !enemy.Dead, name + " は脳を失っても生存");
            }
            Destroy(g, enemy, BodySlot.Core);
            Check(enemy.Alive && !enemy.Dead && !enemy.Unconscious, name + " は胴を失っても活動");
            Check(Enumerable.Range(0, 300).All(_ => enemy.Hp[Sim.HitLocation(g, enemy)] > 0),
                "欠損した胴や首には再度命中しない");
            Destroy(g, enemy, BodySlot.Head);
            Check(!enemy.Alive && enemy.Dead, name + " は頭部破壊で死亡");
        }
    }

    static void SurviveEffects()
    {
        // Test the ability by itself on a body with flesh, a brain and vitality.
        // A creature without flesh already ignores DeathClock.
        var g = AnatomyChecks.Field();
        var p = g.Player;
        p.Passives.Add("HeadOnly");
        p.Innate.Clear();
        Check(Cooking.HasFlesh(p), "死の宣告が作用し得る体型");
        Flora.Apply(g, p, Essence.DeathClock, 2);
        BodyEffects.Tick(g, p);
        BodyEffects.Tick(g, p);
        Check(p.Alive && !p.Dead && p.Hp.SequenceEqual(p.MaxHp), "宣告の期限で死亡しない");
        Flora.Apply(g, p, Essence.InstantDeath, 1);
        Check(p.Alive && !p.Dead && p.Hp.SequenceEqual(p.MaxHp), "即死魔法を無効化する");
        const int seed = -206;
        p.Species = BodyEffects.Species(seed);
        Flora.Apply(g, p, Essence.EraseSpecies, 5, seed: seed);
        Check(p.Alive && !p.Erased && p.Hp.SequenceEqual(p.MaxHp), "種族消滅の対象でも消えない");

        g = AnatomyChecks.Field();
        p = g.Player;
        p.Passives.Add("HeadOnly");
        Destroy(g, p, BodySlot.Brain);
        Destroy(g, p, BodySlot.Heart);
        for (int i = 0; i < 8; i++) Sim.Tick(g);
        Check(p.Alive && !p.Dead && !AnatomyRules.Failing(p) && p.Hp[0] > 0, "臓器不全や脳の欠損では死亡しない");
        Destroy(g, p, BodySlot.Head);
        Check(p.Dead && !p.Alive, "生存能力があっても頭を失えば死亡");
    }

    static void SurviveAndReload()
    {
        var g = AnatomyChecks.Field();
        var zombie = Spawn(g, "ゾンビ");
        zombie.Precision = 200;
        var marker = new Item { Id = g.Id(), Kind = Kind.Tool, Name = "形見" };
        zombie.Bag.Add(marker);
        Destroy(g, zombie, BodySlot.Neck);
        Destroy(g, zombie, BodySlot.Core);
        Check(zombie.Alive && zombie.Bag.Contains(marker) && g.Ground.Count == 0,
            "頭部破壊前には所持品を落とさない");

        var store = new Store(Path.Combine(Path.GetTempPath(), $"lor-head-{Guid.NewGuid():N}.lor"));
        try
        {
            store.Save(g);
            var copy = store.Load();
            var enemy = copy.Actors.Single(a => a.Id == zombie.Id);
            Check(enemy.Alive && enemy.Passives.Contains("HeadOnly") && enemy.Hp[1] == 0 &&
                AnatomyRules.Lost(enemy, BodySlot.Neck) && copy.Occupant(enemy.X, enemy.Y) == enemy,
                "保存・再開後も胴と首の欠損を保持し、マスを占有する");
            for (int i = 0; i < 5 && copy.PlayerHits == 0; i++) Sim.Tick(copy);
            Check(copy.PlayerHits > 0 && enemy.Alive, "胴を失ったゾンビが自分のターンで攻撃する");
            Destroy(copy, enemy, BodySlot.Head);
            Check(!enemy.Alive && enemy.Dead && copy.Occupant(enemy.X, enemy.Y) == null &&
                copy.Ground.Count(item => item.Id == marker.Id) == 1, "頭部破壊で死亡し所持品を落とす");
            int gold = copy.Player.Gold, drops = copy.Ground.Count;
            Sim.BodyHit(copy, copy.Player, enemy, 0, 10, "追撃");
            Check(copy.Ground.Count == drops && copy.Player.Gold == gold, "死亡処理の重複防止");
        }
        finally { File.Delete(store.FilePath); }
    }
}
