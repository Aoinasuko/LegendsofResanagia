namespace Resanagia;

internal static partial class Wonders
{
    internal static bool InfiniteWand(Item item) => item.Kind == Kind.Wand && Of(item)?.Tool?.Source == "InfiniteWand";
    internal static bool EternalLamp(Item item) => Of(item)?.Tool?.Source is "EternalTorch" or "EternalLantern";

    internal static void InitEternal(Game g, Item item)
    {
        if (InfiniteWand(item)) Wands.EngraveAncient(g, item);
        else item.WonderPaused = true;
    }

    internal static bool UseEternal(Game g, Item item)
    {
        if (InfiniteWand(item))
            return item.Formula is { Spell: true } spell &&
                Arcana.Cast(g, g.Player, Arcana.Nearest(g, spell), spell, item);
        if (!EternalLamp(item)) return false;
        item.WonderPaused = !item.WonderPaused;
        g.Log(Loc.T(item.WonderPaused ? "Eternal.Off" : "Eternal.On", item.Label));
        return true;
    }

    internal static string DescribeEternal(Item item)
    {
        if (InfiniteWand(item) && item.Formula is { } spell) return Wands.Describe(item, spell);
        return Loc.T(item.WonderPaused ? "Eternal.Unlit" : "Eternal.Lit") +
            Loc.T(Of(item)?.Tool?.Source == "EternalTorch" ? "Eternal.Sun" : "Eternal.Moon");
    }

    // A flame belongs to the artifact, not to the character. Stowing or
    // dropping it immediately removes its light without touching torch fuel.
    internal static int EternalRadius(Actor actor)
    {
        int radius = 0;
        foreach (var item in actor.Bag)
        {
            if (item.WonderPaused || item.WonderId.Length == 0 || Markets.Unpaid(item)) continue;
            switch (Of(item)?.Tool?.Source)
            {
                case "EternalLantern": return 16;
                case "EternalTorch": radius = 12; break;
            }
        }
        return radius;
    }

    internal static bool EternalHeat(Actor actor) =>
        actor.Bag.Exists(i => !i.WonderPaused && Of(i)?.Tool?.Source == "EternalTorch" && !Markets.Unpaid(i));
}
