namespace Resanagia;

internal static partial class MartialArts
{
    internal static string Requirement(MartialArt art) => Loc.T("ArtsUI.Need", art.Equipment switch
    {
        "head" => Loc.T("ArtsUI.Head"),
        "shield" => Gear.Label(WearSlot.Shield),
        _ => ItemDefinitions.All[art.Equipment].Label
    }, art.Level);

    internal static string Describe(Game g, MartialArt art, bool includeHistory = true)
    {
        List<string> lines = [Loc.T("ArtsUI.Condition"), Requirement(art), Loc.T("ArtsUI.Reset", art.Cooldown)];
        if (g.Player.LearnedArts.Contains(art.Id) && Condition(g, art) is { Length: > 0 } reason) lines.Add(reason);
        lines.Add(Loc.T("ArtsUI.Use"));
        lines.Add(art.Form switch
        {
            ArtForm.Guard => Loc.T("ArtsUI.Guard", art.Power, art.Duration),
            ArtForm.Flurry => Loc.T("ArtsUI.Flurry", art.Hits),
            _ => Loc.T("ArtsUI." + art.Form)
        });
        if (art.Form != ArtForm.Guard) lines.Add(Loc.T("ArtsUI.Attack", art.Power, art.Range));
        void Effect(string id, int chance)
        {
            lines.Add(Loc.T("ArtsUI.Proc", art.Strength, Loc.Label(SharedEffects.SkillName(id)), chance));
            if (SharedEffects.Skill(id, out var effect)) lines.Add(Loc.Label(SharedEffects.Of(effect).Description));
        }
        if (art.OnUse != "") Effect(art.OnUse, 100);
        if (art.OnHit != "")
        {
            lines.Add(Loc.T("ArtsUI.Hit"));
            Effect(art.OnHit, art.Chance);
        }
        if (includeHistory)
        {
            lines.Add(Loc.T("ArtsUI.Origin"));
            lines.Add(art.Ancient ? Loc.T("ArtsUI.Ancient") : Loc.T("ArtsUI.Year", art.Year, g.Site(art.SiteId)?.Name ?? ""));
            lines.Add(art.Origin);
        }
        return string.Join("\n", lines);
    }
}
