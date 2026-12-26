namespace Resanagia;

public sealed record HeardStory(long Turn, string Topic, string Text);

public partial class Game
{
    public Dictionary<int, HeardStory> LastStories = [];
}

public partial class Rumor
{
    // Witnesses know the subject. Sources are those already interviewed.
    public List<int> Witnesses = [];
    public string Subject = "";
    public int EventYear;
    public bool IsDragon;
    public int LocationAnchorId;
    internal bool IsLocation => LocationAnchorId != 0;
    public string DisplayName(Game g) => IsLocation ? Society.LocationTitle(g, this) :
        Perception.Hidden(g, ActorId) ? Loc.T("Text.SocietyRumors.DisplayName.01") : Name;
}

public static partial class Society
{
    static void RecordLegends(Game g, Site? site = null)
    {
        foreach (var a in g.Actors.Where(a => a.Alive && (site == null || a.SiteId == site.Id)
            && (a.IsBoss || a.Role is Role.Boss or Role.Giant or Role.Demon or Role.Beast))
            .OrderByDescending(a => a.Role == Role.Boss))
        {
            if (g.Site(a.SiteId)?.IsFlasia == true || g.Rumors.Any(r => r.ActorId == a.Id)) continue;
            bool dragon = a.Role == Role.Boss;
            string subject = dragon ? "不老不死の竜" : a.Species;
            g.Rumors.Add(new()
            {
                Name = a.IdentityLabel(),
                Subject = subject,
                IsDragon = dragon,
                EventYear = a.BossYear,
                ActorId = a.Id,
                SiteId = a.SiteId,
                X = a.X,
                Y = a.Y,
                Z = a.Z,
                Detail = dragon ? "水色のＤ。ブレスは耐性を無視して部位を傷つける。"
                    : a.IsBoss ? Loc.T("Boss.Rumor", a.BossYear, g.Site(a.SiteId)?.Name, a.SpeciesLabel)
                    : $"{a.Resist}に強い。技は{string.Join("・", a.Skills.Select(SharedEffects.SkillName))}。"
            });
        }
        foreach (var i in g.Ground.Where(i => i.Rarity == Rarity.Unique && i.Kind != Kind.Blood))
        {
            int source = g.At(i.X, i.Y, i.Z).SiteId;
            if ((site != null && site.Id != source) || g.Site(source)?.IsFlasia == true || g.Rumors.Any(r => r.ItemId == i.Id)) continue;
            g.Rumors.Add(new()
            {
                Name = i.Name,
                Subject = i.Kind switch
                {
                    Kind.Weapon => "唯一の武器",
                    Kind.Armor => "唯一の防具",
                    Kind.Potion => "尽きない薬",
                    Kind.Scroll => "不思議な巻物",
                    Kind.Container => "伝説の鞄",
                    _ => "唯一品"
                },
                ItemId = i.Id,
                SiteId = source,
                X = i.X,
                Y = i.Y,
                Z = i.Z,
                EventYear = i.Year,
                Detail = $"{i.Origin}「{i.Appearance}」を探せ。"
            });
        }
    }

    static void PlaceReport(Game g, Site site)
    {
        if (site.IsFlasia) return;
        bool lost = site.Kind == SiteKind.Ruin;
        int year = lost ? site.Ruined : site.Founded;
        if (g.Rumors.Any(r => !r.IsLocation && r.SiteId == site.Id && r.EventYear == year && r.ItemId == 0 && r.ActorId == 0)) return;
        var entry = g.History.FirstOrDefault(e => e.SiteId == site.Id && e.Year == year &&
            (!lost || e.IsRuin));
        g.Rumors.Add(new()
        {
            Name = site.Name + (lost ? "の最期" : "の由来"),
            Subject = lost ? "滅びた集落" : site.Kind == SiteKind.Tower ? "塔" : "建造物",
            SiteId = site.Id,
            X = site.X,
            Y = site.Y,
            EventYear = year,
            Detail = Strongholds.Note(site) + (entry?.Text ?? (lost ? site.Description : site.Origin))
        });
    }

    public static void SeedRumors(Game g)
    {
        RecordLegends(g);
        foreach (var site in g.Sites.Where(s => s.Kind == SiteKind.Ruin)) PlaceReport(g, site);
        foreach (var site in g.Sites.Where(s => s.Kind == SiteKind.Tower && s.Wizard)) PlaceReport(g, site);
        foreach (Site town in g.Sites.Where(s => s.IsTown)) AssignKnowledge(g, town);
        InformWizards(g);
    }

    // New places are integrated without recalculating old reports or their witnesses.
    public static void NewReports(Game g, Site site)
    {
        if (site.IsFlasia) return;
        int start = g.Rumors.Count;
        if (start == 0) return;
        RecordLegends(g, site);
        PlaceReport(g, site);
        if (g.Rumors.Count == start) return;
        foreach (Site town in g.Sites.Where(s => s.IsTown)) AssignKnowledge(g, town, start);
        InformWizards(g);
    }

    static void InformWizards(Game g)
    {
        foreach (var wizard in g.Actors.Where(a => a.Alive && a.Facility == Facility.Magic && g.Site(a.SiteId)?.Kind == SiteKind.Tower))
            foreach (var topic in g.Rumors)
                if (!topic.Witnesses.Contains(wizard.Id)) topic.Witnesses.Add(wizard.Id);
    }

    static void AssignKnowledge(Game g, Site site, int start = 0)
    {
        if (g.Rumors.Count == 0) return;
        var people = g.Actors.Where(a => a.SiteId == site.Id && a.Alive && !a.Hostile &&
            a.Role is Role.Resident or Role.Merchant or Role.Guard or Role.Recruit).ToList();
        if (people.Count == 0) return;
        int next = g.Roll(people.Count);
        foreach (var r in g.Rumors.Skip(start))
        {
            if (r.IsDragon)
            {
                foreach (var p in people) r.Witnesses.Add(p.Id);
                continue;
            }
            // Even obscure reports have a witness in every town. Reports about the
            // region get enough witnesses to corroborate the story without travel.
            int distance = Math.Max(Math.Abs(site.X - r.X), Math.Abs(site.Y - r.Y));
            int count = Math.Min(people.Count, distance <= 75 ? 3 : 1);
            for (int j = 0; j < count; ++j)
                r.Witnesses.Add(people[next++ % people.Count].Id);
        }
    }

    static string Direction(int dx, int dy)
    {
        string vertical = Math.Abs(dy) * 2 < Math.Abs(dx) || dy == 0 ? "" : dy < 0 ? Loc.T("Text.SocietyRumors.Direction.01") : Loc.T("Text.SocietyRumors.Direction.02");
        string horizontal = Math.Abs(dx) * 2 < Math.Abs(dy) || dx == 0 ? "" : dx < 0 ? Loc.T("Text.SocietyRumors.Direction.03") : Loc.T("Text.SocietyRumors.Direction.04");
        return vertical + horizontal;
    }

    public static string RumorText(Game g, Rumor r)
    {
        if (r.Level < 1) return Loc.T("Text.SocietyRumors.RumorText.01");
        if (r.IsLocation)
        {
            string place = LocationText(g, r);
            return r.Level == 3 && g.Site(r.SiteId) is { IsFlasia: true } flasia
                ? place + "\n" + Loc.T("FlasiaLead.Details", flasia.MinLevel, FlasiaDeadline(g))
                : place;
        }
        bool hidden = Perception.Hidden(g, r.ActorId);
        string subject = hidden ? Loc.T("Text.SocietyRumors.RumorText.02") : r.Subject;
        string compass = Direction(r.X - Game.W / 2, r.Y - Game.H / 2);
        string region = compass.Length == 0 ? Loc.T("Text.SocietyRumors.RumorText.03") : Loc.T("Text.SocietyRumors.RumorText.04", compass);
        if (r.Level == 1) return Loc.T("Text.SocietyRumors.RumorText.05", region, subject);
        if (r.Level == 2)
        {
            Site? near = g.Sites.Where(s => s.IsTown).MinBy(s => Math.Abs(s.X - r.X) + Math.Abs(s.Y - r.Y));
            if (near == null) return Loc.T("Text.SocietyRumors.RumorText.06", region, subject);
            string where = Direction(r.X - near.X, r.Y - near.Y);
            int d = Math.Max(Math.Abs(near.X - r.X), Math.Abs(near.Y - r.Y));
            return Loc.T("Text.SocietyRumors.RumorText.07", near.Name, where, Math.Max(10, (d + 5) / 10 * 10), subject);
        }
        var site = g.Site(r.SiteId);
        string origin = site?.Name ?? Loc.T("Text.SocietyRumors.RumorText.08", region);
        string date = r.EventYear > 0 ? Loc.T("Text.SocietyRumors.RumorText.09", r.EventYear) : "";
        string floor = Game.LevelName(r.Z);
        string detail = hidden ? Loc.T("Text.SocietyRumors.RumorText.10") : r.ActorId != 0 && (g.CreatureRecords.GetValueOrDefault(r.ActorId)?.Stage ?? 0) < 2
            ? Loc.T("Text.SocietyRumors.RumorText.11", r.Name) : r.Detail;
        if (r.Z != 0 && site != null)
        {
            string entrance = g.Player.Z == 0 ? $"（{Game.BearingFrom(g.Player.X, g.Player.Y, site.X, site.Y)}）" : "";
            string area = r.X == site.X && r.Y == site.Y ? Loc.T("Text.SocietyRumors.RumorText.12") : Loc.T("Text.SocietyRumors.RumorText.13", Game.BearingFrom(site.X, site.Y, r.X, r.Y));
            return Loc.T("Text.SocietyRumors.RumorText.14", origin, entrance, floor, area, date, detail);
        }
        string bearing = g.Player.Z == r.Z ? $"  {Game.BearingFrom(g.Player.X, g.Player.Y, r.X, r.Y)}" : "";
        return $"{origin}  {floor}{bearing}\n{date}{detail}";
    }

    public const int GossipInterval = 2 * Game.TurnsPerDay;
    public const int DragonWait = 10 * Game.TurnsPerDay;

    public static int DragonStage(Game g) => g.Rumors.Find(r => r.IsDragon) switch
    {
        null => 0,
        { Obsolete: true } => 3,
        var report => report.Level
    };

    // The main clues are milestones in this world's journey. Neither expertise
    // nor extra witnesses can advance them before the player meets the condition.
    static Rumor? NextDragonClue(Game g, Actor npc)
    {
        var dragon = g.Rumors.Find(r => r.IsDragon && !r.Obsolete && r.Level < 3);
        if (dragon == null) return null;
        bool resident = npc.Role is Role.Resident or Role.Merchant or Role.Guard or Role.Recruit &&
            g.Site(npc.SiteId)?.IsTown == true && g.At(npc.X, npc.Y, npc.Z).SiteId == npc.SiteId;
        if (!resident && !dragon.Witnesses.Contains(npc.Id)) return null;
        return dragon.Level switch
        {
            0 => dragon,
            1 when g.Turn >= DragonWait => dragon,
            2 when resident && Errands.CompletedIn(g, npc.SiteId) >= Errands.DragonClueThreshold => dragon,
            _ => null
        };
    }

    internal static string ConversationHint(Game g, Actor npc)
    {
        var clue = NextDragonClue(g, npc);
        if (clue is { Level: 2 }) return Loc.T("Talk.Thanks", g.Site(npc.SiteId)!.Name);
        if (clue != null) return Loc.T("Talk.Dragon");
        if (g.LastStories.TryGetValue(npc.Id, out var story) && g.Turn - story.Turn < GossipInterval)
        {
            long remaining = (story.Turn + GossipInterval - g.Turn) * Game.MinutesPerTurn;
            return Loc.T("Talk.Repeat", remaining / 60, remaining % 60);
        }
        return Loc.T("Talk.New");
    }

    public static bool Talk(Game g, Actor npc)
    {
        if (!CanSpeak(g, npc)) return false;
        if (npc.Role is Role.Animal or Role.Beast || npc.Role == Role.Monster && Family.Child(npc))
            return Fail(g, Loc.T("Log.SocietyRumors.Talk.01"));
        if (npc.Role == Role.Captive) return Fail(g, Loc.T("Log.SocietyRumors.Talk.02"));
        if (npc.Affinity < -10) return Fail(g, Loc.T("Log.SocietyRumors.Talk.03"));
        int previous = npc.Affinity;
        int welcome = Math.Clamp(2 + Personality.Change(npc, TraitEffect.Conversation), 1, 10);
        npc.Affinity = Math.Min(100, previous + welcome + Talents.Rapport(g.Player));
        var dragon = NextDragonClue(g, npc);
        var last = g.LastStories.GetValueOrDefault(npc.Id);
        bool repeat = dragon == null && last != null && g.Turn - last.Turn < GossipInterval;
        if (!repeat || npc.Affinity > previous)
        {
            Talents.Train(g, g.Player, Talent.交渉);
            Stats.Gain(g, g.Player, Stat.魅力, 4);
        }
        if (repeat)
        {
            g.Log(last!.Text);
            return true;
        }

        // Roll only for fresh, ordinary conversations. Neither a repeat nor a
        // dragon milestone can displace the speaker's cached story.
        var topic = dragon;
        string key = "";
        string text = "";
        if (dragon == null)
        {
            int roll = g.Roll(5);
            if (roll == 0)
            {
                text = Loc.T("Rumor.Speech", npc.DisplayName(g), SmallTalk.Line(g, npc));
                g.LastStories[npc.Id] = new(g.Turn, $"smalltalk/{g.Turn}", text);
                g.Log(text);
                return true;
            }
            topic = LocationLead(g, npc, introduce: roll == 1);
            if (topic == null)
            {
                var pool = g.Rumors.Where(r => !r.IsDragon && !r.IsLocation && !r.Obsolete && r.Level < 3 &&
                    r.Witnesses.Contains(npc.Id) && !r.Sources.Contains(npc.Id)).ToArray();
                if (pool.Length > 0) topic = g.Pick(pool);
            }
        }
        if (topic is { IsLocation: true })
        {
            topic.Sources.Add(npc.Id);
            topic.Level++;
            key = $"location/{topic.SiteId}";
            text = Loc.T("Rumor.Speech", npc.DisplayName(g), RumorText(g, topic));
        }
        else if (topic != null)
        {
            if (!topic.Sources.Contains(npc.Id)) topic.Sources.Add(npc.Id);
            int weight = topic.IsDragon ? 1 : npc.Knowledge == 3 ? 3 :
                Math.Clamp(npc.Knowledge + (npc.Affinity >= 30 ? 1 : 0), 1, 2);
            topic.Level = Math.Min(3, topic.Level + weight);
            string certainty = Loc.T("Talk.Stage." + topic.Level);
            if (topic.IsDragon && topic.Level == 3) text = Loc.T("Talk.Thanks", g.Site(npc.SiteId)!.Name) + "\n";
            text += Loc.T("Log.SocietyRumors.Talk.04", npc.DisplayName(g), certainty, topic.DisplayName(g)) + "\n" +
                RumorText(g, topic);
        }
        if (dragon == null && topic?.IsLocation != true)
        {
            var lesson = TownGossip.Learn(g, npc, last?.Topic ?? "");
            if (lesson.Key != "")
            {
                key = lesson.Key;
                text += (text.Length == 0 ? "" : "\n") + lesson.Text;
            }
        }
        if (text.Length == 0)
        {
            var home = g.Site(npc.SiteId);
            var local = g.History.Where(e => home != null && e.Text.Contains(home.Name)).ToList();
            string tale = local.Count == 0 || g.Roll(2) == 0 ? npc.Background : g.Pick(local).Text;
            text = $"{npc.DisplayName(g)}「{tale}」";
        }
        else Stats.Gain(g, g.Player, Stat.知力, 4);
        // The one-off dragon clues do not replace a speaker's ordinary gossip
        // or start a second cooldown. A repeat must never replay the dragon clue.
        if (dragon == null) g.LastStories[npc.Id] = new(g.Turn, key, text);
        g.Log(text);
        return true;
    }

    public static void UpdateRumors(Game g)
    {
        foreach (var r in g.Rumors)
        {
            if (r.Obsolete) continue;
            if (r.IsLocation && g.VisitedSites.Contains(r.SiteId))
            {
                r.Level = 3;
                r.Obsolete = true;
            }
            if (r.ActorId != 0 && g.Actors.Find(a => a.Id == r.ActorId) is { Alive: false }) r.Obsolete = true;
            if (r.ItemId != 0 && (Equipped(g.Player).Any(i => i.Id == r.ItemId) ||
                g.Player.Bag.Exists(i => i.Id == r.ItemId && !Markets.Unpaid(i)))) r.Obsolete = true;
        }
    }
}
