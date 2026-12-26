using System.Xml.Linq;

namespace Resanagia;

public abstract class Service_Behavior : DefinitionBehavior
{
    public virtual bool Available(Game game, Actor? speaker, Branch? branch) => true;
    public abstract bool Execute(Game game, Actor? speaker, Branch? branch);
}

public abstract class Facility_Behavior : DefinitionBehavior
{
    public virtual int PlacementChance(Game game, Site town, int chance) => chance;
}

internal static class SocialServices
{
    sealed record Lot(int Compact, int Slum, int Town, Facility_Behavior? Handler);
    static readonly Dictionary<Facility, Lot> plots = [];
    internal static int Hearsay, Investigation, Lesson, Appraisal, PerLevel, ExtraLevels, Certainty, Flasia;
    internal static readonly List<Offer> Offers = [];

    internal sealed record Offer(string Id, string Name, string Info, string? Guild, Role? Role,
        Facility? Facility, bool Broker, int Required, int Gold, int Start, int End, int Affinity,
        string? Skill, string? Effect, int Power, string? Note, bool Once, Service_Behavior? Handler)
    {
        public bool Visible(Game g, Actor? a, Branch? b)
        {
            var p = g.Player;
            int hour = g.Minute / 60;
            if (!p.Alive || p.Unconscious || (Start < End ? hour < Start || hour >= End : hour < Start && hour >= End) ||
                Once && p.FieldNotes.Any(n => n.Topic == "Service/" + Id)) return false;
            if (Guild != null)
            {
                if (a != null || b == null || b.Guild != Guild || !Guilds.Available(g, b, GuildService.Custom)) return false;
            }
            else if (b != null || a == null || !a.Alive || a.Hostile || a.Detained || a.Affinity < Required ||
                     a.Unconscious || a.Role == Resanagia.Role.Beast || Role == null && a.Role == Resanagia.Role.Animal ||
                     !Errands.CanSpeak(g, a) || Broker && !a.Informant ||
                     Role != null && a.Role != Role || Facility != null && a.Facility != Facility) return false;
            return Handler == null || SocietyExtensions.Call(g, Handler, () => Handler.Available(g, a, b), false);
        }

        internal bool Perform(Game g, Actor? a, Branch? b)
        {
            if (!Visible(g, a, b)) return false;
            var p = g.Player;
            if (p.Gold < Gold) { g.Log(Loc.T("Log.Guilds.Pay.01", Gold)); return false; }
            if (Handler != null && !SocietyExtensions.Call(g, Handler, () => Handler.Execute(g, a, b), false)) return false;
            p.Gold -= Gold;
            if (a != null)
            {
                a.Gold += Gold;
                a.Affinity = Math.Clamp(a.Affinity + Affinity, -100, 100);
            }
            if (Note != null || Once)
            {
                string topic = "Service/" + Id;
                if (!p.FieldNotes.Any(n => n.Topic == topic)) p.FieldNotes.Add(new(topic, Name, Note ?? Info));
            }
            if (Skill != null) ModApi.PracticeAction(g, p, Skill);
            if (Effect != null) ModApi.ApplyEffect(g, p, Effect, Power, a ?? p, true);
            g.Log(Note ?? Name);
            if (a?.Informant == true && ModHooks.Active) ModHooks.Information(g, a, Id, Gold);
            return true;
        }
    }

    internal static int Chance(Game g, Site site, Facility facility)
    {
        var rule = plots[facility];
        int chance = site.Compact ? rule.Compact : site.Kind == SiteKind.Slum ? rule.Slum : rule.Town;
        return rule.Handler is not { } h ? chance : Math.Clamp(SocietyExtensions.Call(g, h,
            () => h.PlacementChance(g, site, chance), chance), 0, 100);
    }

    internal static void Load()
    {
        var root = XmlData.Root("Services.xml", "Services");
        root.Only("hearsay", "investigation", "lesson", "appraisal", "perLevel", "extraLevels", "certainty", "flasia");
        Hearsay = root.Number("hearsay", 0, 10000);
        Investigation = root.Number("investigation", 0, 10000);
        Lesson = root.Number("lesson", 0, 10000);
        Appraisal = root.Number("appraisal", 0, 10000);
        PerLevel = root.Number("perLevel", 0, 10000);
        ExtraLevels = root.Number("extraLevels", 0, 200);
        Certainty = root.Number("certainty", 0, 100);
        Flasia = root.Number("flasia", 1, 10000);
        Offers.Clear();
        plots.Clear();
        foreach (var e in root.Elements())
        {
            string id = e.Required("id");
            if (e.HasElements) throw e.Error("子要素を指定できません。");
            if (e.Name == "Lot")
            {
                e.Only("id", "compact", "slum", "town", "class");
                var facility = e.Choice<Facility>("id");
                if (facility is Facility.None or Facility.Barracks or Facility.Home or Facility.Market ||
                    !plots.TryAdd(facility, new(e.Number("compact", 0, 100), e.Number("slum", 0, 100),
                        e.Number("town", 0, 100), ModHooks.Bind<Facility_Behavior>(e))))
                    throw e.Error($"施設 {id} の種別・重複を確認してください。");
                continue;
            }
            if (e.Name != "Service" || Offers.Any(s => s.Id == id)) throw e.Error($"不明な定義または重複 {id}");
            Offers.Add(Read(e));
        }
        foreach (var f in Enum.GetValues<Facility>().Except([Facility.None, Facility.Barracks, Facility.Home, Facility.Market]))
            if (!plots.ContainsKey(f)) throw root.Error($"施設 {f} の Lot が必要です。");
        foreach (var guild in Guilds.Rules.Values.Where(r => r.Service == GuildService.Custom))
            if (!Offers.Any(s => s.Guild == guild.Id)) throw root.Error($"ギルド {guild.Id} の Service が必要です。");
    }

    internal static Offer Read(XElement e)
    {
        e.Only("id", "name", "info", "guild", "role", "facility", "broker", "required", "fee", "start", "end",
            "affinity", "skill", "effect", "power", "note", "once", "class");
        string id = e.Required("id");
        string Tr(string field) => Loc.Xml("Services", id, field, e.Required(field));
        var skill = e.IfPresent("skill");
        var effect = e.IfPresent("effect");
        var guild = e.IfPresent("guild");
        int start = e.IntOr("start", 0, 0, 23), end = e.IntOr("end", 24, 0, 24);
        var role = e.Optional<Role>("role");
        var facility = e.Optional<Facility>("facility");
        if (skill != null && !ModApi.ActionSkills.Contains(skill) ||
            effect != null && !SharedEffects.TryResolve(effect, out _) || start == end ||
            guild != null && (!Guilds.Rules.TryGetValue(guild, out var rule) || rule.Service != GuildService.Custom ||
                role != null || facility != null || e.Flag("broker") || e.Attribute("affinity") != null || e.Attribute("required") != null))
            throw e.Error($"サービス {id} の技能・効能・時間・ギルドを確認してください。");
        return new(id, Tr("name"), Tr("info"), guild, role, facility, e.Flag("broker"),
            e.IntOr("required", -100, -100, 100), e.IntOr("fee", guild == null ? 0 : Guilds.Rules[guild].Fee, 0, 100000),
            start, end, e.IntOr("affinity", 0, -100, 100), skill, effect, e.IntOr("power", 1, 1, 999),
            e.Attribute("note") == null ? null : Tr("note"), e.Flag("once"), ModHooks.Bind<Service_Behavior>(e));
    }
}
