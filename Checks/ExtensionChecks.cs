using System.Drawing.Imaging;
using System.Xml.Linq;

namespace Resanagia;

internal static class ExtensionChecks
{
    static void Require(bool ok, string why)
    {
        if (!ok) throw new InvalidOperationException("拡張 / " + why);
    }

    internal static void Run()
    {
        var g = AnatomyChecks.Field();
        g.Minute = 720;
        var p = g.Player;
        var merchant = new Actor { Id = g.Id(), Facility = Facility.Market };
        StockRules.Stock(g, merchant, 0);
        p.Bag.AddRange(merchant.Bag);
        Require(p.Bag.Count(i => i.BaseId == "fishingBait") == 8 && p.Bag.Any(i => i.BaseId == "fishingRod"), "釣り用品");
        Require(Mining.AvailableTool(p, Mining.Axe)?.BaseId == Mining.Axe &&
            Mining.AvailableTool(p, Mining.Pick)?.BaseId == Mining.Pick, "作業道具");
        var before = g.State;
        Require(ModApi.RandomFor(g, "check", 2, 3).Next() == ModApi.RandomFor(g, "check", 2, 3).Next(), "再現性");
        var xml = ModApi.ReadDefinitions("ShopStocks");
        xml.RemoveAll();
        Require(ModApi.ReadDefinitions("ShopStocks").HasElements, "XML の分離");
        var source = XElement.Parse("<A><B id='b' chance='50'/></A>");
        var patch = XElement.Parse("<A><B op='merge' id='b' chance='200'/></A>");
        patch.Element("B")!.Attribute("chance")!.AddAnnotation(new XmlDefinitions.Origin("Trial", "Trial.xml", 16));
        XmlDefinitions.Apply(source, patch);
        bool reported = false;
        try { source.Element("B")!.Number("chance", 0, 100); }
        catch (InvalidDataException ex) { reported = ex.Message.Contains("Trial.xml 16"); }
        Require(reported, "変更元のファイルと行番号");

        var target = new Actor { Id = g.Id(), Name = "Orc", X = p.X + 4, Y = p.Y + 2, Hostile = true, Role = Role.Monster };
        g.Actors.Add(target);
        g.Frames = new();
        CombatVisuals.Spell(g, p, target, "arrow");
        Require(g.Frames.Count == 4 && g.Frames.All(f => f.Marks is [{ Glyph: '*' }]), "飛翔");
        g.Frames.Clear();
        CombatVisuals.Breath(g, p.Z, [(201, 202), (202, 201), (202, 202), (1100, 1100)]);
        Require(g.Frames.All(f => f.Marks.Length == 3) && g.Frames.Count > 1, "範囲・視界");
        g.Frames.Clear();
        CombatVisuals.Breath(g, p.Z - 1, [(201, 202)]);
        Require(g.Frames.Count == 0, "階層");
        CombatVisuals.Spell(g, p, target, "雷光");
        var marks = g.Frames.Last().Marks;
        Require(marks.Length == 4 && marks[^1].Glyph == '*' &&
            marks.Take(3).All(m => m.Glyph is '-' or '\\') && before == g.State, "光線・乱数");
        var bolt = new Formula("test", "試射", 1, 0, "", "", [new(Essence.Poison, 1, 100)], "",
            true, true, 2, 8, 1, Shape.発射物);
        var trace = Arcana.Trace(g, p, bolt, target.X, target.Y);
        g.Frames.Clear();
        CombatVisuals.Cast(g, p, bolt, trace);
        Require(g.Frames.Last().Marks.Length >= 4 && g.Frames.Last().Marks.All(m => m.Glyph == '*' &&
            trace.Cells.Contains((m.X, m.Y))), "球の着弾");
    }
}

internal sealed partial class Adventure
{
    internal static void CheckVisuals(Store file, string folder)
    {
        var world = file.Load();
        var a = new Adventure(file) { g = world, page = Page.Play, active = true };
        var grid = new Grid();
        using var display = new Display(10);
        void Capture(string filename)
        {
            a.Draw(grid);
            while (a.NextFrame(grid)) { }
            display.Render(grid);
            display.Image.Save(Path.Combine(folder, filename + ".png"), ImageFormat.Png);
        }
        var p = world.Player;
        world.Minute = 720;
        var point = (from x in Enumerable.Range(p.X - 8, 17)
                     from y in Enumerable.Range(p.Y - 7, 15)
                     let dx = Math.Abs(p.X - x)
                     let dy = Math.Abs(p.Y - y)
                     where dy > 0 && dx > dy && world.At(x, y).Walkable &&
                           world.Occupant(x, y, p.Z) == null && Sim.CanSee(world, x, y)
                     orderby dx descending, Math.Abs(2 * dy - dx)
                     select (x, y)).First();
        var foe = new Actor { Id = world.Id(), Name = "オーク", X = point.x, Y = point.y,
            Glyph = 'o', Color = Ink.Coral, Hostile = true, Role = Role.Monster };
        world.Actors.Add(foe);
        world.LockedTarget = foe;
        a.BeginVisuals();
        a.Key(Keys.Shift | Keys.T);
        Capture("Target");
        a.Key(Keys.Enter);
        CombatVisuals.Spell(world, p, foe, "雷光");
        Capture("Ray");
        for (int y = 1; y <= 4; ++y)
            for (int x = -2; x <= 2; ++x) world.Pin(p.X + x, p.Y + y).Terrain = Terrain.Oasis;
        p.Bag.Add(ModApi.CreateItem(world, "fishingRod"));
        for (int n = 0; n < 8; ++n) p.Bag.Add(ModApi.CreateItem(world, "fishingBait"));
        a.Key(Keys.Shift | Keys.G);
        Capture("Fishing");
    }
}
