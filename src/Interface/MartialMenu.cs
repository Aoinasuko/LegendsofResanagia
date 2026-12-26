using static Resanagia.Ink;

namespace Resanagia;

internal sealed partial class Adventure
{
    Row MartialRow(MartialArt art, int index)
    {
        bool ready = MartialArts.Condition(g, art) == "";
        int turns = MartialArts.Remaining(g, art);
        string status = turns > 0 ? Loc.T("ArtsUI.Ready", turns) : MartialArts.Requirement(art);
        return new Row(Column(art.Name, 22) + status, MartialArts.Describe(g, art),
            ready ? () => ChooseMartialArt(art, index) : null, ready ? Moss : Dim,
            Section: Loc.T("Skills.Actions"), DetailName: art.Name);
    }

    void ChooseMartialArt(MartialArt art, int index)
    {
        void Back() => Spells(index);
        void Check(Actor? target)
        {
            var aim = MartialArts.Plan(g, art, target);
            if (aim.Error != "") { CloseMenu(); g.Log(aim.Error); return; }
            var risk = new AttackRisk(g);
            var gear = MartialArts.EquipmentFor(P, art);
            foreach (var victim in aim.Targets)
            {
                risk.Direct(victim);
                if (art.OnHit != "") risk.Element(victim, art.OnHit, art.Strength, art.Id);
                if (art.Form != ArtForm.Wave && gear is { Kind: Kind.Weapon, CoatHits: > 0 })
                    StrikeCoating(risk, victim, gear);
                StrikeBursts(risk, victim, gear);
            }
            risk.Resolve(this, Loc.T("ArtsUI.Confirm", art.Name),
                () => Act(() => MartialArts.Use(g, art, target)), Back);
        }
        if (art.Form is ArtForm.Sweep or ArtForm.Guard) { Check(null); return; }
        if (art.Range == 1)
        {
            void Again() => ChooseMartialArt(art, index);
            ChooseSquare(art.Name, (x, y) => ResolveSquare(art.Name,
                Visible(1).Where(a => a.X == x && a.Y == y).Select(a =>
                    new Row(TargetName(a), Illusion(a)?.Hint ?? Profile(a), () => Check(a), a.Hostile ? Coral : Paper)), Again), Back);
            return;
        }
        if (g.LockedTarget is { } chosen && P.Distance(chosen) <= art.Range) { Check(chosen); return; }
        var targets = Visible(art.Range).ToArray();
        if (targets.Length == 0) { CloseMenu(); g.Log(Loc.T("ArtsUI.None")); return; }
        Open(Loc.T("ArtsUI.Aim", art.Name, art.Range), targets.Select(a =>
            new Row(TargetName(a) + "   " + Bearing(a.X, a.Y), Illusion(a)?.Hint ?? Profile(a),
                () => Check(a), a.Hostile ? Coral : Paper)), Back);
    }
}
