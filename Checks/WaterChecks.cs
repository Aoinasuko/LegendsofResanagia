namespace Resanagia;

internal static class WaterChecks
{
    const int X = 81_789, Y = 78_111;

    static void Check(bool ok, string why)
    {
        if (!ok) throw new InvalidOperationException("Water: " + why);
    }

    static Game Shore()
    {
        Game g = new() { Seed = 161 };
        g.Player.Id = g.Id();
        g.Player.X = X;
        g.Player.Y = Y;
        g.Sites.Add(new Site { Id = g.Id(), Kind = SiteKind.Village, X = X, Y = Y });
        void Place(int offset, Terrain kind, int depth = 0)
        {
            g.Surface[Game.Index(X + offset, Y, 0)] = new Tile
            {
                Terrain = kind,
                Depth = depth,
                Biome = kind == Terrain.Sea ? Biome.Ocean : Biome.Grass
            };
        }
        Place(-2, Terrain.Bridge);
        Place(-1, Terrain.Water);
        Place(0, Terrain.Ground);
        Place(1, Terrain.Water, 4);
        Place(2, Terrain.Water, 2);
        Place(3, Terrain.Sea, 100);
        Place(4, Terrain.Ground);
        return g;
    }

    public static void Run()
    {
        var g = Shore();
        var p = g.Player;
        int hp = p.Hp[1];
        Check(Sim.Move(g, 1, 0) && p.Z == -3 && p.Hp[1] == hp, "川に転落");
        Sim.Tick(g);
        Check(p.Air == Sim.MaxAir - 1 && !Sim.ToggleBoat(g) && !p.Boat, "水中での呼吸と乗船禁止");
        Check(Sim.Climb(g, -1) && p.Z == -4 && !Sim.Climb(g, -1), "川底");
        Check(!Sim.Move(g, 1, 0) && !Sim.Move(g, -1, 0), "浅い川底と岸の下に入れない");
        Sim.Tick(g);
        string path = Path.Combine(Path.GetTempPath(), $"resanagia-water-{Guid.NewGuid():N}.lor");
        try
        {
            var file = new Store(path);
            file.Save(g);
            g = file.Load();
            p = g.Player;
            Check(p.Air == Sim.MaxAir - 2 && p.Z == -4 && g.At(p.X, p.Y, p.Z).Aquatic, "潜水中の再開");
        }
        finally { File.Delete(path); File.Delete(path + ".tmp"); }
        Check(Sim.Climb(g, 1) && Sim.Climb(g, 1) && Sim.Move(g, 1, 0) && p.Z == -2, "水中を横に泳ぐ");
        Check(Sim.Climb(g, 1) && Sim.Climb(g, 1) && p.Z == 0 && p.Air == Sim.MaxAir, "浮上して息を吸う");
        Check(Sim.ToggleBoat(g) && Sim.Move(g, 1, 0) && p.Z == 0 && !Sim.Climb(g, -1), "筏で深い海を渡る");
        Check(g.Inside(p.X, p.Y, -100) && g.At(p.X, p.Y, -100).Aquatic && !g.Inside(p.X, p.Y, -101), "水深の下限");
        Check(Sim.Move(g, 1, 0) && !g.At(p.X, p.Y).Aquatic && Sim.Move(g, -1, 0) && p.Z == 0, "上陸して再出航");
        Check(Sim.ToggleBoat(g) && Sim.Climb(g, -1) && p.Z == -1, "海へ潜る");
        p.Bag.Add(new Item { Id = g.Id(), Name = "旅の剣" });
        for (int i = 1; i < Sim.MaxAir; i++) Sim.Tick(g);
        Check(p.Air == 1 && p.Hp[1] == hp, "息が尽きる直前");
        Sim.Tick(g);
        Check(p.Air == 0 && p.Hp[1] == hp - 5, "溺水による胴の負傷");
        for (int i = 0; i < 10 && p.Alive; i++) Sim.Tick(g);
        Check(!p.Alive && g.Ground.Single(i => i.Kind != Kind.Corpse).Z == -1 &&
            g.Ground.Single(i => i.Kind == Kind.Corpse).Z == -1, "溺死して遺品と死体がその水深に残る");

        g = Shore();
        Check(Sim.Move(g, -1, 0) && Sim.Move(g, -1, 0) && g.Player.Z == 0, "浅い水たまりと橋");
        g.Player.X = X;
        CreatureDefinitions.Playable.Single(r => r.Type.Name == "フェアリー").Type.Apply(g.Player);
        Check(Sim.Move(g, 1, 0) && g.Player.Z == 0, "飛行種は水面を移動できる");
        Check(Sim.Climb(g, -1), "飛行種も潜水できる");
        Sim.Tick(g);
        Check(Talents.Breath(g.Player) == 9 && g.Player.Air == 8 && Talents.Points(g.Player, Talent.水泳) == 1, "飛行種も耐久に応じた息を消費し、水泳が上達する");

        g = Shore();
        var diver = new Actor { Id = g.Id(), Role = Role.Captive, X = X + 1, Y = Y, Z = -2 };
        var fish = new Actor { Id = g.Id(), Role = Role.Captive, X = X + 3, Y = Y, Z = -1, Marine = true };
        g.Actors.AddRange([diver, fish]);
        Check(Sim.Move(g, 1, 0) && g.Player.Z == -1 && !Sim.Climb(g, -1), "潜水中の相手をすり抜けない");
        Check(Sim.Climb(g, 1) && Sim.Move(g, -1, 0), "岸へ戻る");
        for (int i = 0; i < Sim.MaxAir; i++) Sim.Tick(g);
        Check(diver.Air == 0 && diver.Hp[1] == diver.MaxHp[1] - 5 &&
              fish.Air == Sim.MaxAir && fish.Hp[1] == fish.MaxHp[1], "他の階でも呼吸が進み海の生き物は溺れない");
    }
}
