namespace Resanagia;

public partial class Actor
{
    public List<FurnitureDesign> Designs = [];
    public FurnitureDesign? LastDesign;
}

// A pattern can outlive both the maker and the particular item used to make it.
// Neither learning nor copying a pattern gives the reader the original item.
public sealed record FurnitureDesign(string BaseId, string Name, string StyleId)
{
    internal BuildingPlan Style => Construction.Styles[StyleId];
    public string Description => Loc.T("Creation.Description", Creations.StyleName(Style),
        ItemDefinitions.All[BaseId].Label, Style.Description);
}

internal static class Creations
{
    internal const int MaxName = 32;

    internal static string StyleName(BuildingPlan style) => Loc.Xml("Furniture", style.Id, "name", style.Name);

    internal static bool Allowed(ItemDef def) =>
        def.Kind is not (Kind.Blood or Kind.Gold or Kind.Journal) && def.Id != "blankScroll";

    internal static bool Suitable(Game g, Item item, ItemDef def) =>
        item.BaseId == def.Id && item.Kind == def.Kind && item.NameKnown && item.Rarity != Rarity.Unique &&
        !Markets.Unpaid(item) && !item.Stolen && item.Contents.Count == 0 && item.Trap == null &&
        item.Inscription.Length == 0 && !Journals.IsPage(item) && !Detention.Locked(g, item) && MaterialDefinitions.Of(item) != null &&
        (item.Kind != Kind.Arrow || item.ArrowCount > 0);

    internal static IEnumerable<Item> Stock(Game g, ItemDef def) =>
        g.Player.Bag.Where(i => Suitable(g, i, def));

    internal static bool Build(Game g, FurnitureDesign design, Item item, int x, int y)
    {
        var p = g.Player;
        if (!Construction.Styles.TryGetValue(design.StyleId, out var style) ||
            !ItemDefinitions.All.TryGetValue(design.BaseId, out var def) || !Allowed(def) ||
            string.IsNullOrWhiteSpace(design.Name) || design.Name.Length > MaxName || design.Name.Any(char.IsControl))
            return false;

        bool Ready()
        {
            if (!p.KnownBases.Contains(def.Id) || !p.Bag.Contains(item) || !Suitable(g, item, def))
            {
                g.Log(Loc.T("Creation.Missing", def.Label));
                return false;
            }
            string reason = Construction.Obstruction(g, style, x, y);
            if (reason == "") return true;
            g.Log(reason);
            return false;
        }

        if (!Ready()) return false;
        int turns = Fieldwork.BuildTime(p, style, MaterialDefinitions.Of(item)!);
        return Fieldwork.Complete(g, turns, Loc.T("Creation.Task", design.Name), () =>
        {
            if (!Ready()) return false;
            if (item.Kind == Kind.Arrow) Arrows.Spend(g, p, item);
            else p.Bag.Remove(item);
            Construction.Place(g, style, item.MaterialId, x, y, design);
            if (!p.Designs.Contains(design))
            {
                p.Designs.Add(design);
                g.Log(Loc.T("Creation.Learned", design.Name));
            }
            p.LastDesign = design;
            p.LastPlan = p.LastMaterial = "";
            return true;
        });
    }
}
