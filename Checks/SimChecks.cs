namespace Resanagia;

internal static class SimChecks
{
    static void Check(bool ok, string message)
    {
        if (!ok) throw new InvalidOperationException("Sim: " + message);
    }

    static Game Field()
    {
        var g = new Game();
        for (int y = 0; y < 64; y++)
            for (int x = 0; x < 64; x++) g.Surface[Game.Index(x, y, 0)] = new Tile();
        g.Player.X = g.Player.Y = 30;
        g.Player.Id = g.Id();
        return g;
    }

    public static void Run()
    {
        BodyAndTerrain();
        VerticalMotion();
        StairPursuit();
        DistantLife();
        SchedulesAndHunting();
        Encounter();
    }

    static void StairPursuit()
    {
        foreach (int dz in new[] { -1, 1 })
        {
            // Start at the far edge of a signed 64-bit world stratum. The
            // second set of stairs must be found from tracks after the first.
            var g = Field();
            int x = 98_411, y = 85_001, z = 98 * dz;
            var p = g.Player;
            (p.X, p.Y, p.Z) = (x, y, z);
            for (int i = 0; i <= 2; i++)
                for (int v = -2; v <= 2; v++)
                    for (int u = -5; u <= 5; u++)
                        g.Levels[Game.Index(x + u, y + v, z + i * dz)] = new Tile { SiteId = 7, Terrain = Terrain.Floor };
            void Stair(int xx, int zz)
            {
                var enter = g.At(xx, y, zz);
                var leave = g.At(xx, y, zz + dz);
                enter.Terrain = leave.Terrain = Terrain.Stairs;
                enter.Up = leave.Down = dz > 0;
                enter.Down = leave.Up = dz < 0;
            }
            Stair(x, z);
            Stair(x + 5, z + dz);
            g.At(x + 1, y, z + dz).Terrain = Terrain.Rock;
            var foe = new Actor { Id = g.Id(), Role = Role.Monster, Hostile = true, X = x - 5, Y = y, Z = z, HomeX = x - 5, HomeY = y, HomeZ = z };
            var hidden = new Actor { Id = g.Id(), Role = Role.Monster, Hostile = true, X = x + 4, Y = y, Z = z, HomeX = x + 4, HomeY = y, HomeZ = z };
            g.Actors.Add(foe); g.Actors.Add(hidden);
            g.At(x + 3, y, z).Terrain = Terrain.Wall;
            Check(Sim.Climb(g, dz) && foe.Pursuit != null && hidden.Pursuit == null, "階段を目撃した敵だけが反応する");
            Sim.Tick(g);
            for (int i = 0; i < 5; i++)
            {
                Check(Sim.Move(g, 1, i == 0 ? 1 : i == 4 ? -1 : 0), "次の階段へ移動");
                Sim.Tick(g);
            }
            Check(Sim.Climb(g, dz) && p.Z == 100 * dz && foe.Z == z + dz &&
                foe.Pursuit?.Z == z + dz, "岩に隠れて次の階段を使用");
            // An obstacle between stairs requires a detour. The player remains
            // on the destination, so the pursuer must land in an adjacent cell.
            bool intermediate = false;
            for (int i = 0; i < 12 && foe.Z != p.Z; i++)
            {
                int previous = foe.Z;
                Sim.Tick(g);
                intermediate |= foe.Z == z + dz;
                Check(Math.Abs(foe.Z - previous) <= 1 && g.At(foe.X, foe.Y, foe.Z).Walkable &&
                    hidden.Z == z && p.Hp.SequenceEqual(p.MaxHp), "壁、階、空きマスの判定");
            }
            Check(intermediate && foe.Distance(p) == 1, "足跡を追って二階分の階段を経由");
            Check(Sim.Temperature(g, p.X, p.Y, p.Z) is >= 0 and <= 36, "最上階と最深部の気温");
            // Teleport only the fixture hero, offering no clue where he went.
            (p.X, p.Y, p.Z) = (30, 30, 0);
            for (int i = 0; i < 45; i++) Sim.Tick(g);
            Check(foe.Z == z && foe.Pursuit == null && g.Tracks.Count == 0, "足跡の消失と持ち場への帰還");
        }
    }

    static void DistantLife()
    {
        Game g = Field();
        const int x = 76_543, y = 65_432;
        Actor Remote(Role role, int z, int offset = 0)
        {
            var a = new Actor { Id = g.Id(), Role = role, X = x + offset, HomeX = x + offset, Y = y, HomeY = y, Z = z, HomeZ = z };
            g.Levels[Game.Index(a.X, a.Y, z)] = new Tile { Terrain = Terrain.Floor, SiteId = 7 };
            g.Actors.Add(a);
            return a;
        }
        var sleeper = Remote(Role.Resident, 100);
        sleeper.Diet = Diet.Omnivore;
        sleeper.Hp[0] -= 4; sleeper.Mp -= 3; sleeper.Cooldown = 6;
        var prey = Remote(Role.Animal, -100);
        prey.Hunger = 20; prey.Diet = Diet.Herbivore;
        g.At(x, y, -100).Terrain = Terrain.Grass;
        var prisoner = Remote(Role.Captive, -49);
        prisoner.Poison = 2; prisoner.Torch = 2;
        var wolf = Remote(Role.Animal, 22);
        wolf.Hunger = 25; wolf.Diet = Diet.Carnivore;
        g.Levels[Game.Index(x + 1, y, 22)] = new Tile { Terrain = Terrain.Floor, SiteId = 7 };
        var rabbit = Remote(Role.Animal, 22, 2);
        rabbit.Diet = Diet.Herbivore;
        g.Minute = 22 * 60;
        Sim.Tick(g);
        Check(prey.Hunger > 20 && g.Regrows.ContainsKey(Game.Index(x, y, -100)) &&
            !g.Regrows.ContainsKey(Game.Index(x, y, 100)), "別階で採食と再生");
        Check(wolf.Distance(rabbit) == 1 && wolf.Z == 22, "別階で獲物まで歩く");
        for (int i = 0; i < 3; i++) Sim.Tick(g);
        Check(prisoner.Hp[1] == prisoner.MaxHp[1] - 4 && prisoner.Poison == 0 && prisoner.Torch == 0, "別階での毒と松明");
        Check(sleeper.Hunger == 99 && sleeper.Mp == sleeper.MaxMp && sleeper.Hp[0] == sleeper.MaxHp[0] - 3 &&
            sleeper.Cooldown == 2 && sleeper.Sleep > 0, "別階での睡眠、回復、代謝");
        Check(g.Messages.Count == 0, "見えない階の行動を通知しない");
    }

    static void VerticalMotion()
    {
        var g = Field();
        Actor p = g.Player;
        Tile Place(int x, int y, int z, Terrain terrain = Terrain.Floor)
        {
            var tile = new Tile { Terrain = terrain, Height = z * 4, SiteId = 1 };
            if (z == 0) g.Surface[Game.Index(x, y, 0)] = tile;
            else g.Levels[Game.Index(x, y, z)] = tile;
            return tile;
        }
        Place(30, 30, 0, Terrain.Stairs).Down = true;
        var landing = Place(30, 30, -1, Terrain.Stairs);
        Check(!Sim.Climb(g, 1) && !Sim.Climb(g, -1) && p.Z == 0, "階段の方向と接続");
        landing.Up = true;
        var guard = new Actor { Id = g.Id(), Role = Role.Guard, X = 30, Y = 30, Z = -1, HomeZ = -1 };
        g.Actors.Add(guard);
        Check(!Sim.Climb(g, -1) && p.Z == 0, "踊り場の満員時に重ならない");
        Sim.Attack(g, guard);
        Check(!guard.Hostile && !Sim.Magic(g, guard, 100) && guard.Alive && !Sim.CanSee(g, 30, 30, -1), "階をまたいで攻撃できない");
        Place(31, 30, -1);
        Check(Sim.Climb(g, -1) && p.Z == -1 && p.X == 31 && guard.X == 30, "塞がれた階段の脇に移動");
        g.Actors.Clear();
        Check(Sim.Move(g, -1, 0) && Sim.Climb(g, 1) && p.Z == 0 && p.Hp.Sum() == p.MaxHp.Sum(), "階段の往復");
        var ally = new Actor { Id = g.Id(), Role = Role.Recruit, X = 30, Y = 31, Companion = true };
        g.Actors.Add(ally);
        var foe = new Actor { Id = g.Id(), Role = Role.Monster, X = 31, Y = 30, Hostile = true, Attack = 999, Alert = 4 };
        g.Actors.Add(foe);
        Check(Sim.Climb(g, -1) && p.Z == -1 && ally.Z == -1 && ally.Distance(p) == 1, "近くの仲間が階段を追従");
        Check(Sim.Radius(g) == 4 && Sim.Temperature(g, p.X, p.Y) == 13, "地下の光と気温");
        Sim.Tick(g);
        Check(p.Hp.Sum() == p.MaxHp.Sum() && ally.Hp.Sum() == ally.MaxHp.Sum() && foe.Alert == 3 &&
            foe.Distance(30, 30, 0) == 0, "別階の敵は階段まで移動、攻撃は届かない");
        g.Actors.Remove(foe);
        Check(Sim.Climb(g, 1) && p.Z == 0 && ally.Z == 0, "地表へ帰還");
        g.Actors.Clear();
        Place(31, 30, 0, Terrain.Cliff);
        Place(31, 30, -1, Terrain.Chasm);
        Place(31, 30, -2);
        Check(Sim.Move(g, 1, 0) && p.Z == -2 && p.Hp[1] == p.MaxHp[1] - 6 &&
            p.Hp[4] + p.Hp[5] == p.MaxHp[4] + p.MaxHp[5] - 12, "崖と吹き抜けの連続落下");
        p.X = 30; p.Z = 0;
        CreatureDefinitions.Playable.Single(r => r.Type.Name == "フェアリー").Type.Apply(p);
        int hp = p.Hp.Sum();
        Check(Sim.Move(g, 1, 0) && p.Z == -2 && p.Hp.Sum() == hp, "飛行種の着地");
        p.X = 30; p.Z = 0;
        CreatureDefinitions.Playable.Single(r => r.Type.Name == "人間").Type.Apply(p);
        p.Hp[1] = 1;
        var keepsake = new Item { Id = g.Id(), Identified = true };
        p.Bag.Add(keepsake);
        Check(Sim.Move(g, 1, 0) && !p.Alive && g.Ground.Single(i => i.Kind != Kind.Corpse) == keepsake &&
            g.Ground.Single(i => i.Kind == Kind.Corpse).Z == -2 &&
            keepsake.Z == -2 && keepsake.X == 31 && keepsake.Y == 30, "落下先に遺品が残る");
    }

    static void BodyAndTerrain()
    {
        var g = Field();
        var p = g.Player;
        int hit = Sim.Accuracy(p), dodge = Sim.Evasion(p);
        p.Hp[2] = 0;
        Check(p.Alive && Sim.Accuracy(p) < hit && Sim.Evasion(p) == dodge, "腕の負傷");
        g.At(30, 30).Height = 7;
        Check(Sim.Move(g, 1, 0) && p.Hp[1] < p.MaxHp[1] && Sim.Evasion(p) < dodge, "落下と脚の負傷");
        g.At(30, 30).Terrain = Terrain.Stairs;
        int hp = p.Hp.Sum();
        Check(Sim.Move(g, -1, 0) && Sim.Move(g, 1, 0) && p.Hp.Sum() == hp, "階段");
        g.At(32, 30).Terrain = Terrain.Wall;
        Check(Sim.CanSee(g, 32, 30) && !Sim.CanSee(g, 33, 30) && !Sim.Move(g, 1, 0), "壁による遮蔽");
        g.Minute = 23 * 60;
        Check(Sim.Radius(g) == 4, "夜の視界");
        p.Torch = 1;
        Check(Sim.Radius(g) > 4, "松明");
        Sim.Sleep(g, 2);
        Check(g.Minute == 60 && g.Day == 1 && g.Turn == 24 && p.Hp.Sum() > hp && p.Torch == 0, "睡眠と日付");
        p.Hunger = 30;
        g.At(p.X, p.Y).Terrain = Terrain.Berry;
        Check(Sim.Forage(g) && p.Hunger > 30 && !Sim.Forage(g), "採取と再生待ち");
        g.At(p.X, p.Y).Biome = Biome.Alpine;
        g.At(p.X, p.Y).Height = 20;
        hp = p.Hp[1];
        for (int j = 0; j < 20; j++) Sim.Tick(g);
        Check(p.Exposure > 0 && p.Hp[1] < hp, "低体温症");
        p.Hp[1] = 1;
        p.Poison = 1;
        Sim.Tick(g);
        Check(p.Dead && !p.Alive, "胴の致死傷");
        Check(!new Actor { Hp = [0, 1, 1, 1, 1, 1] }.Alive, "頭の致死傷");
    }

    static void SchedulesAndHunting()
    {
        Game g = Field();
        g.Minute = 23 * 60;
        var town = new Site { Id = g.Id(), X = 30, Y = 30, Kind = SiteKind.Town };
        g.Sites.Add(town);
        Actor Person(Role role, int x, int y)
        {
            var a = new Actor { Id = g.Id(), Role = role, SiteId = town.Id, X = x, HomeX = x, Y = y, HomeY = y };
            g.Actors.Add(a);
            return a;
        }
        var resident = Person(Role.Resident, 31, 30);
        var day = Person(Role.Guard, 35, 29);
        var night = Person(Role.Guard, 35, 31);
        night.NightShift = true;
        Sim.Tick(g);
        Check(day.Sleep > 0 && night.Sleep == 0 && resident.Sleep > 0, "夜警の交代");
        Sim.Attack(g, resident);
        Check(day.Hostile && night.Hostile && resident.Hostile, "警鐘");
        g.Actors.Clear();
        var animal = Person(Role.Animal, 31, 30);
        animal.Diet = Diet.Herbivore;
        animal.Hunger = 25;
        g.At(31, 30).Terrain = Terrain.Grass;
        Sim.Tick(g);
        Check(animal.Hunger > 25, "草食");
        animal.Diet = Diet.Carnivore;
        animal.Hunger = 10;
        Sim.Sleep(g, 5);
        Check(animal.Hostile && g.Turn < 62 && g.Player.Hp.Sum() < g.Player.MaxHp.Sum(), "睡眠中の襲撃");
    }

    static void Encounter()
    {
        var g = new Game { Seed = 20261224 };
        WorldGen.Generate(g);
        Society.Generate(g);
        Sim.Spawn(g);
        Society.SeedRumors(g);
        Check(Sim.Enemies.Length == CreatureDefinitions.Monsters.Length + 3 && Sim.Enemies.Length >= 30 && Sim.Wildlife.Length == BiomeData.All.Length && Sim.Wildlife.Length >= 10 &&
            Sim.Wildlife.All(row => row.Length is >= 10 and <= 15 && row.DistinctBy(s => s.Glyph).Count() == row.Length), "生物目録");
        var animals = g.Actors.Where(a => a.Role == Role.Animal).Select(a => a.Species).ToHashSet();
        Check(animals.Count >= 100 && animals.SetEquals(Sim.Wildlife.SelectMany(row => row).Select(d => d.Name)),
            "動物の分布");
        var uniques = g.Actors.Where(a => a.Role is Role.Beast or Role.Giant or Role.Demon).ToList();
        Check(uniques.Count(a => a.Role == Role.Beast) == BiomeData.All.Length && uniques.Any(a => a.Role == Role.Giant) &&
            uniques.Any(a => a.Role == Role.Demon) && uniques.All(a => a.Skills.Count is 2 or 3 &&
                a.Resist.Length > 0 && a.Anatomy?.Length > 6 && a.Anatomy.Length == a.Hp.Length), "固有の生物");
        var dragon = g.Actors.Single(a => a.Role == Role.Boss);
        var lair = g.Sites.Single(s => s.Kind == SiteKind.Lair);
        Check(dragon.Glyph == 'D' && dragon.SiteId == lair.Id && dragon.Z == lair.MinZ &&
            dragon.Z < 0 && g.At(dragon.X, dragon.Y, dragon.Z).SiteId == lair.Id, "竜の住処の最深部");
        Check(uniques.Where(a => a.Role != Role.Beast).All(a => a.Z < 0 && a.Z == g.Site(a.SiteId)?.MinZ), "悪魔と巨人は洞窟の最深部");
        Check(g.Actors.Where(a => a.Alive).All(a => g.At(a.X, a.Y, a.Z) is
        { Walkable: true, Up: false, Down: false }), "生物を階段、穴、壁に配置しない");
        Check(g.Actors.Where(a => a.Alive).GroupBy(a => (a.X, a.Y, a.Z)).All(group => group.Count() == 1),
            "同じ階の配置重複");

        // Isolate the encounter from incidental wildlife. Armor and all elemental
        // resistances together must still fail to stop the dragon's opening breath.
        g.Actors = [dragon];
        g.State = 83;
        Actor p = g.Player;
        p.Id = g.Id();
        var near = g.Cells(lair, dragon.Z).First(c => dragon.Distance(c.X, c.Y) == 1 &&
            c.Tile.Walkable && c.Tile.Terrain != Terrain.Lava);
        p.X = near.X; p.Y = near.Y; p.Z = dragon.Z;
        p.Armor = new Item { Kind = Kind.Armor, Power = 40 };
        p.Resist = "物理 火炎 毒 氷雪 魔法";
        p.SpellRanks["火矢"] = 10;
        Sim.Tick(g);
        Check(p.MaxHp.Sum() - p.Hp.Sum() is >= 7 and <= 11 && p.Hp.Where((h, i) => h != p.MaxHp[i]).Count() == 1, "耐性無視");
        for (int i = 0; i < 50 && dragon.Alive; i++)
        {
            Check(p.Alive, "火矢の術者が生存");
            Sim.Heal(p, 20);
            p.Mp = p.MaxMp;
            int before = p.Mp;
            Check(Sim.Cast(g, dragon) && p.Mp == before - 4, "魔法攻撃");
            if (dragon.Alive) Sim.Tick(g);
        }
        Check(g.Won && !dragon.Alive && p.Bag.Count(i => i.Kind == Kind.Blood) == 1 &&
            g.Rumors.Single(r => r.ActorId == dragon.Id).Obsolete, "竜の認定と勝利報酬");
        long turn = g.Turn;
        Sim.Tick(g);
        Check(g.Turn == turn + 1, "勝利後の時間進行");
    }
}
