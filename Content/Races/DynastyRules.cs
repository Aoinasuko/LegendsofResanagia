using System.Xml.Linq;

namespace Resanagia;

public abstract class Dynasty_Behavior : DefinitionBehavior
{
    public virtual bool CanInherit(Game game, Nation nation, Ruler heir, int year) => true;
    public virtual int Friendship(Game game, Actor first, Actor second, int previous, int proposed) => proposed;
}

internal static class DynastyRules
{
    internal static int MaxResidents, MaxChildren, BirthOneIn, HeirAge, HeirChance;
    internal static Dynasty_Behavior? Handler;

    internal static void Load(XElement root)
    {
        var list = root.Elements("Dynasty").ToArray();
        if (list.Length != 1) throw root.Error("Dynasty を一つだけ定義してください。");
        var e = list[0];
        e.Only("id", "maxResidents", "maxChildren", "birthOneIn", "heirAge", "heirChance", "class");
        e.Required("id");
        MaxResidents = e.Number("maxResidents", 0, 100);
        MaxChildren = e.Number("maxChildren", 0, 20);
        BirthOneIn = e.Number("birthOneIn", 1, 1000);
        HeirAge = e.Number("heirAge", 0, 999);
        HeirChance = e.Number("heirChance", 0, 100);
        Handler = ModHooks.Bind<Dynasty_Behavior>(e);
    }

    public static bool Inherit(Game g, Nation nation, Ruler heir, int year) =>
        year - heir.Born >= HeirAge && (HeirChance == 100 ||
            ModApi.RandomFor(g, "Dynasty.Heir", nation.Id, year).Next(100) < HeirChance) &&
        (Handler is not { } h || SocietyExtensions.Call(g, h, () => h.CanInherit(g, nation, heir, year), true));

    public static int Friendship(Game game, Actor a, Actor b, int previous, int proposed) =>
        Handler is not { } h ? proposed : Math.Clamp(SocietyExtensions.Call(game, h,
            () => h.Friendship(game, a, b, previous, proposed), proposed), -100, 100);
}
