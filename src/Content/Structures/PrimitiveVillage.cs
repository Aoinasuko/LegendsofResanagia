namespace Resanagia;

internal static class PrimitiveVillage
{
    internal static int Chance { get; private set; }
    internal static char FenceGlyph { get; private set; }
    internal const int WoodColor = 0xdda35d;

    internal static void Load()
    {
        var rule = XmlData.Root("PrimitiveVillage.xml", "PrimitiveVillage");
        rule.Only("chance", "glyph");
        if (rule.HasElements) throw rule.Error("PrimitiveVillage に子要素は指定できません。");
        Chance = rule.Number("chance", 0, 100);
        FenceGlyph = rule.Glyph();
    }
}
