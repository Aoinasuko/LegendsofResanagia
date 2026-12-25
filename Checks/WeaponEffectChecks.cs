using System.Xml.Linq;

namespace Resanagia;

internal static class WeaponEffectChecks
{
    static void Check(bool ok, string test)
    {
        if (!ok) throw new InvalidOperationException("武具・矢の共通効能 / " + test);
    }

    static void Reject(Action load, string test)
    {
        try { load(); }
        catch (InvalidDataException) { return; }
        throw new InvalidOperationException("不正な効能を受理 / " + test);
    }

    public static void Run()
    {
        // Test custom data in memory, restoring both original catalogs even on failure.
        var gear = XmlData.Root("Enchantments.xml", "Enchantments");
        var arrows = XmlData.Root("Arrows.xml", "Arrows");
        var normal = gear.Element("Normal")!;
        var coat = arrows.Elements("Coat").Single(e => e.Required("effect") == "火油");
        XElement Burst(string id, int chance = 100) => new("Burst", new XAttribute("target", "効能・" + id),
            new XAttribute("min", 3), new XAttribute("max", 3), new XAttribute("weight", 1), new XAttribute("chance", chance));
        try
        {
            normal.ReplaceNodes(Burst("未定義"));
            Reject(() => Gear.LoadEnchantments(gear), "Burst");
            normal.ReplaceNodes(XElement.Parse("<Resist target='効能・Light' min='3' max='3' weight='1'/>"));
            Reject(() => Gear.LoadEnchantments(gear), "耐性には指定不可");
            coat.SetAttributeValue("attack", "効能・未定義");
            Reject(() => Arrows.Load(arrows), "Coat");
            coat.SetAttributeValue("attack", "効能・Mana");
            Arrows.Load(arrows);

            var g = new Game { Seed = 451 };
            var p = g.Player;
            p.Id = g.Id();
            p.X = p.Y = 30;
            p.Precision = 200;
            for (int x = 30; x <= 35; x++) g.Surface[Game.Index(x, 30, 0)] = new Tile { Terrain = Terrain.Floor };
            var target = new Actor
            {
                Id = g.Id(),
                X = 34,
                Y = 30,
                Role = Role.Monster,
                Hostile = true,
                Name = "検証の巨人",
                Species = "巨人",
                Mp = 0,
                Hp = [500, 500, 500, 500, 500, 500],
                MaxHp = [500, 500, 500, 500, 500, 500]
            };
            g.Actors.Add(target);
            var def = ItemDefinitions.All["bow"];
            var bow = p.Weapon = def.Create(g, def.Materials[0]);
            normal.ReplaceNodes(Burst("Light"), Burst("InstantHeal", 7));
            Gear.LoadEnchantments(gear);
            int rare = 0, draws = 0;
            for (int i = 0; i < 500; i++)
            {
                bow.Id = g.Id();
                Gear.Enchant(g, bow);
                foreach (var f in bow.Affixes)
                {
                    draws++;
                    if (f.Target == "効能・InstantHeal")
                    {
                        rare++;
                        Check(f.Chance == 7, "付与候補の採否と命中時発動率の分離");
                    }
                }
            }
            // Both entries have weight 1. A candidate admitted 30% of the time
            // should be selected in roughly 15% of draws, not 50% or 7%.
            Check(rare > draws / 10 && rare < draws / 5, "候補ごとの事前抽選");

            normal.ReplaceNodes(Burst("InstantHeal"));
            Gear.LoadEnchantments(gear);
            Gear.Enchant(g, bow);
            Check(bow.Affixes.Length > 0 && Gear.Details(bow).Contains(SharedEffects.Of(Essence.InstantHeal).Name),
                "全候補に事前抽選があっても個数を維持");
            normal.ReplaceNodes(Burst("Light"));
            Gear.LoadEnchantments(gear);
            Gear.Enchant(g, bow);
            var arrow = Arrows.Make(g, 0);
            var oil = ItemDefinitions.Supply(g, "fireOil");
            p.Bag.AddRange([arrow, oil]);
            string mana = SharedEffects.Of(Essence.Mana).Name;
            Check(Arrows.Preview(oil, p).Contains(mana) && Arrows.Coat(g, arrow, oil) && arrow.Name.Contains(mana) &&
                Arrows.Describe(arrow).Contains(mana) && arrow.Coating == "効能・Mana", "薬と塗布済み矢の表示、内部 ID の保持");
            Check(Sim.Shoot(g, target) && target.Torch == bow.Affixes.Sum(f => f.Value) * 12 &&
                target.Mp == arrow.CoatPower && p.Torch == 0 && !g.Messages.Any(s => s.Contains("効能・")),
                "付与と塗布が同時に命中した相手に作用");
        }
        finally
        {
            Gear.Load();
            Arrows.Load();
        }
    }
}
