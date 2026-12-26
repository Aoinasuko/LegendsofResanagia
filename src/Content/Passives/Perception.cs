namespace Resanagia;

public partial class Actor
{
    public bool ColdBlooded;

    internal string SpeciesLabel => BeastKind is { } kind ? Loc.T("Beast.Species", kind) :
        Loc.Xml("Creatures", Species, "name", Loc.Label(Species));

    // Never replace a name in the simulation or the save file. Different
    // observers may recognize the same invisible actor on the very same tick.
    public string DisplayName(Game g) =>
        Perception.Hidden(g, this) ? Loc.T("Text.Perception.DisplayName.01") : IdentityLabel();

    // The legend archive stores the real identity. Rumor.DisplayName masks it
    // when read, so learning to see the invisible can reveal an old entry.
    internal string IdentityLabel()
    {
        if (ItemLevels.IsElite(this))
        {
            // Translate only XML names, never procedurally generated names.
            if (Name.Length == 0 || Name == Species) return SpeciesLabel;
            var definition = CreatureDefinitions.Find(Species);
            string title = IsBoss && definition?.BossName == Name ? Loc.Xml("Creatures", Species, "bossName", Name) :
                Role == Role.Boss || definition?.Title == Name ? Loc.Xml("Creatures", Species, "title", Name) : Name;
            return Loc.T("Boss.Named", SpeciesLabel, title);
        }
        if (Role is not (Role.Monster or Role.Animal or Role.Beast)) return Name;
        if (Name == Species) return SpeciesLabel;
        return CreatureDefinitions.Find(Species)?.Title == Name ? Loc.Xml("Creatures", Species, "title", Name) : Name;
    }
}

internal static class Perception
{
    internal static bool Invisible(Actor actor) => actor.Invisibility > 0 || actor.Passives.Contains("Invisible");

    // An innate or temporary sense reaches as far as normal sight. Ranges
    // from different pieces of equipment add together up to the same cap.
    internal static int Range(Actor observer, bool infrared)
    {
        if (infrared ? observer.Infrared > 0 || observer.Passives.Contains("Infrared")
            : observer.Telepathy > 0 || observer.Passives.Contains("Telepathy")) return 20;
        string key = infrared ? "赤外線" : "テレパシー";
        int range = 0;
        foreach (var item in Gear.Equipped(observer))
            if (item.Durability > 0)
                foreach (var affix in item.Affixes)
                    if (affix.Kind == AffixKind.Sense && affix.Target == key)
                        range += affix.Value;
        return Math.Min(20, range);
    }

    // Visibility of a tile and recognition of any occupant are independent.
    // This check also guards NPC target selection, which uses its own sight radius.
    public static bool Hidden(Actor observer, Actor target, int? sightingDistance = null)
    {
        if (observer == target) return false;
        int distance = sightingDistance ?? observer.Distance(target);
        if (distance > 1 && AnatomyRules.Sight(observer) is < 20 and var sight && distance > sight) return true;
        if (!Invisible(target)) return false;
        if (distance > 20) return true;
        bool warm = target.Burning > 0 || !target.ColdBlooded && !target.Passives.Contains("Undead") && Cooking.HasFlesh(target);
        if (warm && Range(observer, true) >= Math.Max(1, distance)) return false;
        return target.Wits == Intellect.無し || Range(observer, false) < Math.Max(1, distance);
    }

    // A sense does not reveal someone through a wall or in an unlit room.
    public static bool Hidden(Game g, Actor target) =>
        target != g.Player && Invisible(target) && !Sim.CanSee(g, target);

    // Journals keep historical identity by id. Only the current label is masked.
    public static bool Hidden(Game g, int actorId) => actorId != 0 &&
        g.Actors.Find(a => a.Id == actorId) is { } subject && Hidden(g, subject);

    internal static void Status(Actor a, List<string> lines)
    {
        if (Invisible(a)) lines.Add(a.Passives.Contains("Invisible") ? "透明" : "透明" + a.Invisibility);
        void Add(bool infrared, string label, int turns)
        {
            if (a.Passives.Contains(infrared ? "Infrared" : "Telepathy")) lines.Add(label);
            else if (turns > 0) lines.Add(label + turns);
            else if (Range(a, infrared) is > 0 and var radius) lines.Add($"{label}({radius}歩)");
        }
        Add(true, "赤外線", a.Infrared);
        Add(false, "テレパシー", a.Telepathy);
    }
}

public static partial class Sim
{
    public static bool CanSee(Game g, Actor actor) =>
        CanSee(g, actor.X, actor.Y, actor.Z) && !Perception.Hidden(g.Player, actor);
}
