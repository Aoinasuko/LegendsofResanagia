namespace Resanagia;

internal static partial class Faiths
{
    internal static int Value(Game g, Actor a, Item gift)
    {
        if (Of(a) is not { } god || Altar(g, a) != god.Id || !a.Alive || a.Unconscious || gift.Spoiled ||
            gift.Kind is Kind.Gold or Kind.Blood || gift.Rarity == Rarity.Unique || gift.Contents.Count != 0 ||
            Markets.Unpaid(gift) || gift.Stolen || Detention.Locked(g, gift) ||
            (!a.Bag.Contains(gift) && (a.Distance(gift.X, gift.Y, gift.Z) != 0 || !g.Ground.Contains(gift))) ||
            a.QuiverId == gift.Id && gift.Id != 0 || gift.Id != 0 && g.Errands.Any(q => q.State == ErrandState.Accepted && q.CargoId == gift.Id))
            return 0;

        int points = gift.Kind == Kind.Corpse ? 10 + Math.Min(20, gift.Level / 5) :
            god.Likes.Contains(gift.Kind) || god.Items.Contains(gift.BaseId)
                ? 4 + (int)gift.Rarity * 2 + gift.Level / 10 : 0;
        if (god.Handler is { } h)
            points = SocietyExtensions.Call(g, h, () => h.OfferingValue(g, a, gift, points), points);
        return Math.Clamp(points, 0, 10000);
    }

    internal static bool Offer(Game g, Actor a, Item gift)
    {
        int points = Value(g, a, gift);
        if (points <= 0 || Of(a) is not { } god || !(a.Bag.Remove(gift) || g.Ground.Remove(gift))) return false;
        a.NeedsOffering = false;
        int before = a.Devotion;
        a.Devotion = (int)Math.Min(int.MaxValue, (long)before + points);
        Stats.Refresh(a);
        if (a == g.Player)
        {
            g.Log(Loc.T("Faith.Given", gift.Label, Name(g, god), a.Devotion - before, a.Devotion));
            foreach (var (stat, step) in god.Stats)
                Report(Stats.Label(stat), step);
            foreach (var (key, step) in god.Skills)
                Report(SkillLabel(key), step);
        }
        if (god.Handler is { } h && ModHooks.Enabled(h))
            try { h.OnOffered(g, a, gift, a.Devotion - before); }
            catch (Exception ex) { ModHooks.Failed(g, h, ex); }
        return true;

        void Report(string label, int step)
        {
            int diff = Bonus(a.Devotion, step) - Bonus(before, step);
            if (diff > 0) g.Log(Loc.T("Faith.Growth", label, diff));
        }
    }

    internal static string Name(Game g, God god) => god.Title + " " + g.GodNames.GetValueOrDefault(god.Id, god.Name(g.Seed));
    internal static string SkillLabel(string key) => Loc.Label(SkillDefinitions.All.First(s => s.Key == key).Name);
}
