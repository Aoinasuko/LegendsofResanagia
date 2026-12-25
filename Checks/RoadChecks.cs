namespace Resanagia;

internal static class RoadChecks
{
    static void Check(bool pass, string reason)
    {
        if (!pass) throw new InvalidOperationException("街道 / " + reason);
    }

    public static void Run()
    {
        var g = new Game { Seed = 1 };
        WorldGen.Generate(g);
        Society.Generate(g);
        Check(g.Ways.Any(w => w.Year > 1 && w.Year < 500) && g.Ways.All(w => w.Points.Count > 1 &&
            w.Year >= Math.Max(g.Site(w.A)!.Founded, g.Site(w.B)!.Founded) &&
            g.History.Any(h => h.Year == w.Year && h.Text.Contains(w.Name))), "街道と開通年");
        var signs = g.Ground.Where(i => i.Kind == Kind.Sign && i.Inscription.Length > 0).ToList();
        Check(signs.Any(s => s.Name == "道端の落書き") && signs.Any(s => s.Inscription.Split("街道】").Length > 2), "落書きと分岐路");
        var camp = g.Camps.First(c => c.NationId != 0);
        Check(g.Nations.First(n => n.Id == camp.NationId).Ruined <= camp.Year &&
            g.At(camp.X, camp.Y).BandId == camp.Id, "亡国と根城");
        var party = g.Caravans.First();
        var way = g.Ways[party.Way];
        var merchant = g.Actors.Single(a => a.Id == party.MerchantId);
        var guard = g.Actors.Single(a => a.Id == party.GuardId);
        var horse = g.Actors.Single(a => a.Id == party.HorseId);
        Check(merchant.Role == Role.Merchant && guard.Alive && horse.Role == Role.Animal && horse.Bag.Count > 0, "隊商の三者");
        var p = g.Player;
        p.Id = g.Id();
        (p.X, p.Y) = (merchant.X + 1, merchant.Y);
        Check(Roads.Discuss(g, merchant) && g.Site(way.A)!.Discovered && g.Site(way.B)!.Discovered, "道案内");
        var carried = merchant.Bag[0];
        p.Gold = 500;
        Check(Society.Buy(g, merchant, carried) && p.Bag.Contains(carried), "路上での購入");
        var cargo = merchant.Bag.Concat(horse.Bag).ToArray();
        var origin = g.Site(way.A)!;
        (p.X, p.Y) = (origin.X, origin.Y);

        // Ensure no combat interrupts this particular route.
        var robbers = g.Actors.Where(a => a.BandId == camp.Id).ToList();
        g.Actors.RemoveAll(a => a.BandId != 0 || a.CaravanId != 0 && a.CaravanId != party.Id);
        g.Caravans.RemoveAll(c => c != party);
        var nextStock = g.Actors.Where(a => a.SiteId == way.B && Markets.Fixed(a))
            .SelectMany(a => Markets.Stock(g, a)).ToHashSet();
        // Ruins can force the first caravan to choose a longer road. Allow one
        // end-to-end trip at the caravan's pace, including the stop for directions.
        int pace = Math.Min(Sim.Speed(merchant), Math.Min(Sim.Speed(guard), Sim.Speed(horse)));
        long budget = party.RestUntil - g.Turn + (way.Length * 100L + pace - 1) / pace;
        for (int i = 0; i < budget && party.Visits == 0; i++)
        {
            p.Hunger = 100;
            Sim.Tick(g);
        }
        var destination = g.Site(way.B)!;
        Check(party.Visits == 1 && merchant.Alive && guard.Alive && horse.Alive &&
            merchant.Distance(destination.X, destination.Y, 0) <= 5 &&
            guard.Distance(merchant) <= 5 && horse.Distance(merchant) <= 5, "店へ旅した");
        Check(cargo.Any(i => i.ShopId != 0 && g.Ground.Contains(i)) &&
            merchant.Bag.Concat(horse.Bag).Any(nextStock.Contains), "両方向の現物流通");

        // Drop a resident's weapon on the road, then let the camp patrol take it home.
        g.Actors = robbers;
        g.Caravans.Clear();
        var robber = robbers[0];
        Check(robbers.All(Family.Adult) && Family.Adult(merchant) && Family.Adult(guard), "部隊の成人年齢");
        (robber.X, robber.Y) = (camp.WatchX, camp.WatchY);
        var victim = new Actor { Id = g.Id(), Name = "行人", Role = Role.Resident, X = camp.WatchX + 1, Y = camp.WatchY };
        var gear = g.Catalog.First(i => i.Kind == Kind.Weapon).MakeCopy(g.Id(), true);
        victim.Weapon = gear;
        g.Actors.Add(victim);
        int prior = victim.Hp.Sum();
        for (int j = 0; j < 12 && victim.Hp.Sum() == prior; j++) Sim.Tick(g);
        Check(victim.Hp.Sum() < prior, "通行人への襲撃");
        if (victim.Alive) { victim.Dead = true; Society.OnDeath(g, victim); }
        Check(g.Ground.Contains(gear), "遺品");
        for (int j = 0; j < 60 && !camp.Spoils.Contains(gear); j++) Sim.Tick(g);
        Check(camp.Spoils.Contains(gear) && !g.Ground.Contains(gear) && gear.Stolen, "略奪品を隠した");
        (p.X, p.Y) = (camp.X, camp.Y);
        Check(!Roads.Destroy(g, camp), "守備中の旗");
        foreach (var a in robbers) a.Dead = true;
        Check(Roads.Destroy(g, camp) && camp.Destroyed && g.Ground.Single(i => i.Id == gear.Id) == gear, "根城と遺品回収");
        g.Turn = 288;
        Roads.Tick(g);
        Check(!g.Actors.Any(a => a.BandId == camp.Id && a.Alive), "根城の復活防止");

        // During succession the old adventurer is no longer active, but a
        // nearby patrol can still find the equipment left by the dead.
        var other = g.Camps.First(c => !c.Destroyed);
        var patrol = g.Actors.First(a => a.BandId == other.Id && a.Alive);
        var heirloom = g.Catalog.First(i => i.Kind == Kind.Armor).MakeCopy(g.Id(), true);
        p.Armor = heirloom;
        (p.X, p.Y) = (other.X, other.Y);
        p.Dead = true;
        Society.OnDeath(g, p);
        Check(g.Ground.Contains(heirloom) && patrol.Distance(p) <= 8, "旅人の遺品");
        g.Year++;
        Roads.Year(g);
        Check(other.Spoils.Contains(heirloom) && !g.Ground.Contains(heirloom), "世代交代中の遺品");
    }
}
