using System.Text.Json;

namespace Resanagia;

internal static class ItemLevelChecks
{
    static void Check(bool pass, string message)
    {
        if (!pass) throw new InvalidOperationException($"アイテムレベル / {message}");
    }

    public static void Run()
    {
        var g = new Game { Seed = 6 };
        WorldGen.Generate(g);
        Society.Generate(g);
        Sim.Spawn(g);
        var material = MaterialDefinitions.All["dragonScale"];
        foreach (string id in new[] { "sword", "mail" })
        {
            var def = ItemDefinitions.All[id];
            var item = def.Create(g, material);
            item.Power = Society.GearPower(def, material, 2);
            item.Affixes = [new(AffixKind.Stat, "器用", 2), new(AffixKind.Stat, "魅力", -1)];
            var basic = item.MakeCopy(g.Id(), true);
            var wearer = new Actor();
            Gear.Set(wearer, Gear.Slot(item), item);
            int power = item.Power;
            int offense = Society.Attack(wearer), defense = Society.Defense(wearer);
            ItemLevels.Apply(item, 999);
            ItemLevels.Apply(item, 200);
            Check(item.Level == 200 && basic.Level == 1 && item.Power == power + (id == "sword" ? 20 : 13) &&
                basic.Power == power && basic.Affixes[0].Value == 2, "同じ原型・材質の性能と複製元の不変性");
            Check(id == "sword" ? Society.Attack(wearer) > offense : Society.Defense(wearer) > defense, "攻防への反映");
            Check(Stats.Equipment(wearer, Stat.器用) == 6 && Stats.Equipment(wearer, Stat.魅力) == -1 &&
                Stats.Equipment(wearer, id == "sword" ? Stat.筋力 : Stat.耐久) == 5, "装備固有の補正と付与効果");
            item.Identified = false;
            Check(Gear.Details(item) == "", "未鑑定");
            item.Identified = true;
            Check(Gear.Details(item).Contains("Lv補正"), "鑑定後");
            item.Durability = 0;
            Check(Stats.All.All(stat => Stats.Equipment(wearer, stat) == 0), "破損");
            ItemLevels.Apply(item, -1);
            Check(item.Level == 1 && item.Power == basic.Power && item.Affixes.SequenceEqual(basic.Affixes), "下限と重複防止");
        }

        Check(g.Actors.Single(a => a.Role == Role.Boss).Level == 50 &&
            ItemDefinitions.Supply(g, "immortal").Level == 50, "竜と不老不死の血");
        var townsfolk = g.Actors.Where(a => g.Site(a.SiteId)?.IsTown == true && a.Role is
            Role.Resident or Role.Guard or Role.Merchant or Role.Recruit).ToList();
        var monsters = g.Actors.Where(a => a.Role == Role.Monster && a.Z < 0 && a.Weapon != null).ToList();
        Check(townsfolk.Count > 0 && monsters.Count > 0 && monsters.Max(a => a.Level) > monsters.Min(a => a.Level),
            "町の住民と地下の敵");
        foreach (var npc in townsfolk.Concat(monsters))
            Check(npc.Level is >= 1 and <= 200 && npc.Weapon?.Level == npc.Level &&
                npc.Armor?.Level == npc.Level && Gear.Slot(npc.Armor) == WearSlot.Body, "本人と装備のレベル");
        Check(g.Actors.Where(a => a.Role == Role.Animal).All(a => !Gear.Equipped(a).Any()), "野生動物の装備");
        Check(g.Catalog.All(i => i.Level == 1) &&
            g.Ground.Any(i => i.DiscoveryId != 0 && i.Kind == Kind.Armor && i.Level > 1) &&
            g.Ground.Any(i => i.Rarity == Rarity.Unique && i.Level > 1) &&
            g.Ground.Any(i => i.Contents.Any(child => child.Level > 1)), "工房、地域技術、唯一品、宝箱");
        var foe = monsters.MaxBy(a => a.Level)!;
        var sword = foe.Weapon!;
        var options = new JsonSerializerOptions { IncludeFields = true, IgnoreReadOnlyProperties = true };
        var saved = JsonSerializer.Deserialize<Actor>(JsonSerializer.Serialize(foe, options), options)!;
        Check(saved.Level == foe.Level && saved.Weapon?.Level == sword.Level && saved.Weapon.Power == sword.Power &&
            saved.Weapon.Affixes.SequenceEqual(sword.Affixes), "保存による補正の重複防止");
        foe.Dead = true;
        Society.OnDeath(g, foe);
        Check(foe.Weapon == null && g.Ground.Single(i => i.Id == sword.Id) == sword &&
            sword.Level == foe.Level, "撃破時の装備移動");
    }
}
