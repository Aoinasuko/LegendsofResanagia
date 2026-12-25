namespace Resanagia;

internal static class LayerChecks
{
    static void Check(bool ok, string why)
    {
        if (!ok) throw new InvalidOperationException("部位の層 / " + why);
    }

    public static void Run()
    {
        var g = AnatomyChecks.Field();
        var a = g.Player;
        int eye = AnatomyRules.Index(a, BodySlot.LeftEye), brain = a.BrainSlot;
        int heart = AnatomyRules.Index(a, BodySlot.Heart), liver = AnatomyRules.Index(a, BodySlot.Liver);
        var direct = Enumerable.Range(0, 5000).Select(_ => Sim.HitLocation(g, a)).ToHashSet();
        Check(direct.Contains(eye) && direct.Contains(0) && direct.SetEquals(
            Enumerable.Range(0, a.Hp.Length).Where(i => a.PartParents![i] < 0)), "直接狙われるのは外層だけ");
        Sim.ElementHit(g, null, a, eye, 3, "物理", "目への打撃");
        Check(a.Hp[eye] == a.MaxHp[eye] - 3 && a.Hp[0] == a.MaxHp[0] && a.Hp[brain] == a.MaxHp[brain], "目は外層、頭と脳は無傷");
        Sim.ElementHit(g, null, a, eye, 3, "物理", "目への打撃");
        Check(Enumerable.Range(0, 1000).All(_ => Sim.HitLocation(g, a) != eye), "失った目は抽選外");

        int reached = 0;
        for (int i = 0; i < 400; i++)
        {
            AnatomyRules.RestoreAll(a);
            Sim.ElementHit(g, null, a, 0, 6, "物理", "頭への打撃");
            int loss = a.MaxHp[brain] - a.Hp[brain];
            Check(loss is 0 or 3, "頭への攻撃が脳に届くと半減");
            if (loss > 0) reached++;
        }
        Check(reached > 0 && reached < 400, "標準の脳の確率で貫通と不貫通がある");
        // Make a single deterministic wound pair. Both defenses must be
        // applied to the outer hit only. 28 * 0.5 * 0.5 = 7, then 7 / 2 = 3.
        AnatomyRules.RestoreAll(a);
        Array.Clear(a.PartChances!);
        a.PartChances![brain] = 100;
        a.Innate["物理"] = a.Innate["魔法"] = 10;
        long hits = g.PlayerHits;
        var attacker = new Actor { Id = g.Id(), Name = "射手", Role = Role.Monster };
        Sim.ElementHit(g, attacker, a, brain, 28, "物理", "魔法の矢", true);
        Check(a.Hp[0] == a.MaxHp[0] - 7 && a.Hp[brain] == a.MaxHp[brain] - 3 &&
              a.VitalLoss == 17 && g.PlayerHits == hits + 1, "内臓への指定も外層から判定、耐性は一度、全体HPは頭の分だけ倍");
        Check(a.Wounds.Count == 2 && a.Wounds.All(w => w.InflictedBy == attacker.Id) &&
              a.Wounds.Single(w => w.Slot == brain).Source.Contains("頭"), "外傷と内傷の経路、攻撃者の記録");
        AnatomyRules.RestoreAll(a);
        Sim.BodyHit(g, null, a, 0, 1, "かすり傷");
        Check(a.Hp[brain] == a.MaxHp[brain], "1 HP の半分は切り捨て");
        AnatomyRules.RestoreAll(a);
        a.Innate.Clear();
        a.PartChances[heart] = a.PartChances[liver] = 100;
        Sim.BodyHit(g, null, a, 1, 8, "斬撃", "切傷");
        Check(a.Hp[1] == a.MaxHp[1] - 8 && a.Hp[heart] == a.MaxHp[heart] - 4 && a.Hp[liver] == a.MaxHp[liver] - 4 &&
              a.Hp[brain] == a.MaxHp[brain] && a.Wounds.Count == 3, "同じ胴の内部だけに独立して半分ずつ伝わる");
        g.Turn = 2;
        a.Burning = 2; a.BurnSlot = 1;
        Sim.Tick(g);
        Check(a.Hp[1] < a.MaxHp[1] - 8 && a.Hp[heart] == a.MaxHp[heart] - 4 && a.Hp[liver] == a.MaxHp[liver] - 4,
            "燃焼や出血では新たな内傷を生じない");
        AnatomyRules.RestoreAll(a);
        a.Hp[heart] = 2;
        Sim.BodyHit(g, attacker, a, 1, 4, "刺突");
        Check(AnatomyRules.Failing(a) && a.OrganSource == attacker.Id && a.Hp[heart] == 0 && a.Alive, "内傷から心臓欠損");
        var file = new Store(Path.Combine(Path.GetTempPath(), $"lor-layers-{Guid.NewGuid():N}.lor"));
        try
        {
            file.Save(g);
            var copy = file.Load();
            var p = copy.Player;
            Check(p.PartParents!.SequenceEqual(a.PartParents!) && p.PartChances!.SequenceEqual(a.PartChances!) &&
                  p.Hp[heart] == 0 && p.OrganSource == attacker.Id, "保存・再開で層と臓器の状態を保持");
            p.Hp[brain] = 2;
            Sim.ElementHit(copy, null, p, 0, 4, "物理", "頭への打撃");
            Check(p.Dead && p.Hp[0] > 0 && p.Hp[brain] == 0 && p.VitalHp > 0, "頭が残っても脳の欠損で即死");
        }
        finally { File.Delete(file.FilePath); }
    }
}
