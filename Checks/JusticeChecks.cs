namespace Resanagia;

internal static class JusticeChecks
{
    static void Check(bool ok, string detail)
    {
        if (!ok) throw new InvalidOperationException("集落襲撃 " + detail);
    }

    static Game Reload(Game g)
    {
        string path = Path.Combine(Path.GetTempPath(), $"resanagia-justice-{Guid.NewGuid():N}.lor");
        try
        {
            var file = new Store(path);
            file.Save(g);
            return file.Load();
        }
        finally
        {
            File.Delete(path);
            File.Delete(path + ".tmp");
        }
    }

    static Game District()
    {
        var g = new Game { Seed = 68, Year = 501 };
        g.Player.Id = g.Id();
        g.Player.Name = "襲撃者";
        (g.Player.X, g.Player.Y) = (50000, 50000);
        var ruler = new Ruler("トワ", "人間", 480, 550, 501);
        g.Nations.Add(new() { Id = g.Id(), Name = "東国", Sovereign = ruler });
        g.Nations.Add(new() { Id = g.Id(), Name = "西国", Sovereign = ruler with { Name = "ハク" } });
        for (int y = 49978; y <= 50022; y++)
            for (int x = 49972; x <= 50090; x++)
                g.Surface[Game.Index(x, y, 0)] = new() { Terrain = Terrain.Ground };
        void Town(string name, int x, int nation, SiteKind kind)
        {
            var s = new Site { Id = g.Id(), NationId = g.Nations[nation].Id, X = x, Y = 50000, Kind = kind, Name = name };
            g.Sites.Add(s);
            for (int i = x - 2; i <= x + 2; i++)
                for (int j = s.Y - 2; j <= s.Y + 2; j++)
                    g.At(i, j).SiteId = s.Id;
        }
        Town("故郷", 50000, 0, SiteKind.Village);
        Town("避難先", 50028, 0, SiteKind.Village);
        Town("王都", 50050, 0, SiteKind.Town);
        Town("遠い村", 50067, 0, SiteKind.Village);
        Town("隣国", 49988, 1, SiteKind.Town);
        g.Actors.Add(new() { Id = g.Id(), Name = "目撃者", Role = Role.Resident, SiteId = g.Sites[0].Id, X = 50002, Y = 50000 });
        return g;
    }

    internal static bool Sack(Game g, Site town)
    {
        var victim = g.Actors.First(a => a.SiteId == town.Id && a.Alive && a.Role == Role.Resident);
        Sim.ElementHit(g, g.Player, victim, 1, 20000, "物理", "襲撃");
        foreach (var guard in g.Actors.Where(a => a.SiteId == town.Id && a.Role == Role.Guard && a.Alive).ToArray())
            Sim.ElementHit(g, g.Player, guard, 1, 20000, "物理", "襲撃");
        return !victim.Alive && !town.IsTown;
    }

    static Actor Local(Game g, Role role, int dx)
    {
        var town = g.Sites[0];
        var a = new Actor
        {
            Id = g.Id(),
            Name = role.ToString(),
            Role = role,
            SiteId = town.Id,
            X = town.X + dx,
            HomeX = town.X + dx,
            Y = town.Y,
            HomeY = town.Y
        };
        g.Actors.Add(a);
        return a;
    }

    static void Mobilization()
    {
        var g = District();
        var victim = Local(g, Role.Merchant, 1);
        var first = Local(g, Role.Guard, -2);
        var last = Local(g, Role.Guard, -1);
        Sim.Provoke(g, victim);
        Check(g.Raids.Count == 0 && g.History.Count == 0 && g.Sites[0].IsTown, "挑発だけでは襲撃にならない");
        first.Sleep = last.Sleep = 1;
        Sim.ElementHit(g, g.Player, victim, 1, 100, "物理", "攻撃");
        Check(g.Raids.Single() == first.SiteId && g.Sites[0].IsTown && g.Actors[0].Flight == null &&
            Justice.Refuses(g, g.Actors[0]) && first.Sleep + last.Sleep == 0 &&
            first.Pursuit?.Hero == g.Player.Id && last.Pursuit?.Hero == g.Player.Id,
            "一人目で非番も出動、衛兵が残る間は避難を待つ");
        Sim.ElementHit(g, g.Player, first, 1, 100, "物理", "攻撃");
        Check(g.History.Count == 1 && g.Sites[0].IsTown, "二人目で同じ襲撃を重複記録しない");
        g = Reload(g);
        last = g.Actors[3];
        Check(g.Raids.Single() == last.SiteId && last.Hostile, "鎮圧中の保存");
        Flora.Apply(g, last, Essence.Sleep, 6, g.Player);
        Sim.SpendAction(g, 300);
        Check(g.Turn == 0 && !g.Sites[0].IsTown && g.Raids.Count == 0 && g.Actors[0].Flight != null &&
            last.Alive && last.Unconscious && last.Flight != null, "最後の衛兵が気絶した時点で避難、戦闘不能者も生存");

        g = District();
        first = Local(g, Role.Guard, -2);
        first.NervePoison = 3;
        var ally = Local(g, Role.Animal, -1);
        ally.Companion = true;
        Sim.ElementHit(g, ally, g.Actors[0], 1, 100, "物理", "仲間の攻撃");
        Check(!g.Sites[0].IsTown && first.Flight != null && ally.Flight == null, "仲間による殺害・麻痺中の衛兵");
    }

    static void Indirect()
    {
        // Every case is saved while the victim is still alive. Leave the settlement
        // before the delayed damage to check that affiliation, not location, decides.
        void Delayed(string reason, int turns, Action<Game, Actor> prepare, bool guilty = true)
        {
            var g = District();
            var victim = Local(g, Role.Resident, 1);
            victim.Paralysis = 12;
            victim.Hp[1] = 1;
            prepare(g, victim);
            Check(victim.Alive && g.Raids.Count == 0 && g.Sites[0].IsTown, reason + "・死亡前");
            g.Player.X -= 10;
            g = Reload(g);
            for (int i = 0; i < turns; i++) Sim.Tick(g);
            Check(!g.Actors[1].Alive && g.Sites[0].IsTown != guilty &&
                (g.Actors[0].Flight != null) == guilty, reason);
        }
        Delayed("深い切傷からの出血", 3, (g, a) =>
        {
            a.Hp[1] = 7;
            Sim.ElementHit(g, g.Player, a, 1, 6, "風切りの息", "切傷");
        });
        Delayed("炎上", 1, (g, a) => Flora.Apply(g, a, Essence.Ignite, 2, g.Player));
        Delayed("煙の吸入", 1, (g, a) =>
        {
            Sim.ElementHit(g, g.Player, a, 2, 1, "灼熱の息", "煤煙");
            g.EffectState = 3;
        });
        Delayed("贈った毒入りの食事", 1, (g, a) =>
        {
            g.Player.Bag.Add(new() { Kind = Kind.Food, Power = 5, Serving = new("魚", "毒魚", false, false, 2) });
            a.Hunger = 60;
            Check(Society.Gift(g, a) && a.Poison == 2, "贈り物の毒量");
        });
        Delayed("液溜まりの滞在効果", 2, (g, a) =>
        {
            var toxin = new Formula("pool", "毒溜まり", 500, a.SiteId, "", "",
                [new(Essence.Poison, 3, 100, Delivery.飛沫, Trigger.滞在)], "", false, true, 0, 4, 0, Shape.液溜まり, 4);
            Discipline.Place(g, toxin, 0, g.Player, a.X, a.Y, a.Z);
        });
        Delayed("発症までに時間がかかる毒", 6, (g, a) => Sim.AddPoison(a, 2, g.Player, delayed: true));
        Delayed("先に受けた自然毒を解毒した後に残った毒", 1, (g, a) =>
        {
            Sim.AddPoison(a, 3);
            Sim.AddPoison(a, 3, g.Player);
            Sim.Detox(a, 3);
        });
        Delayed("旅人の毒を解毒した後に残った自然毒", 1, (g, a) =>
        {
            Sim.AddPoison(a, 3, g.Player);
            Sim.AddPoison(a, 3);
            Sim.Detox(a, 3);
        }, guilty: false);
        Delayed("他の住民による毒殺", 1, (g, a) => Sim.AddPoison(a, 3, g.Actors[0]), guilty: false);
    }

    public static void Run()
    {
        Mobilization();
        Indirect();
        var g = District();
        var a = g.Actors[0];
        g.Actors.Add(new() { Id = g.Id(), Name = "犠牲者", Role = Role.Resident, SiteId = a.SiteId, X = 50001, Y = 50000 });
        Sim.ElementHit(g, g.Player, g.Actors[1], 1, 100, "物理", "襲撃");
        Check(!g.Sites[0].IsTown && a.Alive && a.Flight?.Destination == g.Sites[1].Id,
            "近い外国より国内の村を優先");
        for (int i = 0; i < 4; i++) Sim.Tick(g);
        Check(a.X > 50002 && g.Sites.All(s => s.Warning == null) && g.Couriers.Count == 0, "到着前に告発しない");
        g = Reload(g);
        a = g.Actors[0];
        Check(a.Flight?.News.Witness == a.Id, "避難中の人物を保存");
        for (int i = 0; i < 45 && a.Flight != null; i++) Sim.Tick(g);
        Check(a.Flight == null && a.SiteId == g.Sites[1].Id && g.At(a.X, a.Y).SiteId == a.SiteId &&
            Justice.Wanted(g, a.SiteId) && g.Sites.Count(s => s.Warning != null) == 1 &&
            g.Couriers.Count == 1 && g.Couriers[0].Due > g.Turn && g.Nations.All(n => n.Warrant == null),
            "到着した町だけに証言が伝わる");
        g = Reload(g);
        var p = g.Player;
        var refuge = g.Sites[1];
        var guard = new Actor { Id = g.Id(), Role = Role.Guard, SiteId = refuge.Id, Sleep = 1, X = refuge.X, Y = refuge.Y };
        var merchant = new Actor { Id = g.Id(), Role = Role.Merchant, SiteId = refuge.Id, X = refuge.X, Y = refuge.Y + 2 };
        g.Actors.AddRange([guard, merchant]);
        (p.X, p.Y) = (refuge.X + 3, refuge.Y + 2);
        Check(Sim.Move(g, -1, 0) && guard.Hostile && guard.Sleep == 0 && guard.Pursuit?.Hero == p.Id,
            "侵入による守備隊の応戦");
        p.X--;
        p.Gold = 300;
        var stock = ItemDefinitions.Supply(g, "torch");
        var own = ItemDefinitions.Supply(g, "torch");
        merchant.Bag.Add(stock);
        p.Bag.Add(own);
        Check(!Society.Buy(g, merchant, stock) && !Society.Sell(g, merchant, own) && p.Gold == 300 &&
            merchant.Bag.Contains(stock) && p.Bag.Contains(own), "売買を拒否");
        merchant.Shop = new();
        stock.ShopId = merchant.Id;
        merchant.Bag.Remove(stock);
        p.Bag.Add(stock);
        Check(!Society.Pay(g, merchant, stock) && stock.ShopId == merchant.Id, "棚の商品も購入不可");
        (p.X, p.Y) = (50000, 50000);
        g.Turn = g.Couriers.Single().Due;
        Justice.Tick(g);
        var party = g.Actors.Where(b => b.Quarry == p.Id).ToList();
        Check(g.Nations[0].Warrant?.Hero == p.Id && party.Count == 3 && party.All(b => b.Hostile) &&
            Justice.Wanted(g, g.Sites[2].Id) && !Justice.Wanted(g, g.Sites[3].Id), "君主が討伐隊を派遣");
        Sim.Tick(g);
        Check(party.Any(b => b.PassageAt > g.Turn), "討伐隊が距離に応じて遠征を開始");
        g.Turn = g.Couriers.Single().Due;
        Justice.Tick(g);
        Check(Justice.Wanted(g, g.Sites[3].Id) && !Justice.Wanted(g, g.Sites[4].Id), "国内にのみ手配が広まる");
        g = Reload(g);
        p = g.Player;
        party = g.Actors.Where(b => b.Quarry == p.Id).ToList();
        Check(party.Count == 3 && g.Nations[0].Warrant?.Hero == p.Id && Justice.Wanted(g, g.Sites[1].Id),
            "手配状況と遠征を保存");
        for (int i = 0; i < 36 && !party.Any(b => b.Distance(p) <= 1) && p.Alive; i++) Sim.Tick(g);
        Check(party.Any(b => b.Distance(p) == 1), "討伐隊が荒野まで迫る");
        int events = g.History.Count;
        Justice.Succession(g);
        Check(g.Sites.All(s => s.Warning == null) && g.Nations.All(n => n.Warrant == null) &&
            party.All(b => b.Quarry == 0 && !b.Hostile) && g.History.Count == events, "子孫に手配は引き継がない");

        g = District();
        a = g.Actors[0];
        Justice.Flee(g, g.Sites[0]);
        foreach (var s in g.Sites.Take(4)) s.Ruined = g.Year;
        Sim.Tick(g);
        Check(a.Flight?.Destination == g.Sites[4].Id, "国内に逃げ場がなくなれば外国に行く");
        a.Dead = true;
        for (int i = 0; i < 24; i++) Sim.Tick(g);
        Check(g.Couriers.Count == 0 && g.Sites.All(s => s.Warning == null), "死亡した証人は報告できない");
    }
}
