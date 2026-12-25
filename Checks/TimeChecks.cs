namespace Resanagia;

internal static class TimeChecks
{
    public static void Run()
    {
        static void Check(bool ok, string text)
        {
            if (!ok) throw new InvalidOperationException("速度 / " + text);
        }
        var g = new Game { Seed = 917 };
        var p = g.Player;
        p.Id = g.Id();
        p.X = p.Y = 100;
        for (int x = 86; x <= 114; x++)
            for (int y = 98; y <= 102; y++)
                g.Surface[Game.Index(x, y, 0)] = new Tile { Terrain = Terrain.Road };
        Actor Add(int x, int speed)
        {
            var a = new Actor
            {
                Id = g.Id(),
                X = x,
                Y = p.Y,
                Role = Role.Recruit,
                Speed = speed,
                Companion = true,
                Diet = Diet.Omnivore,
                Torch = 5
            };
            g.Actors.Add(a);
            return a;
        }
        var fast = Add(90, 200);
        var slow = Add(110, 50);
        Check(Sim.Speed(p) == 100, "通常速度");
        Sim.SpendAction(g, 100);
        Check(g.Turn == 1 && fast.X == 92 && slow.X == 110, "行動回数");
        Sim.SpendAction(g, 200);
        Check(g.Turn == 1 && g.PendingTime == 0.5, "半手の繰越");
        Sim.SpendAction(g, 200);
        Check(g.Turn == 2 && fast.X == 94 && slow.X == 109, "倍速");
        Sim.SpendAction(g, 50);
        Check(g.Turn == 4 && fast.X == 98 && slow.X == 108 && fast.Hunger == 99 && slow.Hunger == 99 &&
            fast.Torch == slow.Torch && fast.Torch == 1, "代謝と時間");
        p.Bag.Add(new Item { Weight = 90000 });
        Check(Sim.Speed(p) == 20, "重量超過");
        Sim.SpendAction(g, Sim.Speed(p));
        Check(g.Minute == 525 && g.Turn == 9, "過積載の一歩");
        Sim.Sleep(g, 1);
        Check(g.Minute == 585 && g.Turn == 21, "実時間の睡眠");
        var monsters = Enumerable.Range(1, 30).Select(n => new Actor { Id = n, Role = Role.Beast }).ToList();
        foreach (var a in monsters) Speeds.Assign(g, a);
        Check(monsters.Select(a => a.Speed).Distinct().Count() > 1, "個体差");
    }
}
