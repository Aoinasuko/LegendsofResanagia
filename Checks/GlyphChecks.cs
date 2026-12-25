using System.Xml.Linq;

namespace Resanagia;

internal static class GlyphChecks
{
    static void Check(bool valid, string detail)
    {
        if (!valid) throw new InvalidOperationException("オブジェクトの記号 / " + detail);
    }

    internal static void Mark(char glyph, string source)
    {
        // The two-cell field can show symbols such as arrows and diamonds.
        Check(char.IsAsciiLetterOrDigit(glyph) || char.IsPunctuation(glyph) || char.IsSymbol(glyph),
            $"{source} に使えない文字「{glyph}」 U+{(int)glyph:X4}");
    }

    static void Definitions()
    {
        var tag = XElement.Parse("""<Plan name="家具" glyph="&amp;"/>""");
        Check(tag.Glyph() == '&' && tag.Required("name") == "家具", "XML の特殊記号と日本語の名称");
        foreach (string text in new[] { "壁", "き", "Ａ", "", " ", "A ", "AB", "🌳" })
        {
            tag.SetAttributeValue("glyph", text);
            try { tag.Glyph(); }
            catch (InvalidDataException e) when (e.Message.Contains("glyph")) { continue; }
            Check(false, $"不正な XML 記号を受理「{text}」");
        }
        var biomes = XmlData.Root("Biomes.xml", "Biomes");
        biomes.Element("Biome")!.SetAttributeValue("glyph", "森");
        try { BiomeData.Read(biomes); }
        catch (InvalidDataException e) when (e.Message.Contains("glyph")) { return; }
        finally { BiomeData.Load(); }
        Check(false, "世界地図の漢字を受理");
    }

    public static void Run()
    {
        Definitions();
        foreach (var kind in Enum.GetValues<Kind>())
            Mark(Adventure.Symbol(new() { Kind = kind }), "品物 " + kind);
        foreach (var kind in Enum.GetValues<SiteKind>())
            Mark(Adventure.SiteGlyph(new() { Kind = kind }), "世界地図 " + kind);
        foreach (var role in Enum.GetValues<Facility>().Where(f => f != Facility.None))
            Mark(Adventure.FacilityMark(role).Glyph, "施設 " + role);
        foreach (var plan in Construction.Plans.Values) Mark(plan.Glyph, plan.Name);
        foreach (var mineral in Mining.Minerals) Mark(mineral.Glyph, mineral.Name);
        foreach (var biome in BiomeData.All) Mark(biome.Glyph, biome.Name);
        Mark(Adventure.TileStyle(new() { Terrain = Terrain.Floor, Pillar = "cedar" }, 0).Ch, "坑道の支柱");
        foreach (var terrain in Enum.GetValues<Terrain>())
            for (int n = 0; n < 12; n++)
            {
                var tile = new Tile { Terrain = terrain, Up = (n & 1) != 0, Down = (n & 2) != 0 };
                Mark(Adventure.TileStyle(tile, n).Ch, "地形・階層図 " + terrain);
            }

        var creatures = CreatureDefinitions.Playable.Concat(CreatureDefinitions.Residents).Select(r => r.Type)
            .Concat(CreatureDefinitions.Enemies).Concat(CreatureDefinitions.Monsters)
            .Concat(CreatureDefinitions.Special.Values).Concat(CreatureDefinitions.Wildlife.SelectMany(row => row));
        foreach (var creature in creatures) Mark(creature.Glyph, creature.Name);

        var g = new Game { Seed = 129 };
        WorldGen.Generate(g);
        Society.Generate(g);
        Sim.Spawn(g);
        foreach (var actor in g.Actors) Mark(actor.Glyph, actor.Name);
        Adventure.CheckMapGlyphs(g);
        Check(g.Decor.Count > 0 && g.Plants.Count > 0, "家具と植物を生成");
        foreach (var decor in g.Decor) Mark(decor.Glyph, decor.Name);
        foreach (var species in g.Plants)
        {
            var plot = new FarmPlot(0, 0, species.Id, 0, g.Turn + 1, 1, 1, true, false);
            Mark(Adventure.PlantGlyph(g, new(0, 0, species, null)).Glyph, species.Name);
            Mark(Adventure.PlantGlyph(g, new(0, 0, species, plot)).Glyph, "生育中");
            Mark(Adventure.PlantGlyph(g, new(0, 0, species, plot with { Ready = g.Turn })).Glyph, "収穫期");
        }
        foreach (var form in Enum.GetValues<Shape>())
            foreach (bool spell in new[] { true, false })
            {
                var area = new Residue { Formula = new("", "", 1, 0, "", "", [], "", spell, false, 1, 1, 1, form) };
                Mark(area.Symbol, "残留効果 " + form);
                area.Armed = true;
                Mark(area.Symbol, "罠");
            }
    }
}

internal sealed partial class Adventure
{
    internal static void CheckMapGlyphs(Game world)
    {
        var screen = new Adventure(new Store(Path.Combine(Path.GetTempPath(), "glyph-check.lor")))
        { g = world, page = Page.Play, active = true };
        var grid = new Grid();
        // Only inspect tile rectangles. Japanese headings and tooltips remain text.
        void Area(string name, int x, int y, int width, int height)
        {
            int count = 0;
            for (int row = y; row < y + height; row++)
                for (int col = x; col < x + width; col++)
                {
                    var cell = grid.Cells[row * Grid.W + col];
                    if (cell.Span == 0 || cell.Glyph == ' ') continue;
                    GlyphChecks.Mark(cell.Glyph, name);
                    count++;
                }
            if (count == 0) throw new InvalidOperationException(name + "に表示がありません。");
        }
        var home = world.Sites[0];
        var player = world.Player;
        player.Id = world.Id();
        CreatureDefinitions.Playable[0].Type.Apply(player);
        (player.X, player.Y) = (home.X, home.Y);
        screen.Field(grid);
        Area("街の地図", 1, 0, 98, 34);
        screen.Atlas(home.X, home.Y);
        screen.DrawAtlas(grid);
        Area("地域図", 2, 4, AtlasCols * 2, AtlasRows);
        screen.overview = true;
        screen.DrawAtlas(grid);
        Area("全域図", 20, 4, 60, AtlasRows);

        var dungeon = world.Sites.First(s => s.Kind == SiteKind.Dungeon);
        (player.X, player.Y, player.Z) = (dungeon.X, dungeon.Y, -1);
        screen.OpenFloors();
        screen.DrawFloors(grid);
        Area("階層図", 55, 12, 26, 11);
    }
}
