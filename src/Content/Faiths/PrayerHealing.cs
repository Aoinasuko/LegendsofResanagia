namespace Resanagia;

public static partial class Sim
{
    internal static bool PrayerHeal(Game g, Actor a)
    {
        if (!a.Alive) return false;
        a.Toxins = a.LatentToxins = null;
        a.Onset = a.NervePoison = a.Paralysis = a.Stone = 0;
        a.Burning = a.BurnSlot = 0;
        a.IgnitedBy = null;
        a.Dizziness = a.Confusion = a.Silenced = a.Hallucination = 0;
        a.Drowsy = a.Sleep = 0;
        if (a.CharmTurns > 0 || a.CharmerId != null) ReleaseCharm(g, a);
        BodyEffects.ClearCurses(a, restoreFlight: true);
        ExtraEffects.ClearHarmful(a);

        // Removing every wound (including bleeding and frostbite) leaves a
        // simple HP deficit, which Treat can still heal normally afterwards.
        a.CareSlot = -1;
        a.CareWound = null;
        a.Wounds.Clear();
        a.OrganSource = null;
        int percent = g.Roll(30, 51);
        int Recovery(int max) => Math.Max(1, (int)((long)max * percent / 100));
        for (int i = 0; i < a.Hp.Length; ++i)
        {
            // Fitted prostheses count as present. Regrow every absent part
            // at one HP before applying the same recovery as intact parts.
            if (AnatomyRules.Missing(a, i))
            {
                a.Hp[i] = 1;
                a.Prostheses &= ~(1UL << i);
                PartRules.Changed(g, a, i, PartChange.Regrown);
            }
            if (a.Hp[i] < a.MaxHp[i]) Treat(a, i, Recovery(a.MaxHp[i]), false);
        }
        if (a.HasVitality)
        {
            RestoreVitality(a, Recovery(a.MaxVitalHp));
            if (a.Unconscious) RestoreVitality(a, a.WakeHp - a.VitalHp);
        }
        return true;
    }
}
