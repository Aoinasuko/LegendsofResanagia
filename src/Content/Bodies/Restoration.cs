namespace Resanagia;

internal static class Restoration
{
    public const string Arm = "prosthetic-arm", Leg = "prosthetic-leg";
    public const int Fee = 180;

    public static bool IsProsthesis(Item item) => item.Kind == Kind.Tool && item.BaseId is Arm or Leg;

    // Only roll on opening and scheduled deliveries, independently of other stock.
    public static void Stock(Game g, Actor merchant)
    {
        if (merchant.Facility != Facility.Market) return;
        uint draw = WorldGen.Sample(g.Seed ^ 0x5A91, merchant.Id, Markets.Date(g)) % 100;
        if (draw < 20) merchant.Bag.Add(ItemDefinitions.Supply(g, draw < 10 ? Arm : Leg));
    }

    public static bool Matches(Actor a, Item item, int slot) =>
        IsProsthesis(item) && item.Identified && item.Durability > 0 && !Markets.Unpaid(item) &&
        (item.BaseId == Arm ? slot is 2 or 3 : slot is 4 or 5) && AnatomyRules.CanFit(a, slot);

    public static string FittingName(Actor a, int slot) =>
        Sim.BodyPart(a, AnatomyRules.Missing(a, slot) ? slot : AnatomyRules.End(a, slot));

    public static bool Attach(Game g, Item item, int slot)
    {
        var a = g.Player;
        if (!a.Alive || a.Unconscious || !a.Bag.Contains(item) || !Matches(a, item, slot)) return false;
        string limb = FittingName(a, slot);
        if (!AnatomyRules.Fit(a, slot, g)) return false;
        a.Bag.Remove(item);
        g.Log(Loc.T("Log.Restoration.Attach.01", limb, item.Label));
        return true;
    }

    public static bool WouldHelp(Actor a) =>
        a.Wounds.Count > 0 || a.Prostheses != 0 || !a.Hp.AsSpan().SequenceEqual(a.MaxHp) ||
        a.HasVitality && a.VitalLoss > 0;

    static bool AtChurch(Game g)
    {
        var p = g.Player;
        if (p.Z != 0) return false;
        var here = g.At(p.X, p.Y, 0);
        if (g.Site(here.SiteId) is not { IsTown: true } town || Justice.Wanted(g, town.Id)) return false;
        if (here.Facility == Facility.Church) return true;
        if (here.Terrain == Terrain.Door)
            foreach (var (dx, dy) in new[] { (0, -1), (0, 1), (-1, 0), (1, 0) })
                if (g.At(p.X + dx, p.Y + dy, 0).Facility == Facility.Church) return true;
        // [T] also opens the service at an attending cleric.
        return g.Actors.Any(a => a.SiteId == town.Id && a.Facility == Facility.Church &&
            a.Alive && !a.Hostile && a.Sleep <= 0 && !a.Unconscious && a.Distance(p) <= 1);
    }

    public static bool Miracle(Game g)
    {
        var p = g.Player;
        if (!p.Alive || p.Unconscious || !AtChurch(g)) return false;
        if (!WouldHelp(p)) { g.Log(Loc.T("Log.Restoration.Miracle.01")); return false; }
        if (p.Gold < Fee) { g.Log(Loc.T("Log.Restoration.Miracle.02", Fee)); return false; }
        p.Gold -= Fee;
        AnatomyRules.RestoreAll(p, g);
        g.Log(Loc.T("Log.Restoration.Miracle.03", Fee), LogTone.Recovery);
        return true;
    }
}
