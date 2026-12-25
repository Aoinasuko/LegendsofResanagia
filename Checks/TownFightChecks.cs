namespace Resanagia;

internal static class TownFightChecks
{
    const int X = 50000, Y = 50000;
    static void Check(bool test, string detail) => PersonalityChecks.Check(test, "住民の争い / " + detail);

    static Game Village(uint state, bool guard = true)
    {
        var g = new Game { Seed = 37, Year = 501, State = state };
        var p = g.Player;
        p.Id = g.Id(); p.X = X; p.Y = Y;
        var village = new Site { Id = g.Id(), Kind = SiteKind.Village, Name = "本郷", X = X, Y = Y };
        g.Sites.Add(village);
        for (int x = X - 4; x <= X + 8; x++)
            for (int y = Y - 4; y <= Y + 4; y++)
                g.Surface[Game.Index(x, y, 0)] = new() { Terrain = Terrain.Floor, SiteId = village.Id };

        Actor Resident(string name, int dx)
        {
            var a = FamilyChecks.Mate(g, p, "人間");
            a.Name = name;
            a.SiteId = village.Id;
            a.HomeX = a.X = X + dx;
            a.Attack = 2; a.Defense = 10; a.Precision = 100;
            return a;
        }

        var first = Resident("セナ", 1);
        var second = Resident("マキ", 2);
        first.Bonds = new() { [second.Id] = -100 };
        second.Bonds = new() { [first.Id] = -100 };
        if (guard)
        {
            var patrol = Resident("衛兵ミナ", 6);
            patrol.Role = Role.Guard;
            patrol.Sleep = 1;
            patrol.NightShift = true;
            patrol.Attack = 20;
        }
        g.Turn = 11 - first.Id;
        return g;
    }

    static Game Reload(Game g)
    {
        string path = Path.Combine(Path.GetTempPath(), $"town-fight-{Guid.NewGuid():N}.lor");
        try
        {
            var save = new Store(path);
            save.Save(g);
            return save.Load();
        }
        finally { File.Delete(path); }
    }

    public static void Run()
    {
        foreach (var exclude in new Action<Actor, Actor>[]
        {
            (a,b) => a.Bonds![b.Id] = b.Bonds![a.Id] = Personality.FeudThreshold + 1,
            (_,b) => b.SiteId++,
            (_,b) => b.Age = "12",
            (_,b) => b.Companion = true,
            (_,b) => b.Paralysis = 4,
            (_,b) => b.Sleep = 1,
            (_,b) => b.X += 5
        })
        {
            var neutral = Village(44);
            exclude(neutral.Actors[0], neutral.Actors[1]);
            Sim.Tick(neutral);
            Check(neutral.Sites[0].Dispute == null, "通常の不仲や対象外では始まらない");
        }

        var g = Village(44);
        Sim.Tick(g);
        var fight = g.Sites[0].Dispute;
        Check(fight is { EndsAt: > 0 } && g.Actors.Take(2).All(a => a.VitalLoss > 0) &&
            g.Actors.All(a => !a.Hostile), "互いに殴り合い、旅人には敵対しない");
        g = Reload(g);
        Check(g.Sites[0].Dispute == fight, "喧嘩の組と終了時刻を保存");
        for (int i = 0; i < 24; i++) Sim.Tick(g);
        Check(g.Sites[0].Dispute == null && g.Sites[0].MurdererId == 0 &&
            g.Actors.All(a => a.Alive) && g.Actors.Take(2).All(a => a.TruceUntilDay > Markets.Date(g)) &&
            g.Messages.Any(m => m.Contains("喧嘩は収まった")), "短い喧嘩の終息、再燃の抑止");

        g = Village(3);
        Sim.Tick(g);
        g.Actors[0].Speed = 10;
        g.Actors[1].Hp[0] = 1;
        g.Actors[1].Wounds.Add(new()
        {
            Slot = 0,
            Name = "切傷",
            Loss = 7,
            Turn = g.Turn - 2,
            InflictedBy = g.Actors[0].Id
        });
        g = Reload(g);
        Sim.Tick(g);
        Check(!g.Actors[1].Alive && g.Sites[0].MurdererId == g.Actors[0].Id &&
            g.Sites[0].IsTown && !g.Actors[2].Hostile, "間接的な出血死にも加害者を特定");

        foreach (bool guarded in new[] { true, false })
        {
            g = Village(3, guarded);
            for (int i = 0; i < 7; i++) Sim.Tick(g);
            Check(g.Sites[0].Dispute is { EndsAt: 0 } && g.Actors.Take(2).All(a => a.Alive), "時間切れのない争い");
            g = Reload(g);
            var killer = g.Actors[0];
            var victim = g.Actors[1];
            killer.Attack = 300;
            victim.Hp[0] = victim.Hp[1] = 1;
            Sim.KnockOut(victim);
            for (int i = 0; i < 9 && victim.Alive; i++) Sim.Tick(g);
            var town = g.Sites[0];
            Check(!victim.Alive && killer.Alive && town.Dispute == null &&
                g.History.Any(h => h.SiteId == town.Id && h.Text.Contains("セナがマキを殺した")), "気絶しても続く決闘と死亡の記録");
            Check(town.IsTown && town.Warning == null && g.Actors.All(a => !a.Hostile && a.Flight == null),
                "住民間の死亡で旅人の襲撃にならない");
            if (!guarded)
            {
                Check(town.MurdererId == 0 && g.Actors.Count == 2, "衛兵のいない集落から援軍は湧かない");
                continue;
            }
            var officer = g.Actors[2];
            Check(town.MurdererId == killer.Id && officer.X < officer.HomeX && officer.Sleep == 0,
                "非番の衛兵が起きて殺人者を追う");
            g = Reload(g);
            killer = g.Actors[0];
            int initial = killer.VitalLoss;
            for (int i = 0; i < 24 && g.Sites[0].MurdererId != 0; i++) Sim.Tick(g);
            Check(killer.VitalLoss > initial && (killer.Unconscious || !killer.Alive) &&
                g.Sites[0].MurdererId == 0 && g.Player.VitalLoss == 0 && !g.Actors[2].Hostile,
                "保存後も衛兵が加害者だけを鎮圧し、無力化したら追跡終了");
        }
    }
}
