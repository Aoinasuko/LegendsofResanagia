using Resanagia;

namespace Tidewatch;

public sealed class Pupil : Kit_Behavior
{
    public override int HomeScore(Game game, Site town) => game.Actors.Count(a => a.SiteId == town.Id && a.Facility == Facility.Market);
}

public sealed class Bait : Loot_Behavior
{
    public override int Weight(Game game, LootContext context, int weight) => game.ScenarioId == "Tidewatch" ? weight : 0;
    public override void OnGenerated(Game game, LootContext context, Item item) =>
        (item.ModData ??= [])["Tidewatch.Depth"] = Math.Abs(context.Z).ToString();
}

public sealed class Trial : Scenario_Behavior
{
    public override void OnCompleted(Game game) => (game.ModData ??= [])["Tidewatch.Graduate"] = game.Player.Name;
}

public sealed class TideSkill : Skill_Behavior
{
    public override bool CanLearn(Game game, Actor actor) => game.ScenarioId == "Tidewatch";
    public override int Training(Game game, Actor actor, int hundredths) => hundredths + 100;
}

public sealed class Observe : Action_Behavior
{
    public override bool Candidate(Game game, Actor target) =>
        target.Role is Role.Resident or Role.Merchant or Role.Recruit && !target.Unconscious && target.Sleep == 0;

    public override bool Execute(Game game, Actor target)
    {
        game.Log(Loc.T("Tide.Learn"));
        return true;
    }
}

public sealed class Meter : Panel_Behavior
{
    public override string Status(Game game) => game.ScenarioId == "Tidewatch" && !game.Won
        ? Loc.T("Tide.Status", ModApi.ActionSkillLevel(game.Player, "fishing"), ModApi.ActionSkillLevel(game.Player, "tideWatch")) : "";
}
