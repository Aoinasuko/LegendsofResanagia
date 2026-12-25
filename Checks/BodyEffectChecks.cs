namespace Resanagia;

internal static class BodyEffectChecks
{
    static void Check(bool ok, string why)
    {
        if (!ok) throw new InvalidOperationException($"身体と品物の効能 / {why}");
    }

    static Game Field()
    {
        var g = new Game { Seed = 87, Year = 501 };
        g.Sites.Add(new Site { Id = g.Id(), Kind = SiteKind.Ruin, X = 40, Y = 40 });
        (g.Player.Id, g.Player.Name, g.Player.Species, g.Player.X, g.Player.Y) = (g.Id(), "検査役", "人間", 40, 40);
        for (int x = 36; x <= 48; x++) g.Surface[Game.Index(x, 40, 0)] = new Tile { Terrain = Terrain.Floor };
        return g;
    }

    static Actor TestAnimal(Game g, string species, int x)
    {
        Actor a = new() { Id = g.Id(), X = x, Y = 40, Species = species, Name = species, Role = Role.Animal };
        g.Actors.Add(a);
        return a;
    }

    public static void Run()
    {
        var defs = SharedEffects.Pool.Where(e => e is >= Essence.ShatterGear and <= Essence.ManaShield)
            .Select(SharedEffects.Of).ToArray();
        Check(defs.Length == 50 && defs.Select(d => d.Name).Distinct().Count() == 50, "50種の定義と表示名");
        foreach (var id in new[] { Essence.InstantDeath, Essence.DeathClock, Essence.EraseSpecies })
            Check(SharedEffects.Of(id) is { Risk: 5, Pool: 30 } && SharedEffects.Admitted(id, 29) &&
                !SharedEffects.Admitted(id, 30), "極端な効能の抽選境界");
        Lethal();
        Timers();
        Wounds();
        GearEffects();
        Supplies();
        Resources();
    }

    static void Lethal()
    {
        var g = Field();
        var spirit = TestAnimal(g, "火のスピリット", 41);
        var dragon = TestAnimal(g, "ドラゴン", 42);
        dragon.HasVitality = false;
        Flora.Apply(g, spirit, Essence.DeathClock, 3);
        Flora.Apply(g, dragon, Essence.DeathClock, 3);
        Check(spirit.BodyClock == null && dragon.BodyClock?.Doom == 3, "肉体は全体HPの有無と独立");
        BodyEffects.Tick(g, dragon);
        Flora.Apply(g, dragon, Essence.DeathClock, 6);
        Check(dragon.BodyClock?.Doom == 2 && Sim.Statuses(dragon).Contains("死の宣告2"), "再宣告で猶予を延ばさない");
        Flora.Apply(g, dragon, Essence.BreakCurse, 1);
        Check(dragon.Alive && dragon.BodyClock == null, "解呪");
        Flora.Apply(g, dragon, Essence.DeathClock, 2, g.Player);
        BodyEffects.Tick(g, dragon);
        Check(dragon.Alive, "期限前は生存");
        BodyEffects.Tick(g, dragon);
        Check(dragon.Dead && g.Ground.Count(i => i.Kind == Kind.Corpse) == 1, "期限で死亡し通常の遺体を生成");
        spirit.Innate["魔法"] = 20;
        Flora.Apply(g, spirit, Essence.InstantDeath, 3, magic: true);
        Check(spirit.Alive, "魔法耐性で即死回避");
        Flora.Apply(g, spirit, Essence.InstantDeath, 3);
        Check(spirit.Dead, "即死は無形の敵にも作用");

        g = Field();
        const int seed = -206;
        string race = BodyEffects.Species(seed);
        g.Player.Species = "別の種族";
        var center = TestAnimal(g, race, 41);
        var edge = TestAnimal(g, race, 44);
        var far = TestAnimal(g, race, 45);
        var ward = TestAnimal(g, race, 43);
        ward.Innate["混沌"] = 20;
        var below = TestAnimal(g, race, 42);
        below.Z = -1;
        var item = ItemDefinitions.Supply(g, "torch");
        edge.Bag.Add(item);
        Flora.Apply(g, center, Essence.EraseSpecies, 5, seed: seed);
        Check(center.Dead && edge.Dead && ward.Alive && far.Alive && below.Alive && g.Player.Alive &&
            g.Ground.SequenceEqual([item]) && item.X == edge.X, "種族・距離・階・個別耐性を判定し遺品だけを残す");
    }

    static void Timers()
    {
        var g = Field();
        var p = g.Player;
        p.Flies = true;
        p.Innate["魔法"] = 2;
        void Apply(Essence id) => BodyEffects.Apply(g, p, id, 3, null, false, 7);
        Apply(Essence.Haste); Apply(Essence.Haste); Apply(Essence.Wither); Apply(Essence.Vertigo);
        Apply(Essence.ManaShield); Apply(Essence.StillBlood); Apply(Essence.Fever);
        Check(Sim.Speed(p) == 130 && !Sim.CanFly(p) && Stats.Value(p, Stat.筋力) == 5 &&
            p.Innate["魔法"] == 12 && p.Mp == 10, "一時補正が二重適用されない");
        p.Hp[2]--;
        Sim.NaturalHeal(p);
        Check(p.Hp[2] < p.MaxHp[2], "再生封じ");
        p.MutationSpeed += 7;
        p.Innate["魔法"]++;
        var path = Path.Combine(Path.GetTempPath(), $"body-effects-{Guid.NewGuid():N}.lor");
        try
        {
            var file = new Store(path);
            file.Save(g);
            g = file.Load();
            p = g.Player;
        }
        finally { File.Delete(path); File.Delete(path + ".tmp"); }
        for (int t = 0; t < 3; t++) BodyEffects.Tick(g, p);
        Check(Sim.Speed(p) == 107 && Sim.CanFly(p) && p.Innate["魔法"] == 3 && Stats.Value(p, Stat.筋力) == 10 &&
            p.Hp[0] == p.MaxHp[0] - 1, "保存後も時間と期限を復元し、別の成長は残す");
        g.At(40, 40, 0).Terrain = Terrain.Water;
        BodyEffects.Tick(g, p);
        Check(p.BodyClock == null, "水で熱病を解除");
        Apply(Essence.Haste); Apply(Essence.ManaShield); Apply(Essence.Dispel);
        Check(p.BodyClock == null && Sim.Speed(p) == 107 && p.Innate["魔法"] == 3, "補正の即時解除");
    }

    static void Wounds()
    {
        var g = Field();
        var p = g.Player;
        void Apply(Essence id) => BodyEffects.Apply(g, p, id, 5, null, false, 12);
        Sim.BodyHit(g, null, p, 1, 2, "検査");
        Apply(Essence.Lacerate);
        Check(p.Wounds.Single().Bleeding && p.Hp[1] == 33, "傷を広げて出血");
        Apply(Essence.Staunch);
        Check(!p.Wounds.Single().Bleeding && p.Hp[1] == 33, "止血は傷を残す");
        Apply(Essence.DeepScar);
        Apply(Essence.ShareWounds);
        Check(p.Wounds.All(w => w.Permanent) && p.Hp[1] == 38 && p.Wounds.Sum(w => w.Loss) == 7, "傷の性質と総量を保ち移す");
        Apply(Essence.InstantHeal);
        Check(p.Hp.SequenceEqual(p.MaxHp) && p.VitalLoss == 0 && p.Wounds.Count == 0, "全快");
        Sim.BodyHit(g, null, p, 0, 20, "検査");
        Apply(Essence.LastBreath); BodyEffects.Tick(g, p);
        Check(p.Hp[0] == p.MaxHp[0] && p.VitalLoss == 40 && p.BodyClock == null, "命綱は一度限り");
        Apply(Essence.Knockout);
        Check(p.VitalLoss > 42 && p.Hp[0] == 24, "頭の打撲と全体への衝撃");
        Apply(Essence.VitalSurge);
        Check(p.VitalLoss == 0 && p.Hp[0] == 24, "全体HPだけを回復");
        Apply(Essence.Petrify);
        Check(p.Stone == 5, "石化");
        Apply(Essence.PurgeStone);
        Check(p.Stone == 0 && p.Protection == 5, "石解き");
    }

    static void GearEffects()
    {
        var g = Field();
        var p = g.Player;
        void Apply(Essence id) => BodyEffects.Apply(g, p, id, 5, null, false, 7);
        var sword = p.Weapon = ItemDefinitions.All["sword"].Create(g, MaterialDefinitions.All["iron"]);
        sword.Affixes = [new(AffixKind.Bonus, "攻撃", -3)];
        var template = sword.MakeCopy(g.Id(), true);
        Apply(Essence.InvertAffix);
        Check(sword.Affixes[0].Value == 3 && template.Affixes[0].Value == -3, "呪印反転は原型に及ばない");
        Apply(Essence.StripRune);
        Check(sword.Affixes.Length == 0, "付与除去");
        Apply(Essence.Reforge);
        Check(sword.Affixes.Length is 2 or 3, "元のレアリティで再抽選");
        Apply(Essence.HoneBlade);
        Check(sword.Level == 6 && sword.Durability == 95, "耐久を使って研ぐ");
        Apply(Essence.ShatterGear);
        Check(sword.Durability == 0, "破損");
        p.Armor = new Item { Kind = Kind.Armor, Affixes = [new(AffixKind.Resist, "氷結", 2)] };
        Apply(Essence.MendGear);
        Apply(Essence.TemperArmor);
        Check(sword.Durability == 10 && p.Armor.Durability == 90 && Society.Resistance(p, -1, "氷結") == 2, "耐久移植と全身耐性");
        p.Armor.Rarity = Rarity.Unique;
        Apply(Essence.Disarm);
        Check(p.Weapon == null && g.Ground.Contains(sword), "武器を落とす");
        Apply(Essence.ShatterGear);
        Check(p.Armor.Durability == 90, "唯一品保護");
        Check(Society.Pickup(g, sword), "落とした武器を拾える");
        sword.Durability = 0;
        Apply(Essence.Salvage);
        Check(p.Bag.Single().MaterialId == "iron" && !p.Bag.Contains(sword), "壊れた武具を素材化");
    }

    static void Supplies()
    {
        var g = Field();
        var p = g.Player;
        void Apply(Essence id) => BodyEffects.Apply(g, p, id, 4, null, false, 20);
        var full = new Item { Id = g.Id(), Kind = Kind.Wand, Charges = 8, MaxCharges = 8 };
        var empty = new Item { Id = g.Id(), Kind = Kind.Wand, MaxCharges = 3 };
        p.Bag.AddRange([full, empty]);
        Apply(Essence.RechargeWand);
        Check(full.Charges == 5 && empty.Charges == 3, "杖の共鳴");
        Apply(Essence.ManaSiphon);
        Check(full.Charges == 8 && p.Mp == 17, "杖への魔力漏出");
        Apply(Essence.DrainWand);
        Check(full.Charges + empty.Charges == 11 - p.Paralysis && p.Paralysis > 0, "放電した分の感電");
        var box = ItemDefinitions.Supply(g, "box");
        box.Waterproof = false;
        var vial = new Item { Id = g.Id(), Kind = Kind.Potion, Power = 8 };
        var safe = vial.MakeCopy(g.Id(), true);
        box.Contents.Add(safe);
        var meal = ItemDefinitions.Supply(g, "rations");
        var scroll = new Item { Kind = Kind.Scroll, Id = g.Id(), Name = "写本" };
        var unpaid = new Item { Kind = Kind.Book, ShopId = 73, Id = g.Id() };
        p.Bag.AddRange([box, vial, meal, scroll, unpaid]);
        ItemKnowledge.Learn(g, scroll);
        Apply(Essence.Appraise);
        Check(scroll.Identified && !vial.Identified, "名前を覚えた品のみ鑑定");
        Apply(Essence.SealBag); Apply(Essence.Dilute); Apply(Essence.BlankPage); Apply(Essence.SpoilFood);
        Check(box.Waterproof && safe.Power == 8 && vial.Power == 4 && meal.Serving?.Poison >= 4 &&
            scroll.Effect == "白紙" && unpaid.Effect == "", "防水・希釈・腐敗と白紙化、未払い保護");
        Apply(Essence.ScatterPack);
        Check(p.Bag.Contains(unpaid) && g.Ground.Count == 2, "荷こぼれ");
        Apply(Essence.Fletching); Apply(Essence.Fletching);
        Check(g.Ground.Count(i => i.Kind == Kind.Arrow) == 2 && g.Ground[^1].MaterialId == g.Ground[^2].MaterialId, "矢の材質を固定");
    }

    static void Resources()
    {
        var g = Field();
        var p = g.Player;
        var source = TestAnimal(g, "狼", 41);
        void Apply(Essence id) => BodyEffects.Apply(g, p, id, 4, source, false, 12);
        source.VitalLoss = 12;
        Apply(Essence.LifeDrain);
        Check(source.VitalLoss == 4 && p.VitalLoss == 8 && p.Wounds.Count == 0, "全体HPを移す");
        p.SpellStocks["治癒"] = 2;
        Apply(Essence.BloodPrice);
        Check(p.SpellStocks["治癒"] == 6 && p.VitalLoss == 20, "血の写本");
        Apply(Essence.ManaBurn);
        Check(p.Mp == 12 && p.Hp[1] == 36, "魔力暴発");
        source.Mp = 0;
        p.Torch = 20;
        Apply(Essence.SnuffLight);
        Check(source.Mp == 2 && p.Torch == 0, "灯火の変換");
        p.Hunger = 50;
        Sim.AddPoison(p, 7, delayed: true);
        Apply(Essence.ToxicBloom);
        Check(p.Poison == 7 && p.NervePoison == 4, "遅効毒の覚醒");
        Apply(Essence.NullPoison);
        Check(p.Poison == 0 && p.NervePoison == 4 && p.Hunger == 57, "麻痺毒は消化しない");
        source.Sleep = p.Drowsy = 8;
        Apply(Essence.Awaken);
        Check(source.Sleep == 0 && p.Drowsy == 0, "周囲の目覚め");
        Apply(Essence.TrainTalent);
        int points = p.ActionUses.Values.Sum();
        Apply(Essence.Amnesia);
        Check(points > 0 && p.ActionUses.Values.Sum() < points, "技能訓練と健忘");
        p.Attributes[(int)Stat.知力] = 5;
        Apply(Essence.Growth);
        Check(Stats.Xp(p, Stat.知力) >= 12, "最低能力の育成");
    }
}
