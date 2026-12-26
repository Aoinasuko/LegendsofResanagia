namespace Resanagia;

// Keep the name of the injury source in the medical record. A blow, however
// many organs it hits, has just one sentence in the field log.
public static partial class Sim
{
    static void HitMessage(Game g, Actor attacker, Actor target, AttackMethod method, bool critical)
    {
        string line = target == g.Player ? Loc.T("Battle.Receive", Who(g, attacker), method.Passive)
            : attacker == g.Player ? Loc.T("Battle.Hit", Who(g, target), method.Active)
            : Loc.T("Battle.Other", Who(g, attacker), Who(g, target), method.Active);
        g.Log(critical ? Loc.T("Faith.Critical").Trim() + " " + line : line,
            Ally(target) ? LogTone.Danger : critical ? LogTone.Notice : LogTone.Normal);
    }

    static void MissMessage(Game g, Actor attacker, Actor target, bool mobile)
    {
        g.Log(!mobile ? Loc.T("Battle.Miss", Who(g, attacker))
            : target == g.Player ? Loc.T("Battle.Evade", Who(g, attacker))
            : attacker == g.Player ? Loc.T("Battle.Dodged", Who(g, target))
            : Loc.T("Battle.Evaded", Who(g, attacker), Who(g, target)));
    }

    static void Afflicted(Game g, Actor a, string condition)
    {
        if (condition.Length > 0) g.Log(Loc.T("Battle." + condition, Who(g, a)), Ally(a) ? LogTone.Danger : LogTone.Normal);
    }
}
