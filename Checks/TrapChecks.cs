namespace Resanagia;

internal static class TrapChecks
{
    const int X = 50210, Y = 50235, Z = -1;

    static void Check(bool ok, string reason)
    {
        if (!ok) throw new InvalidOperationException("探知と罠 / " + reason);
    }

    static Game Vault()
    {
        var g = new Game { Seed = 311, Year = 501 };
        var site = new Site { Id = g.Id(), Kind = SiteKind.Dungeon, X = X, Y = Y, MinZ = -2 };
        g.Sites.Add(site);
        for (int y = Y - 4; y <= Y + 4; y++)
            for (int x = X - 4; x <= X + 4; x++)
                for (int z = -2; z <= -1; z++)
                    g.Levels[Game.Index(x, y, z)] = new Tile { Terrain = Terrain.Floor, SiteId = site.Id };
        (g.Player.X, g.Player.Y, g.Player.Z, g.Player.Id) = (X, Y, Z, g.Id());
        return g;
    }

    public static void Run()
    {
        Generation();
        Discovery();
        Activation();
        Movement();
        Restore();
    }

    static void Generation()
    {
        var g = new Game { Seed = 78 };
        WorldGen.Generate(g);
        Society.Generate(g);
        var doors = g.Levels.Values.Where(t => t.SecretDoor).ToArray();
        var floor = g.Levels.Values.Where(t => t.Trap != null).ToArray();
        Check(doors.Length > 0 && doors.All(t => !t.Walkable && !t.Up && !t.Down && t.Trap == null),
            "発見前の隠し扉は壁");
        Check(floor.Length > 0 && floor.All(t => t.Terrain == Terrain.Floor && !t.Trap!.Found && t.Pillar == null),
            "階段や柱に床罠を仕掛けない");
        Check(g.Ground.Any(i => i is { Kind: Kind.Container, Z: < 0, Trap.Found: false } && i.Contents.Count > 0) &&
            g.Ground.All(i => i.Trap == null || !Markets.Unpaid(i)), "宝物入りの罠付き容器と安全な商品");
        Check(floor.Select(t => t.Trap!.Kind).Distinct().Count() == Enum.GetValues<TrapKind>().Length, "全種類を配置");
    }

    static void Discovery()
    {
        var g = Vault();
        var p = g.Player;
        var wall = g.At(X + 1, Y, Z);
        wall.Terrain = Terrain.Wall;
        wall.SecretDoor = true;
        var hidden = g.At(X + 2, Y, Z);
        hidden.Trap = new();
        var lower = g.At(X, Y, Z - 1);
        lower.Trap = new();
        var near = g.At(X - 1, Y, Z);
        near.Trap = new();
        var box = ItemDefinitions.Supply(g, "chest");
        box.Trap = new() { Kind = TrapKind.Stone };
        (box.X, box.Y, box.Z) = (X - 1, Y, Z);
        g.Ground.Add(box);
        Check(!Sim.Move(g, 1, 0) && !Traps.Nearby(g).Any(), "見えない罠を解除できない");
        int chance = Traps.Chance(g, near.Trap);
        p.Attributes[(int)Stat.器用] += 3;
        Check(Traps.Chance(g, near.Trap) > chance, "器用で解除率上昇");
        p.Attributes[(int)Stat.器用] -= 3;
        p.ActionUses["探知"] = 10000;
        Check(Traps.Chance(g, near.Trap) == 100 && Traps.Search(g) && wall.Terrain == Terrain.Door &&
            !wall.SecretDoor && wall.Walkable && near.Trap.Found && box.Trap.Found, "探知の熟練で扉と二つの罠を発見");
        Check(!hidden.Trap.Found && !lower.Trap.Found, "発見時に扉の向こうや別の階まで探知しない");
        Check(Traps.Search(g) && hidden.Trap.Found && Traps.Nearby(g).Count() == 2, "2歩先は発見しても解除不可");
        var floor = Traps.Nearby(g).Single(t => t.Box == null);
        Check(Traps.Disarm(g, floor) && near.Trap == null && box.Trap != null && !Traps.Disarm(g, floor),
            "同じマスにある別の罠は残す");
        var chest = Traps.Nearby(g).Single();
        Check(!Traps.Open(g, box) && Sim.Move(g, -1, 0) && Society.Pickup(g, box) && box.Trap != null,
            "隣から開けない。拾うだけなら発動しない");
        Check(Sim.Move(g, 1, 0) && !Traps.Disarm(g, chest), "移動前の古い対象指定を拒否");
        box.Trap!.Found = false;
        Check(Traps.Search(g) && Traps.Disarm(g, Traps.Nearby(g).Single()) && !Traps.Open(g, box),
            "手持ちの容器を探知して解除");
    }

    static void Activation()
    {
        foreach (var kind in Enum.GetValues<TrapKind>())
        {
            var g = Vault();
            var p = g.Player;
            var box = ItemDefinitions.Supply(g, "box");
            p.Bag.Add(box);
            box.Trap = new() { Kind = kind, Power = 8 };
            p.Weapon = new Item { Kind = Kind.Weapon, MaterialId = kind == TrapKind.Stone ? "marble" : "iron" };
            Check(Traps.Open(g, box) && !Traps.Open(g, box) && box.Trap == null && p.Bag.Contains(box) &&
                p.Hp.Sum() < p.MaxHp.Sum(), kind + " が一度だけ発動");
            switch (kind)
            {
                case TrapKind.Arrow: Check(p.Wounds.Single().Bleeding, "矢の切傷"); break;
                case TrapKind.Stone: Check(!p.Wounds.Single().Bleeding && p.Weapon.Durability < 100, "石による打撲と破損"); break;
                case TrapKind.Acid:
                    int after = p.Weapon.Durability;
                    Check(after < 100 && Discipline.Hazard(g, X, Y, Z) && Sim.Move(g, 0, 1) && Sim.Move(g, 0, -1) &&
                        p.Weapon.Durability < after, "残った腐食液に再接触");
                    g.Turn = 5;
                    Discipline.Tick(g);
                    Check(g.Fields.Count == 0, "腐食液の消失");
                    break;
                case TrapKind.PoisonDart: Check(p.NervePoison > 0, "神経毒"); break;
                case TrapKind.Firebolt: Check(g.Clouds.Any(c => c.Effect == "火炎"), "黒煙"); break;
                case TrapKind.Frostbolt: Check(g.Clouds.Any(c => c.Effect == "氷結"), "水蒸気"); break;
                case TrapKind.Lightning: Check(p.Wounds.Single().Name == "電撃痕", "電撃"); break;
                case TrapKind.Drain: Check(p.Mp < p.MaxMp, "魔力吸収"); break;
            }
        }
        var safe = Vault();
        safe.Player.Innate["魔法"] = 20;
        safe.At(X + 1, Y, Z).Trap = new() { Kind = TrapKind.Drain, Found = true };
        Check(Sim.Move(safe, 1, 0) && safe.Player.Mp == safe.Player.MaxMp && safe.Player.Wounds.Count == 0 &&
            safe.At(X + 1, Y, Z).Trap == null, "発見済みでも踏めば発動し、魔法耐性が有効");
        var fail = Vault();
        fail.Player.Attributes[(int)Stat.器用] = 1;
        fail.At(X + 1, Y, Z).Trap = new() { Found = true };
        fail.State = 1; // First roll is 69.
        Check(Traps.Disarm(fail, Traps.Nearby(fail).Single()) && fail.Player.Wounds.Count == 1 &&
            !Traps.Nearby(fail).Any() && Talents.Points(fail.Player, Talent.探知) > 0 &&
            Stats.Xp(fail.Player, Stat.器用) > 0, "解除失敗でも発動と経験が一回発生");
    }

    static void Movement()
    {
        var g = Vault();
        g.At(X + 1, Y, Z).Terrain = Terrain.Chasm;
        g.At(X + 1, Y, Z - 1).Trap = new() { Kind = TrapKind.Drain };
        Check(Sim.Move(g, 1, 0) && g.Player.Z == Z - 1 && g.Player.Mp < g.Player.MaxMp, "落下先の床罠");
        g = Vault();
        var foe = new Actor
        {
            Id = g.Id(),
            Role = Role.Monster,
            Wits = Intellect.人間並み,
            Hostile = true,
            X = X + 2,
            Y = Y,
            Z = Z,
            HomeX = X + 2,
            HomeY = Y,
            HomeZ = Z
        };
        g.Actors.Add(foe);
        g.At(X + 1, Y, Z).Trap = new() { Kind = TrapKind.Stone };
        Sim.Tick(g);
        Check(foe.Distance(X + 1, Y, Z) == 0 && foe.Wounds.Count == 1 &&
            g.At(X + 1, Y, Z).Trap == null && g.Player.Wounds.Count == 0, "追跡中の敵も床罠を踏む");
    }

    static void Restore()
    {
        var g = Vault();
        g.At(X, Y - 1, Z).Trap = new() { Kind = TrapKind.Lightning, Power = 12, Found = true };
        var wall = g.At(X + 1, Y, Z);
        wall.Terrain = Terrain.Rock;
        wall.SecretDoor = true;
        var box = ItemDefinitions.Supply(g, "chest");
        box.Trap = new() { Kind = TrapKind.Acid };
        g.Player.Bag.Add(box);
        string path = Path.Combine(Path.GetTempPath(), $"trap-{Guid.NewGuid():N}.lor");
        try
        {
            var file = new Store(path);
            file.Save(g);
            g = file.Load();
            Check(g.At(X + 1, Y, Z).SecretDoor && Traps.Nearby(g).Single().Trap is { Kind: TrapKind.Lightning, Power: 12 }
                && g.Player.Bag.Single().Trap is { Found: false, Kind: TrapKind.Acid }, "発見状態と仕掛けを保存");
        }
        finally { File.Delete(path); File.Delete(path + ".tmp"); }
    }
}
