namespace Resanagia;

internal static class ElementChecks
{
    static void Check(bool ok, string reason)
    {
        if (!ok) throw new InvalidOperationException("属性と傷 / " + reason);
    }

    static Game Field()
    {
        var g = new Game { EffectState = 31 };
        g.Player.X = g.Player.Y = 10;
        g.Player.Id = g.Id();
        for (int x = 5; x <= 15; x++)
            for (int y = 5; y <= 15; y++)
                g.Surface[Game.Index(x, y, 0)] = new Tile();
        return g;
    }

    public static void Run()
    {
        Check(ElementData.Names.Length == 9 && ElementData.Mutations.Count == 112, "定義数");
        for (int stage = -20; stage <= 20; stage++)
            Check(Sim.Scale(100, stage) == 100 - stage * 5, "耐性の段階");
        var g = Field();
        var p = g.Player;
        p.Innate["物理"] = -2;
        p.Armor = new Item
        {
            Kind = Kind.Armor,
            BaseId = "armor",
            Affixes =
            [new(AffixKind.Resist, "物理", 4), new(AffixKind.Resist, "物理", 6), new(AffixKind.Resist, "物理", 2, Whole: true)]
        };
        Check(Sim.Resistance(p, 1, "物理") == 10 && Sim.Resistance(p, 0, "物理") == 0, "重複と全身");
        Sim.ElementHit(g, null, p, 1, 20, "物理", "棍棒");
        Sim.ElementHit(g, null, p, 1, 12, "風切りの息", "矢");
        Check(p.Wounds.Count == 2 && !p.Wounds[0].Bleeding && p.Wounds[1].Bleeding && p.Hp[1] == 24, "打撲と切傷");
        for (int i = 0; i < 3; i++) Sim.Tick(g);
        Check(p.Wounds.Count == 2 && p.Wounds[1].Loss == 7 && p.Hp[1] == 23, "出血");
        p.CareWound = p.Wounds[1];
        Sim.Heal(p, 2);
        Check(p.Wounds[0].Loss == 10 && p.Wounds[1].Loss == 1 && !p.Wounds[1].Bleeding, "個別止血");
        Sim.ElementHit(g, null, p, 2, 5, "物理", "打撃");
        p.CareSlot = 1;
        Sim.Heal(p, 10);
        Check(p.Hp[1] == p.MaxHp[1] && p.Wounds.Single().Slot == 2, "部位ごとの治療");
        Sim.Heal(p, 10);
        Check(p.Hp.SequenceEqual(p.MaxHp) && p.Wounds.Count == 0, "全身治療");
        p.Innate["魔法"] = 20;
        Sim.ElementHit(g, null, p, 1, 12, "歪みの呪い", "混沌");
        Check(p.Hp[1] == 40 && p.Mutations.Count == 0, "魔法耐性");
        Sim.ElementHit(g, null, p, 1, 12, "混沌", "混沌");
        Check(p.Mutations.Count == 1 && g.Messages.Any(s => s.StartsWith("[変異]あなたの体は")), "混沌変異");
        Sim.Drink(g, new Item { Effect = "変異" });
        Check(p.Mutations.Distinct().Count() == 2, "変異薬");

        g = Field();
        p = g.Player;
        var dry = ItemDefinitions.Supply(g, "healBook");
        var sacred = ItemDefinitions.Supply(g, "healing");
        sacred.Rarity = Rarity.Unique;
        var drink = ItemDefinitions.Supply(g, "healing");
        p.Bag.AddRange([new Item { Kind = Kind.Container, Waterproof = true, Contents = [dry] }, sacred, drink]);
        g.At(10, 10).Biome = Biome.Alpine;
        Sim.ElementHit(g, null, p, 2, 8, "凍傷の息", "凍傷");
        Check(g.Clouds.Single().Frozen && drink.Effect == "水" && dry.Effect == "治癒" && sacred.Effect == "治癒", "氷と耐水");
        Check(p.Wounds.Single().Permanent && p.Hp[2] == 12, "凍傷");
        Sim.NaturalHeal(p);
        Check(p.Hp[2] == 12, "自然治癒不可");
        Sim.Heal(p, 8);
        g.At(10, 10).Biome = Biome.Grass;
        Sim.Tick(g);
        Check(p.Hp[2] == 20 && !g.Clouds.Single().Frozen && Sim.CloudAt(g, 10, 10, 0) == "氷霧", "薬による治癒と蒸発");

        g = Field();
        p = g.Player;
        p.Weapon = new Item { Kind = Kind.Weapon, MaterialId = "oak", Rarity = Rarity.Unique };
        Sim.ElementHit(g, null, p, 1, 10, "火炎", "火柱");
        Check(p.Weapon.Durability == 100 && p.Burning > 0 && Sim.CloudAt(g, 11, 10, 0) == "黒煙", "燃焼と唯一品の保護");
        Sim.Tick(g);
        Check(p.Hp[1] == 28, "継続する炎");
        Sim.Drink(g, new Item { Effect = "水" });
        Check(p.Burning == 0, "消火");
        p.Poison = 12;
        Sim.Detox(p, 7);
        Check(p.Poison == 5, "毒が残る");
        Sim.Detox(p, 99);
        g.EffectState = 31;
        Sim.ElementHit(g, null, p, 1, 0, "眠れる毒煙", "毒煙");
        Check(p.Onset > 0 && p.Poison == 0 && !Sim.Statuses(p).Contains("毒"), "遅効性");
        Sim.Ward(p, 12);
        for (int i = 0; i < 6; i++) Sim.Tick(g);
        Check(p.Poison > 0 && g.Clouds.Count == 0, "遅れて発症");
        g = Field();
        p = g.Player;
        var b = new Actor { Id = g.Id(), Role = Role.Monster, X = 12, Y = 10 };
        var dryNeighbor = new Actor { Id = g.Id(), Role = Role.Monster, X = 10, Y = 11 };
        g.Actors.AddRange([b, dryNeighbor]);
        for (int x = 10; x <= 12; x++) g.At(x, 10).Terrain = Terrain.Water;
        Sim.ElementHit(g, null, p, 1, 10, "電撃", "雷");
        Check(b.Hp[1] < b.MaxHp[1] && dryNeighbor.Hp[1] == dryNeighbor.MaxHp[1], "通電の範囲");
        g.EffectState = 31;
        Sim.ElementHit(g, null, b, 0, 4, "石化の視線", "魔眼");
        Check(Sim.Immobilized(b), "石化");
        Sim.ElementHit(g, null, dryNeighbor, 1, 5, "神聖", "聖光");
        Check(dryNeighbor.Hp[1] == 32 && dryNeighbor.Wounds.Any(w => w.Name == "火傷"), "聖光の追加火傷");
    }
}
