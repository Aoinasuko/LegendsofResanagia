namespace Resanagia;

internal sealed partial class Adventure
{
    sealed class AttackRisk(Game world) : EffectRisk(world)
    {
        public void Resolve(Adventure ui, string title, Action perform, Action? back, bool always = false, bool concealed = false)
        {
            bool Friendly(Actor actor) => actor == game.Player || !actor.Hostile || actor.Companion;
            if (!always && !exposed.Any(Friendly)) { perform(); return; }

            var visible = exposed.Where(a => a == game.Player || Sim.CanSee(game, a))
                .OrderByDescending(Friendly).ThenBy(a => a.Distance(game.Player)).ToArray();
            string Name(Actor a) => a == game.Player ? Loc.T("UI.Danger.Name.01", a.Name) : (a.Companion ? Loc.T("UI.Danger.Name.02") : "") + a.Name;
            string text = visible.Length == 0 ? Loc.T("UI.Danger.Resolve.01") :
                Loc.T("UI.Danger.Resolve.02") + string.Join("、", visible.Select(Name));
            if (concealed) text += Loc.T("UI.Danger.Resolve.03");
            else if (causes.Count != 0) text += "\n\n" + string.Join(Loc.T("UI.Danger.Resolve.04"), causes);
            if (always || exposed.Any(a => a != game.Player && Friendly(a)))
                text += Loc.T("UI.Danger.Resolve.05");
            ui.Confirm(title, text, perform, back);
        }
    }

    void CheckStrike(Actor target, Action perform, Action? back, string? spell = null, bool concealed = false)
    {
        var risk = new AttackRisk(g);
        risk.Direct(target);
        string verb = Loc.T("UI.Danger.CheckStrike.01");
        if (spell != null)
        {
            risk.Element(target, spell == "火矢" ? "火炎" : spell);
            verb = concealed ? Loc.T("UI.Danger.CheckStrike.02", SpellKnowledge.Label(P, spell)) : Loc.T("UI.Danger.CheckStrike.03", spell);
        }
        else
        {
            if (Gear.Range(P.Weapon) > 1)
            {
                if (Arrows.Ready(P) is not { } arrow) { Quiver(); return; }
                verb = Loc.T("UI.Danger.CheckStrike.04");
                if (arrow.Formula is { Spell: false } dose)
                    risk.Dose(target, dose, Encounter.Arrow, arrow.CoatPower - dose.Effects[0].Power);
                else if (arrow.Coating != "") risk.Element(target, arrow.Coating, arrow.CoatPower, arrow.Id);
            }
            foreach (var item in Society.Equipped(P))
                if (item.Durability > 0)
                    foreach (var effect in item.Affixes)
                        if (effect.Kind == AffixKind.Burst && effect.Chance > 0)
                            risk.Element(target, effect.Target, effect.Value, item.Id);
        }
        risk.Resolve(this, target.DisplayName(g) + verb, perform, back, concealed: concealed);
    }

    void CheckItemRisk(Item item, Action perform, Action cancel)
    {
        if (item.WonderId.Length == 0)
        {
            if (item.Kind == Kind.Scroll && (item.Effect == "火矢" || Spellcraft.Attack(item.Effect)) &&
                g.PreferredEnemy(8) is { } target)
            {
                CheckStrike(target, perform, cancel, item.Effect);
                return;
            }
            if (item.Kind == Kind.Potion && item.Formula is { Spell: false } dose)
            {
                var risk = new AttackRisk(g);
                risk.Dose(P, dose, Encounter.Swallow, Discipline.Bonus(item));
                risk.Resolve(this, item.Label + Loc.T("UI.Danger.CheckItemRisk.01"), perform, cancel);
                return;
            }
        }
        perform();
    }
}
