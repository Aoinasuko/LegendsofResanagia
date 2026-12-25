namespace Resanagia;

internal static class EquipmentChecks
{
    static void Check(bool pass, string reason)
    {
        if (!pass) throw new InvalidOperationException("装備 / " + reason);
    }

    static Item NewItem(Game g, string id)
    {
        ItemDef def = ItemDefinitions.All[id];
        var item = def.Create(g, def.Materials.First());
        g.Player.Bag.Add(item);
        return item;
    }

    static void Enchantments()
    {
        Game g = new() { Seed = 4 };
        var item = NewItem(g, "sword");
        int[] min = [2, 3, 4, 6, 8, 10], max = [3, 5, 6, 8, 10, 10];
        var negative = new HashSet<bool>();
        var statPools = new HashSet<(bool Special, bool Negative)>();
        foreach (var rarity in Enum.GetValues<Rarity>())
        {
            item.Rarity = rarity;
            HashSet<int> totals = [];
            for (int i = 0; i < 120; i++)
            {
                item.Id = g.Id();
                Gear.Enchant(g, item);
                var normal = item.Affixes.Where(f => !f.Special).ToArray();
                var unique = item.Affixes.Where(f => f.Special).ToArray();
                int rank = (int)rarity;
                foreach (var effect in item.Affixes.Where(f => f.Kind == AffixKind.Stat))
                {
                    int size = Math.Abs(effect.Value);
                    Check(effect.Special ? size is >= 4 and <= 6 : size is 1 or 2, "六能力の補正幅");
                    statPools.Add((effect.Special, effect.Value < 0));
                }
                totals.Add(normal.Length);
                Check(normal.Length >= min[rank] && normal.Length <= max[rank], "通常効果数");
                Check(rarity == Rarity.Unique ? unique.Length is >= 1 and <= 3 : unique.Length == 0, "専用効果数");
                foreach (var pool in item.Affixes.GroupBy(f => f.Special))
                {
                    Check(pool.Any(f => f.Value > 0), "正の効果なし");
                    if (pool.Any(f => f.Value < 0)) negative.Add(pool.Key);
                }
                Check(item.Affixes.GroupBy(f => (f.Kind, f.Target)).All(effects =>
                    effects.All(f => f.Value > 0) || effects.All(f => f.Value < 0)), "逆符号の重複");
            }
            Check(totals.Count == max[(int)rarity] - min[(int)rarity] + 1, "付与個数の抽選");
        }
        Check(negative.Count == 2 && g.State == 1, "負の効果と乱数の独立");
        Check(statPools.Count == 4, "通常・専用の両方に能力の上昇と低下");
        var helmet = NewItem(g, "helmet");
        helmet.Affixes =
        [
            new(AffixKind.Resist, "火炎", 2), new(AffixKind.Resist, "火炎", 3),
            new(AffixKind.Resist, "火炎", 1, Whole: true), new(AffixKind.Bonus, "速度", -3)
        ];
        Check(Society.Equip(g, helmet) && Society.Resistance(g.Player, 0, "火炎") == 6 &&
            Society.Resistance(g.Player, 1, "火炎") == 1 && Society.ResistanceOf(helmet, "火炎") == 6, "全身と部位");
        Check(Gear.Details(helmet).Split("火炎").Length == 2 && Society.Bonus(g.Player, "速度") == -3, "表示の合算");
        helmet.Durability = 0;
        Check(Society.Resistance(g.Player, 0, "火炎") == 0 && Society.Bonus(g.Player, "速度") == 0, "破損後の付与効果");
    }

    public static void Run()
    {
        Enchantments();
        var g = new Game { Seed = 234 };
        var p = g.Player;
        p.Id = g.Id(); p.X = p.Y = 30; p.Precision = 100;
        g.Sites.Add(new Site { Id = g.Id(), X = 30, Y = 30, Kind = SiteKind.Village });
        for (int x = 30; x < 43; x++) g.Surface[Game.Index(x, 30, 0)] = new Tile();
        var target = new Actor
        {
            Id = g.Id(),
            Role = Role.Monster,
            Species = "巨人",
            Name = "試練の巨人",
            Hostile = true,
            X = 31,
            Y = 30,
            Hp = [500, 500, 500, 500, 500, 500],
            MaxHp = [500, 500, 500, 500, 500, 500]
        };
        g.Actors.Add(target);
        Item sword = NewItem(g, "sword"), mace = NewItem(g, "mace"), bow = NewItem(g, "bow"),
            shield = NewItem(g, "shield"), great = NewItem(g, "greatsword");
        Check(Society.Use(g, sword) && Society.Equip(g, mace, WearSlot.OffHand), "二刀流");
        Check(Society.Covers(p, sword, 3) && !Society.Covers(p, sword, 2) &&
            Society.Covers(p, mace, 2) && !Society.Covers(p, mace, 3), "右手と左手の局所効果");
        Check(!Society.Use(g, great) && !Society.Use(g, bow) && !Society.Use(g, shield) &&
            p.Weapon == sword && !p.Bag.Contains(mace), "両手武器や盾と二刀流の競合");
        Sim.Attack(g, target);
        Check(p.WeaponUses["sword"] == 1 && p.WeaponUses["mace"] == 1 &&
            target.Wounds.Any(w => w.Name == "打撲") && target.Wounds.Any(w => w.Name == "切傷"), "二刀の別攻撃と傷");
        for (int n = 1; n < Society.UsesPerLevel; n++) Sim.Attack(g, target);
        Check(Society.WeaponLevel(p, "sword") == 2 && Society.WeaponLevel(p, "mace") == 2 &&
            Society.WeaponLevel(p, "dagger") == 1, "技能の分離");
        for (int n = 0; n < 900; n++) Society.Practice(g, p, sword);
        Check(Society.WeaponLevel(p, "sword") == 99 && Society.SkillAccuracy(99) > Society.SkillAccuracy(1) &&
            Society.SkillDamage(99) > Society.SkillDamage(1), "武器技能と上限");
        Check(Society.Unequip(g, mace) && Society.Use(g, shield) && !Society.Use(g, bow) &&
            !Society.Equip(g, great, WearSlot.OffHand) && !Society.Equip(g, mace, WearSlot.OffHand), "左手の制約");
        Check(Society.Unequip(g, shield) && Society.Use(g, great) && !Society.Use(g, shield) &&
            Society.Use(g, bow) && !Society.Use(g, shield), "両手から盾への制約");
        Check(Society.Covers(p, bow, 2) && Society.Covers(p, bow, 3), "両手武器の局所効果");
        var bundle = Arrows.Make(g, 0);
        p.Bag.Add(bundle); p.QuiverId = bundle.Id;
        target.X = 38;
        g.At(34, 30).Terrain = Terrain.Wall;
        Check(!Sim.Shoot(g, target) && !p.WeaponUses.ContainsKey("bow"), "弓の遮蔽");
        g.At(34, 30).Terrain = Terrain.Floor;
        var bystander = new Actor { Id = g.Id(), Role = Role.Resident, X = 34, Y = 30 };
        g.Actors.Add(bystander);
        Check(!Sim.ShotClear(g, target), "射線上の住人");
        g.Actors.Remove(bystander);
        bow.Durability = 0;
        Check(!Sim.ShotClear(g, target) && Gear.Details(bow).Contains("射程"), "壊れた弓の確認");
        bow.Durability = 100;
        bow.Affixes = [new(AffixKind.Slayer, "巨人", 35, true), new(AffixKind.Burst, "火炎", 10, true, Chance: 100)];
        int before = target.Hp.Sum();
        Check(Sim.Shoot(g, target) && p.WeaponUses["bow"] == 1 && before - target.Hp.Sum() >= 40 &&
            g.Messages.Any(s => s.Contains("火柱")), "弓と特効・追加発動");
        Check(Society.Unequip(g, bow) && Society.Use(g, shield), "盾を再装備");
        foreach (string id in new[] { "helmet", "armor", "bracer", "greaves", "boots", "ringGuard", "signet", "amulet" })
            Check(Society.Use(g, NewItem(g, id)), id);
        Check(Society.Equipped(p).Count() == 9 && Society.Use(g, NewItem(g, "collar")) &&
            Society.Equipped(p).Count() == 9 && p.Bag.Any(i => i.BaseId == "amulet"), "全身の防具、指輪二つと首輪一つ");
        var pet = new Actor { Id = g.Id(), Role = Role.Animal, X = 31, Y = 30, Companion = true };
        g.Actors.Add(pet);
        Item barding = NewItem(g, "barding");
        Check(!Society.Use(g, barding) && Society.Equip(g, barding, pet: pet) &&
            Society.Defense(pet) > 0 && Society.Unequip(g, barding, pet), "ペットの鎧");

        string path = Path.Combine(Path.GetTempPath(), $"resanagia-gear-{Guid.NewGuid():N}.lor");
        try
        {
            var file = new Store(path);
            file.Save(g);
            var copy = file.Load().Player;
            Check(Society.WeaponLevel(copy, "sword") == 99 && Society.Equipped(copy).Count() == 9 &&
                copy.Bag.Single(i => i.Id == bow.Id).Affixes.SequenceEqual(bow.Affixes), "保存と復元");
        }
        finally { File.Delete(path); File.Delete(path + ".tmp"); }

        while (Society.StackCount(p) < 27) NewItem(g, "hat");
        Check(!Society.Unequip(g, shield) && Gear.At(p, WearSlot.Shield) == shield, "満杯時の取り外しを拒否");
        Item hat = p.Bag.First(i => i.BaseId == "hat");
        Check(Society.Use(g, hat) && Society.StackCount(p) == 27, "満杯時の交換を許可");
        var wornIds = Society.Equipped(p).Select(i => i.Id).ToArray();
        Society.OnDeath(g, p);
        Check(!Society.Equipped(p).Any() && wornIds.All(id => g.Ground.Count(i => i.Id == id) == 1), "遺品の重複防止");
    }
}
