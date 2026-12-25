using System.Text.Json;
using System.Xml.Linq;

namespace Resanagia;

internal static class FloraChecks
{
    static void Check(bool ok, string reason)
    {
        if (!ok) throw new InvalidOperationException("植物 / " + reason);
    }

    static Game Field(int seed)
    {
        var g = new Game { Seed = seed, Year = 501 };
        g.Sites.Add(new Site { Id = g.Id(), Name = "野原村", Kind = SiteKind.Village, Founded = 1 });
        var p = g.Player;
        p.Id = g.Id();
        p.X = p.Y = 8;
        p.Species = "人間";
        for (int x = 6; x <= 10; x++)
            for (int y = 6; y <= 10; y++) g.Surface[Game.Index(x, y, 0)] = new Tile();
        Flora.Generate(g);
        return g;
    }

    public static void Run()
    {
        var g = Field(791);
        var p = g.Player;
        string snapshot = JsonSerializer.Serialize(g.Plants);
        Check(g.Plants.Count(x => x.Fixed) == 50 && g.Plants.Count(x => !x.Fixed) == 200 &&
            g.Plants.DistinctBy(x => x.Name).Count() == g.Plants.Count &&
            g.Plants.DistinctBy(x => x.Id).Count() == g.Plants.Count, "固定種・固有種と重複防止");
        var other = Field(321);
        Check(JsonSerializer.Serialize(Field(791).Plants) == snapshot &&
            JsonSerializer.Serialize(other.Plants) != snapshot &&
            JsonSerializer.Serialize(g.Plants.Where(x => x.Fixed)) == JsonSerializer.Serialize(other.Plants.Where(x => x.Fixed)),
            "世界の種と固定種");
        Flora.Generate(g);
        Check(g.State == 1 && snapshot == JsonSerializer.Serialize(g.Plants), "再生成と乱数列の分離");
        foreach (var species in g.Plants)
        {
            Check(species.MaxTemp >= species.MinTemp && species.Biomes.All(b => b != Biome.Ocean) &&
                species.Vigor is >= 1 and <= 10 && species.Range is >= 1 and <= 32 &&
                (species.Spread != Spread.Runner || species.Range == 1) &&
                (!species.Detox || species.Effect == Essence.Poison) &&
                (species.Spores == 0 || species is { Type: "キノコ", Spread: Spread.Spore }), "生態の整合 " + species.Name);
            Check(Flora.Describe(species).Contains(Flora.Habit(species)), "種の説明");
        }
        Check(Enum.GetValues<Spread>().All(type => g.Plants.Any(x => !x.Fixed && x.Spread == type)) &&
            g.Plants.Any(x => !x.Fixed && x.Type == "薬草" && x.MinTemp > 30) &&
            g.Plants.Any(x => !x.Fixed && x.Type == "キノコ" && x.Detox) &&
            g.Plants.Any(x => !x.Fixed && x.Spores >= 20) && g.Plants.Any(x => !x.Fixed && x.Touch > 0),
            "固有種にも拡散戦略と危険な生態がある");

        Plant Find(string id) => g.Plants.Single(x => x.Id == id);
        Check(Find("mint").Vigor > Find("healleaf").Vigor && Find("dandelion").Range >= 12, "侵食と遠距離散布");
        int next = g.NextId;
        var preview = Flora.Harvest(g, Find("healleaf"), true);
        Check(preview.Id == 0 && Flora.Seed(g, Find("healleaf"), true).Id == 0 && g.NextId == next, "収穫の予告");
        var seeds = Flora.Seed(g, Find("ambercap"));
        var raw = Flora.Harvest(g, Find("ambercap"));
        Check(raw.Kind == Kind.Food && seeds.Kind == Kind.Seed && seeds.PlantId == raw.PlantId &&
            Society.Describe(raw).Contains("加熱で無毒"), "種と収穫物の由来");
        p.Hunger = 0;
        Nutrition.Eat(g, p, raw);
        Check(p.Poison == Find("ambercap").Power + 1, "生のキノコの毒");
        p.Poison = 0;
        var cap = Flora.Harvest(g, Find("ambercap"));
        var leaf = Flora.Harvest(g, Find("healleaf"));
        var pot = Cooking.Create(g, "pot");
        p.Bag.AddRange([pot, cap, leaf, seeds]);
        Check(Cooking.Cook(g, cap) && Society.Use(g, p.Bag.Last()) && p.Poison == 0, "焼いて無毒化");
        var mixed = Cooking.Preview(g, [raw, Flora.Harvest(g, Find("widow"))], null, null);
        Check(mixed.Serving?.Poison == (Find("widow").Power + 1) / 2, "別の素材の毒は消えない");
        Check(Cooking.Cook(g, leaf) && p.Bag.Last().PlantId == "" &&
            p.Bag.Last().Serving?.Doses?.Single().Effect == Essence.Heal, "調理後の効能保持");
        var actor = Roundtrip(g);
        Check(actor.Bag.Any(i => i.PlantId == "ambercap"), "種の復元");
        actor.Hunger = 0;
        actor.Hp[1] -= 10;
        Nutrition.Eat(g, actor, actor.Bag.Last());
        Check(actor.Hp[1] == actor.MaxHp[1] - 10 + Find("healleaf").Power && actor.Poison == 0,
            "再開後も調理済み薬草で回復");

        var victim = new Actor { Role = Role.Monster, X = p.X, Y = p.Y, Innate = { ["毒"] = 20 } };
        var venom = Find("nettles");
        var spore = Find("deathcap");
        Flora.Touch(g, victim, venom);
        Flora.Spores(g, victim, spore);
        Check(victim.Poison == 0 && victim.Hp[1] == victim.MaxHp[1] && victim.Dizziness == 0, "毒耐性");
        victim.Innate.Clear();
        Flora.Touch(g, victim, venom);
        Flora.Spores(g, victim, spore);
        Check(victim.Poison == spore.Spores && victim.Hp[1] == victim.MaxHp[1] - venom.Touch &&
            victim.Dizziness > 0 && victim.Wounds.Single().Name == "激痛", "接触・胞子");
        Flora.Apply(g, victim, Essence.Antidote, 3);
        Check(victim.Poison == spore.Spores - 3, "解毒は減算");

        foreach (var effect in new[] { Essence.Fire, Essence.Frost, Essence.Shock, Essence.Sleep, Essence.Paralysis, Essence.Pain })
        {
            var target = new Actor { Role = Role.Monster, X = 7, Y = 8, Innate = { ["魔法"] = 20 } };
            Flora.Apply(g, target, effect, 4, p, true);
            Check(target.Hp[1] == target.MaxHp[1] && !Sim.Immobilized(target), "魔法耐性 " + effect);
            target.Innate.Clear();
            Flora.Apply(g, target, effect, 4, p, true);
            Check(target.Hp[1] < target.MaxHp[1] || Sim.Immobilized(target), "属性効能 " + effect);
        }

        var center = new Actor { Role = Role.Monster, X = 7, Y = 8 };
        var neighbor = new Actor { Role = Role.Monster, X = 6, Y = 7 };
        var otherFloor = new Actor { Role = Role.Monster, X = 7, Y = 8, Z = 1 };
        var distant = new Actor { Role = Role.Monster, X = 5, Y = 8 };
        g.Actors.AddRange([center, neighbor, otherFloor, distant]);
        int hp = p.Hp[1];
        Flora.Apply(g, center, Essence.Blast, 9);
        Check(center.Hp[1] == center.MaxHp[1] - 9 && neighbor.Hp[1] == neighbor.MaxHp[1] - 5 && p.Hp[1] == hp - 5 &&
            otherFloor.Wounds.Count == 0 && distant.Wounds.Count == 0, "爆発の範囲と非連鎖");
        int speed = Sim.Speed(p);
        Flora.Apply(g, p, Essence.Drowsy, 2);
        Check(Sim.Speed(p) < speed && !Sim.Immobilized(p), "眠気による速度低下");
        Flora.Apply(g, p, Essence.Ignite, 3);
        Check(p.Burning == 3, "発火");
        Sim.Extinguish(g, p);
        g.At(p.X, p.Y).Terrain = Terrain.Water;
        Flora.Apply(g, p, Essence.Ignite, 3);
        Check(p.Burning == 0, "水中での発火を防ぐ");

        var xml = XmlData.Root("Plants.xml", "Plants");
        Invalid(xml, "range", "0");
        Invalid(xml, "vigor", "11");
        Invalid(xml, "effect", "未知");
        Invalid(xml, "biomes", "Ocean");
        Invalid(xml, "detox", "true");
    }

    static void Invalid(XElement source, string key, string value)
    {
        var xml = new XElement(source);
        xml.Elements().First(e => (string?)e.Attribute("id") == "wheat").SetAttributeValue(key, value);
        try { Flora.Load(xml); }
        catch (InvalidDataException) { return; }
        throw new InvalidOperationException("植物 XML / " + key + "の不正値を拒否しなかった");
    }

    static Actor Roundtrip(Game g)
    {
        string path = Path.Combine(Path.GetTempPath(), $"resanagia-plants-{Guid.NewGuid():N}.lor");
        try
        {
            var store = new Store(path);
            store.Save(g);
            var copy = store.Load();
            Check(JsonSerializer.Serialize(copy.Plants) == JsonSerializer.Serialize(g.Plants), "植物相と生態の記録");
            return copy.Player;
        }
        finally { File.Delete(path); File.Delete(path + ".tmp"); }
    }
}
