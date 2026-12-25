namespace Resanagia;

public partial class Actor
{
    // Calendar day, not turn / 720: new games start at 08:00.
    public int LastPrayerDay = -1;
    public bool NeedsOffering;
    public int DivineWrath;
}

internal static partial class Faiths
{
    internal const int WrathDuration = 1000;
    internal static int Today(Game g) => g.Year * 120 + g.Day;
    internal static string? Altar(Game g, Actor a) => g.At(a.X, a.Y, a.Z).FaithAltar;

    internal static string PrayerState(Game g) => Loc.T(g.Player.NeedsOffering ? "Faith.NeedsGift" :
        g.Player.LastPrayerDay == Today(g) ? "Faith.Today" : "Faith.Ready");

    internal static bool Pray(Game g)
    {
        var p = g.Player;
        if (!p.Alive || Altar(g, p) != null || Of(p) is not { } god) return false;
        if (p.NeedsOffering || p.LastPrayerDay == Today(g))
        {
            g.Log(Loc.T(p.NeedsOffering ? "Faith.Ignored" : "Faith.Today"));
            return true;
        }
        if (!Sim.PrayerHeal(g, p)) return false;
        p.LastPrayerDay = Today(g);
        p.NeedsOffering = true;
        g.Log(Loc.T("Faith.Answer", Name(g, god)));
        return true;
    }

    internal static bool ConvertAt(Game g, God god)
    {
        var p = g.Player;
        if (!p.Alive || god.Id == p.FaithId || Altar(g, p) != god.Id) return false;
        p.FaithId = god.Id;
        p.Devotion = 0;
        // Conversion cannot reset the daily limit or a debt to the previous god.
        p.DivineWrath = WrathDuration;
        Stats.Refresh(p);
        g.Log(Loc.T("Faith.Converted", Name(g, god), WrathDuration));

        // Strike with one component only. The god is the source, not the player.
        var powers = Discipline.Spells(g).SelectMany(f => f.Effects)
            .Where(d => SharedEffects.Of(d.Effect).Harmful && d.Power > 0).ToArray();
        var dose = powers.Length == 0 ? new Dose(Essence.Shock, 5, 100) : g.Pick(powers);
        g.Log(Loc.T("Faith.Punish", SharedEffects.Of(dose.Effect).Name));
        Flora.Apply(g, p, dose.Effect, dose.Power, magic: true, seed: dose.Seed);
        return true;
    }
}
