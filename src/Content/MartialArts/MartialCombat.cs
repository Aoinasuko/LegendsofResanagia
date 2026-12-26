namespace Resanagia;

internal static partial class MartialArts
{
    internal static Item? EquipmentFor(Actor actor, MartialArt art)
    {
        bool Fits(WearSlot slot, Item? item) => item is { Durability: > 0 } && item.Level >= art.Level &&
            Hands.CanHold(actor, slot, item);
        if (art.Equipment is "head" or "shield")
        {
            var slot = art.Equipment == "head" ? WearSlot.Head : WearSlot.Shield;
            var armor = Gear.At(actor, slot);
            return Fits(slot, armor) ? armor : null;
        }
        foreach (var hand in new[] { WearSlot.MainHand, WearSlot.OffHand })
            if (Gear.At(actor, hand) is { Kind: Kind.Weapon } weapon && weapon.BaseId == art.Equipment && Fits(hand, weapon))
                return weapon;
        return null;
    }

    internal static string Condition(Game g, MartialArt art)
    {
        var p = g.Player;
        if (!p.LearnedArts.Contains(art.Id) || !g.Arts.Contains(art)) return Loc.T("ArtsUI.Unknown");
        if (!p.Alive || Sim.Immobilized(p) || p.Sleep > 0) return Loc.T("ArtsUI.Inactive");
        int turns = Remaining(g, art);
        if (turns > 0) return Loc.T("ArtsUI.Ready", turns);
        return EquipmentFor(p, art) == null ? Loc.T("ArtsUI.Missing", Requirement(art)) : "";
    }

    internal static bool Guarding(Actor a) => a.GuardTurns > 0 && Hands.Left(a) &&
        Gear.At(a, WearSlot.Shield) is { Durability: > 0 } shield && shield.Id == a.GuardShieldId;

    internal static AttackMethod Method(MartialArt art, Item? weapon)
    {
        if (art.Form == ArtForm.Breath) return AttackMethods.Definition("exhale").Move;
        if (art.Form == ArtForm.Bash) return AttackMethods.Definition("shieldBash").Move;
        var choices = AttackMethods.ForWeapon(weapon!);
        return art.Form == ArtForm.Pierce
            ? choices.FirstOrDefault(m => m.Form == AttackForm.Pierce) ?? AttackMethods.Definition("thrust").Move
            : choices[0];
    }

    internal static void OnHit(Game g, Actor attacker, Actor target, int part, MartialArt art)
    {
        if (art.OnHit != "" && Sim.Applies(g, art.Chance, 0))
        {
            if (SharedEffects.Skill(art.OnHit, out var effect))
                Flora.Apply(g, target, effect, art.Strength, attacker, seed: SharedEffects.Seed(g, art.OnHit, art.Id), contactSlot: part);
            else Sim.ElementHit(g, attacker, target, part, art.Strength, art.OnHit, art.Name);
        }
        if (art.Form == ArtForm.Bash && target.Alive && attacker.Alive)
            Flora.Apply(g, target, Essence.Shove, 1, attacker);
    }

    internal sealed record Aim(string Error, Actor[] Targets, (int X, int Y)[] Cells);

    // Confirmation and execution use the same footprint. Neither preview nor cancellation rolls dice.
    internal static Aim Plan(Game g, MartialArt art, Actor? target)
    {
        if (Condition(g, art) is { Length: > 0 } reason) return new(reason, [], []);
        return AimAt(g, g.Player, art, target);
    }

    static Aim AimAt(Game g, Actor p, MartialArt art, Actor? target)
    {
        if (art.Form == ArtForm.Guard) return new("", [], []);
        Aim Empty() => new(Loc.T("ArtsUI.None"), [], []);
        bool Visible(Actor t) => p == g.Player ? Sim.CanSee(g, t) :
            !Perception.Hidden(p, t) && Sim.Clear(g, p.X, p.Y, t.X, t.Y, p.Z);
        bool Open(int x, int y) => g.Inside(x, y, p.Z) && !g.At(x, y, p.Z).Opaque;
        List<(int X, int Y)> cells = [];
        int dx = 0, dy = 0;
        if (art.Form != ArtForm.Sweep)
        {
            if (target == null || !target.Alive || target.Z != p.Z || target != g.Player && !g.Actors.Contains(target) ||
                p.Distance(target) < 1 || p.Distance(target) > art.Range || !Visible(target)) return Empty();
            dx = target.X - p.X;
            dy = target.Y - p.Y;
        }
        if (art.Form is ArtForm.Breath or ArtForm.Sweep)
        {
            for (int y = -art.Range; y <= art.Range; ++y)
            for (int x = -art.Range; x <= art.Range; ++x)
            {
                if (x == 0 && y == 0) continue;
                int dot = x * dx + y * dy;
                if (art.Form == ArtForm.Breath && (dot <= 0 || 2 * Math.Abs(x * dy - y * dx) > dot)) continue;
                if (Open(p.X + x, p.Y + y) && Sim.Clear(g, p.X, p.Y, p.X + x, p.Y + y, p.Z))
                    cells.Add((p.X + x, p.Y + y));
            }
        }
        else
        {
            int scale = art.Form == ArtForm.Pierce ? art.Range : 1;
            foreach (var (x, y) in Sim.Line(p.X, p.Y, p.X + dx * scale, p.Y + dy * scale).Take(art.Range))
            {
                if (!Open(x, y)) break;
                cells.Add((x, y));
            }
            if (!cells.Contains((target!.X, target.Y))) return Empty();
        }
        var footprint = cells.ToHashSet();
        var victims = g.Actors.Append(g.Player).Where(a => a.Alive && a != p && a.Z == p.Z && footprint.Contains((a.X, a.Y)))
            .OrderBy(p.Distance).ToArray();
        if (!victims.Any(Visible)) return Empty();
        if (art.Form == ArtForm.Wave && victims[0] != target) return new(Loc.T("ArtsUI.Blocked"), [], []);
        return new("", victims, cells.ToArray());
    }

    internal static bool Use(Game g, MartialArt art, Actor? target = null)
    {
        var aim = Plan(g, art, target);
        if (aim.Error != "") { g.Log(aim.Error); return false; }
        return Execute(g, g.Player, art, aim);
    }

    internal static bool TryNpcArt(Game g, Actor a, Actor foe)
    {
        if (a.LearnedArts.Count == 0 || a == g.Player || !a.Alive || a.Sleep > 0 || Sim.Immobilized(a) ||
            !foe.Alive || a.Z != foe.Z || Perception.Hidden(a, foe) || !Sim.Clear(g, a.X, a.Y, foe.X, foe.Y, a.Z))
            return false;
        int distance = a.Distance(foe);
        foreach (int id in a.LearnedArts)
        {
            if (a.ArtReadyAt.GetValueOrDefault(id) > g.Turn) continue;
            var art = g.Arts.Find(t => t.Id == id);
            if (art == null || art.Year > g.Year || EquipmentFor(a, art) == null) continue;
            bool guard = art.Form == ArtForm.Guard;
            if (guard ? Guarding(a) || distance > 3 : distance > art.Range) continue;
            var aim = AimAt(g, a, art, foe);
            if (aim.Error != "" || !guard && !aim.Targets.Contains(foe) ||
                EnemySkills.Unsafe(g, a, foe, aim.Targets)) continue;
            return Execute(g, a, art, aim);
        }
        return false;
    }

    static bool Execute(Game g, Actor p, MartialArt art, Aim aim)
    {
        var gear = EquipmentFor(p, art)!;
        p.ArtReadyAt[art.Id] = g.Turn + art.Cooldown;
        if (p == g.Player) g.Log(Loc.T(art.Form == ArtForm.Guard ? "ArtsUI.Brace" : "ArtsUI.Invoke", art.Name));
        else if (Sim.Witnessed(g, p, aim.Targets.FirstOrDefault() ?? p))
            g.Log(Loc.T("Log.SimCombat.Skill.01", p.DisplayName(g), art.Name),
                aim.Targets.Contains(g.Player) ? LogTone.Danger : LogTone.Normal);
        if (SharedEffects.Skill(art.OnUse, out var effect))
            Flora.Apply(g, p, effect, art.Strength, p, seed: SharedEffects.Seed(g, art.OnUse, art.Id));
        switch (art.Form)
        {
            case ArtForm.Guard:
                p.GuardTurns = art.Duration;
                p.GuardPercent = art.Power;
                p.GuardShieldId = gear.Id;
                return true;
            case ArtForm.Pierce or ArtForm.Wave:
                CombatVisuals.Flight(g, p, aim.Cells, true, Ink.Aqua);
                break;
            case ArtForm.Breath:
                CombatVisuals.Breath(g, p.Z, aim.Cells);
                break;
            case ArtForm.Sweep:
                CombatVisuals.Burst(g, p.Z, aim.Cells, Ink.Aqua);
                break;
        }
        foreach (var victim in aim.Targets)
        for (int i = 0; i < art.Hits; ++i)
        {
            if (!p.Alive || Sim.Immobilized(p) || p.Sleep > 0 || EquipmentFor(p, art) != gear)
                return true;
            if (!victim.Alive || victim.Distance(p) > art.Range || !aim.Cells.Contains((victim.X, victim.Y))) break;
            Sim.Blow(g, p, victim, gear.Kind == Kind.Weapon ? gear : null, false, art: art);
        }
        return true;
    }
}
