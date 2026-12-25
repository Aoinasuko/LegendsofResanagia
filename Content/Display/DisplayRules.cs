using System.Globalization;
using System.Xml.Linq;

namespace Resanagia;

public abstract class Panel_Behavior : DefinitionBehavior
{
    public virtual string Status(Game game) => "";
    public virtual string Inspect(Game game, Actor known) => "";
}

internal static class DisplayRules
{
    internal sealed record Toggle(string Id, string Name, string Info, bool Default);
    internal static readonly List<Toggle> Options = [];
    internal static readonly Dictionary<Facility, (char Glyph, int Color)> Facilities = [];
    internal static readonly Dictionary<Kind, char> Symbols = [];
    internal static readonly Dictionary<Rarity, int> Colors = [];
    static readonly List<(Panel_Behavior Handler, int Color, string? Option)> panels = [];
    static Dictionary<string, bool> preferences = [];
    internal static int Nearby;
    internal static void Use(Preferences settings) => preferences = settings.ModOptions;
    internal static bool Enabled(string id) => preferences.GetValueOrDefault(id, Options.Find(o => o.Id == id)?.Default ?? false);

    public static void Load()
    {
        var root = XmlData.Root("Display.xml", "Display");
        root.Only("nearby");
        Nearby = root.Number("nearby", 1, 5);
        Facilities.Clear(); Symbols.Clear(); Colors.Clear(); panels.Clear(); Options.Clear();
        foreach (var e in root.Elements())
        {
            if (e.HasElements) throw e.Error("表示設定の子要素が不正です。");
            string id = e.Required("id");
            int Color() => e.Required("color") is { Length: 6 } s &&
                int.TryParse(s, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out int rgb)
                ? rgb : throw e.Error("color に RGB を 6 桁で指定してください。");
            bool accepted;
            switch (e.Name.LocalName)
            {
                case "Facility":
                    e.Only("id", "glyph", "color");
                    var f = e.Choice<Facility>("id");
                    accepted = f != Facility.None && !Facilities.Values.Any(m => m.Glyph == e.Glyph()) &&
                        Facilities.TryAdd(f, (e.Glyph(), Color()));
                    break;
                case "Rarity":
                    e.Only("id", "color");
                    accepted = Colors.TryAdd(e.Choice<Rarity>("id"), Color());
                    break;
                case "Kind":
                    e.Only("id", "glyph");
                    accepted = Symbols.TryAdd(e.Choice<Kind>("id"), e.Glyph());
                    break;
                case "Option":
                    e.Only("id", "name", "info", "default");
                    accepted = !Options.Any(o => o.Id == id);
                    Options.Add(new(id, Loc.Xml("Display", id, "name", e.Required("name")),
                        Loc.Xml("Display", id, "info", e.Required("info")), e.Flag("default")));
                    break;
                case "Panel":
                    e.Only("id", "class", "color", "option");
                    accepted = !panels.Any(p => p.Handler.Id == id);
                    panels.Add((ModHooks.Bind<Panel_Behavior>(e) ?? throw e.Error("Panel に class が必要です。"),
                        Color(), (string?)e.Attribute("option")));
                    break;
                default: throw e.Error("未対応の表示設定です。");
            }
            if (!accepted) throw e.Error($"表示定義 {id} または施設の記号が重複しています。");
        }
        if (Facilities.Count != Enum.GetValues<Facility>().Length - 1 || Symbols.Count != Enum.GetValues<Kind>().Length ||
            Colors.Count != Enum.GetValues<Rarity>().Length || panels.Any(p => p.Option != null && !Options.Any(o => o.Id == p.Option)))
            throw root.Error("施設・品種・希少度・オプションの対応が不足しています。");
    }

    internal static IEnumerable<(string Text, int Tint)> Lines(Game game, Actor? inspected = null)
    {
        if (inspected != null && (!CreatureLore.Certain(game, inspected) || !Sim.CanSee(game, inspected))) yield break;
        foreach (var (handler, tint, option) in panels)
        {
            if (!ModHooks.Enabled(handler) || option != null && !Enabled(option)) continue;
            string text;
            try { text = inspected == null ? handler.Status(game) : handler.Inspect(game, inspected); }
            catch (Exception ex) { ModHooks.Failed(game, handler, ex); continue; }
            if (!string.IsNullOrWhiteSpace(text)) yield return (new string(text.Where(c => !char.IsControl(c)).ToArray()), tint);
        }
    }
}

public static partial class ModApi
{
    public static bool Option(string id) => DisplayRules.Enabled(id);
}
