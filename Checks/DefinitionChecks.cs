using System.Xml.Linq;

namespace Resanagia;

internal static class DefinitionChecks
{
    static void Check(bool ok, string message)
    {
        if (!ok) throw new InvalidOperationException("地形定義 / " + message);
    }

    static void Invalid(Action read, string message)
    {
        try { read(); }
        catch (InvalidDataException) { return; }
        throw new InvalidOperationException("地形定義が不正な値を受理した / " + message);
    }

    public static void Run()
    {
        var biomes = XmlData.Root("Biomes.xml", "Biomes");
        var structures = XmlData.Root("Structures.xml", "Structures");
        int count = BiomeData.All.Length;
        try
        {
            var marsh = XElement.Parse("""
                <Biome id="CheckMarsh" name="検証用の湿地" zone="4" weight="200" glyph="%" color="71C398"
                    temperature="21" daySwing="3" elevation="2" wet="true"
                    plantMin="11" plantMax="39" wildlife="Forest" cover="Berry:10 Grass:100" />
                """);
            biomes.Add(marsh);
            BiomeData.Read(biomes);
            CreatureDefinitions.Load();
            Family.Load();
            var key = BiomeData.Parse("CheckMarsh");
            var def = BiomeData.Of(key);
            Check((int)key == count && def is { Glyph: '%', Color: 0x71C398, Wet: true } &&
                def.Cover[9] == Terrain.Berry && def.Cover[10] == Terrain.Grass, "バイオームの追加と累積確率");
            Check(CreatureDefinitions.Wildlife[(int)key].SequenceEqual(CreatureDefinitions.Wildlife[(int)Biome.Forest]),
                "動物相の参照");
            var g = new Game { Seed = 14122 };
            var sample = (from x in Enumerable.Range(0, 40)
                          from y in Enumerable.Range(0, 40)
                          select WorldGen.Natural(g, 46000 + x * 200, 46000 + y * 200))
                .FirstOrDefault(t => t.Biome == key && t.Terrain == Terrain.Grass);
            Check(sample != null && Sim.SurfaceTemperature(sample, 0, 840) == 24, "自然地形と気温");

            structures.Add(new XElement("Depth", new XAttribute("id", "checkThree"), new XAttribute("bands", "1:3-3")));
            var gallery = XElement.Parse("""
                <Generator id="checkGallery">
                  <Floor code="Maze; Room -3 1 1 1; Join 4 -3" />
                  <Floor code="Cavern" />
                </Generator>
                """);
            structures.Add(gallery);
            var tower = structures.Elements("Landmark").Single(e => (string?)e.Attribute("project") == "Tower");
            tower.SetAttributeValue("minLevel", 60);
            tower.SetAttributeValue("maxLevel", 65);
            tower.SetAttributeValue("biomes", "CheckMarsh");
            tower.SetAttributeValue("generator", "checkGallery");
            tower.SetAttributeValue("depth", "checkThree");
            StructureCatalog.Read(structures);
            WorldGen.Generate(g);
            Society.Generate(g);
            Sim.Spawn(g);
            Check(g.Plants.Any(p => p.Biomes.Contains(key) && p.MinTemp >= 11 && p.MaxTemp <= 39),
                "追加地帯に生息する植物が生成される");
            Check(g.Actors.Any(a => a.Role == Role.Animal && g.At(a.X, a.Y).Biome == key),
                "追加地帯に野生動物が出現する");
            var site = g.Sites.Single(s => s.Project == Project.Tower);
            Check(site is { Kind: SiteKind.Tower, Wizard: true, EndZ: 3, Generator: "checkGallery", MinLevel: 60, MaxLevel: 65 }
                && g.At(site.X, site.Y).Biome == key && WorldGen.Natural(g, site.X, site.Y).Biome == key,
                "指定したバイオーム・階数・レベルで魔術師の塔を建てる");
            Check(StructureCatalog.Program(site, 1) is [{ Op: "Maze" }, { Op: "Room", X: -3, Y: 1 }, { Op: "Join" }] &&
                StructureCatalog.Program(site, 2) is [{ Op: "Cavern" }] && StructureCatalog.Program(site, 3)[0].Op == "Maze",
                "階別の命令を順に繰り返す");
            Check(g.Actors.Any(a => a.SiteId == site.Id && a.Role == Role.Merchant && a.Facility == Facility.Magic &&
                a.Z == 3 && a.Level is >= 60 and <= 65), "最上階の魔術師のレベル");
            for (int z = 1; z <= 3; z++)
            {
                Check(g.Cells(site, z).Any(c => c.Tile.Down && g.At(c.X, c.Y, z - 1).Up), "階段の接続");
                Check(g.Ground.Any(i => i.Z == z && i.ShopId == 0 && g.At(i.X, i.Y, z).SiteId == site.Id &&
                    i.Level is >= 60 and <= 65 && i.Contents.All(child => child.Level is >= 60 and <= 65)),
                    "各階の宝物と中身のレベル");
            }

            marsh.SetAttributeValue("cover", "Grass:70 Rock:10");
            Invalid(() => BiomeData.Read(biomes), "逆順の累積確率");
            tower.SetAttributeValue("biomes", "Ocean");
            Invalid(() => StructureCatalog.Read(structures), "海中の構造物");
            tower.SetAttributeValue("biomes", "CheckMarsh");
            foreach (string code in new[] { "Maze; Unknown 0 0", "Room 1 2 1 1", "Cavern; Join -6 0" })
            {
                gallery.Element("Floor")!.SetAttributeValue("code", code);
                Invalid(() => StructureCatalog.Read(structures), code);
            }
        }
        finally
        {
            BiomeData.Load();
            StructureCatalog.Load();
            CreatureDefinitions.Load();
            Family.Load();
        }
    }
}
