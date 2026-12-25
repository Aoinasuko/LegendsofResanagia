namespace Resanagia;

internal static class MaterialChecks
{
    static void Check(bool ok, string reason)
    {
        if (!ok) throw new InvalidOperationException("材質 / " + reason);
    }

    static Item Gear(string id, Kind kind, int durability = 100)
    {
        var m = MaterialDefinitions.All[id];
        return new Item
        {
            Kind = kind,
            MaterialId = id,
            Material = m.Name,
            Power = 3,
            Identified = true,
            Durability = durability,
            Name = m.Name + (kind == Kind.Weapon ? "の剣" : "の鎧"),
            Effect = kind == Kind.Weapon ? "攻撃" : "防御"
        };
    }

    static Game Field()
    {
        var g = new Game();
        g.Player.X = g.Player.Y = 10;
        g.Player.Id = g.Id();
        for (int x = 10; x <= 12; x++) g.Surface[Game.Index(x, 10, 0)] = new Tile();
        return g;
    }

    public static void Run()
    {
        var all = MaterialDefinitions.All;
        foreach (var group in new[] { "wood", "cloth", "hide", "stone", "gem", "metal" })
            Check(all.Values.Count(m => m.Group == group) >= 10, $"{group}の材質が不足");
        Check(all["dragonScale"].Name == "竜鱗" && all["dragonScale"].Kana == "ドラゴンスケイル", "竜鱗の表記");
        var g = Field();
        var p = g.Player;
        p.Weapon = Gear("oak", Kind.Weapon);
        p.Armor = Gear("cotton", Kind.Armor, 35);
        p.Armor.Identified = false;
        Check(!Society.Describe(p.Armor).Contains("燃える"), "未鑑定品の弱点は伏せる");
        p.Armor.Identified = true;
        Check(Society.Insulation(p) == 6 + all["cotton"].Insulation &&
            Society.Describe(p.Armor).Contains("燃える"), "鑑定後の性質と防具の断熱");
        p.Bag.Add(Gear("oak", Kind.Weapon));
        g.At(10, 10).Terrain = Terrain.Lava;
        Sim.Tick(g);
        Check(p.Weapon.Durability == 60 && p.Armor.Durability == 0 && p.Bag[0].Durability == 100,
            "溶岩は装備中の可燃物だけを焼く");
        Check(Society.Defense(p) == 0 && Society.Insulation(p) == 0 && Society.Describe(p.Armor).Contains("破損"),
            "破損時は防御も断熱も失う");
        var broken = p.Armor;
        Check(Society.Unequip(g, broken) && !Society.Use(g, broken), "壊れた防具は再装備不可");

        g = Field();
        p = g.Player;
        var enemy = new Actor { Role = Role.Monster, X = 11, Y = 10, Id = g.Id(), Hostile = true };
        g.Actors.Add(enemy);
        p.Weapon = Gear("obsidian", Kind.Weapon, 5);
        p.Armor = Gear("ruby", Kind.Armor);
        enemy.Armor = Gear("granite", Kind.Armor);
        Sim.Attack(g, enemy); // Seed state 1 hits and rolls the maximum damage bonus.
        Check(p.Weapon.Durability == 0 && Society.Attack(p) == 0 &&
            enemy.Armor.Durability == 92 && p.Armor.Durability == 100, "強打で武器と相手の防具が割れる");
        enemy.Armor = Gear("wool", Kind.Armor);
        enemy.Weapon = Gear("steel", Kind.Weapon);
        Check(Sim.Magic(g, enemy, 5) && enemy.Armor.Durability == 90 && enemy.Weapon.Durability == 100,
            "火矢で羊毛は燃え、鋼は燃えない");
        p.Weapon = Gear("iron", Kind.Weapon);
        p.Armor = Gear("leather", Kind.Armor);
        void CastAtPlayer(string skill)
        {
            enemy.Cooldown = 0;
            enemy.Skills = [skill];
            g.State = 48; // Cast the only skill on this turn.
            Sim.Tick(g);
        }
        CastAtPlayer("革を蝕む霧");
        Check(p.Armor.Durability is >= 40 and <= 75 && p.Armor.Durability == p.Weapon.Durability, "金属と革の腐食");
        p.Weapon = Gear("oak", Kind.Weapon);
        p.Armor = Gear("diamond", Kind.Armor);
        CastAtPlayer("灼熱の息");
        Check(p.Weapon.Durability is >= 70 and <= 82 && p.Armor.Durability == 100, "灼熱の息による燃焼");
        int remaining = p.Weapon.Durability;
        CastAtPlayer("地響き");
        Check(p.Weapon.Durability == remaining && p.Armor.Durability is >= 76 and <= 88, "地響きによるひび割れ");
        g.Actors.Clear();
        p.Weapon = Gear("dragonScale", Kind.Weapon);
        p.Armor = Gear("diamond", Kind.Armor);
        g.At(10, 10).Height = 7;
        Check(Sim.Move(g, 1, 0) && p.Armor.Durability == 80 && p.Weapon.Durability == 100, "落下による破損");
    }
}
