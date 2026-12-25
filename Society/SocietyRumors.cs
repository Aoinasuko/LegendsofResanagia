namespace Resanagia;

public partial class Rumor
{
    // Witnesses know the subject. Sources are those already interviewed.
    public List<int> Witnesses = [];
    public string Subject = "";
    public int EventYear;
    public string DisplayName(Game g) => Perception.Hidden(g, ActorId) ? "何か" : Name;
}

public static partial class Society
{
    static void RecordLegends(Game g, Site? site = null)
    {
        foreach (var a in g.Actors.Where(a => a.Alive && (site == null || a.SiteId == site.Id)
            && a.Role is Role.Boss or Role.Giant or Role.Demon or Role.Beast)
            .OrderByDescending(a => a.Role == Role.Boss))
        {
            if (g.Rumors.Any(r => r.ActorId == a.Id)) continue;
            bool dragon = a.Role == Role.Boss;
            string subject = dragon ? "不老不死の竜" : a.Species;
            g.Rumors.Add(new()
            {
                Name = $"{subject}・{a.Name}",
                Subject = subject,
                ActorId = a.Id,
                SiteId = a.SiteId,
                X = a.X,
                Y = a.Y,
                Z = a.Z,
                Detail = dragon ? "水色のＤ。ブレスは耐性を無視して部位を傷つける。"
                    : $"{a.Resist}に強い。技は{string.Join("・", a.Skills.Select(SharedEffects.SkillName))}。"
            });
        }
        foreach (var i in g.Ground.Where(i => i.Rarity == Rarity.Unique && i.Kind != Kind.Blood))
        {
            int source = g.At(i.X, i.Y, i.Z).SiteId;
            if ((site != null && site.Id != source) || g.Rumors.Any(r => r.ItemId == i.Id)) continue;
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
        bool lost = site.Kind == SiteKind.Ruin;
        int year = lost ? site.Ruined : site.Founded;
        if (g.Rumors.Any(r => r.SiteId == site.Id && r.EventYear == year && r.ItemId == 0 && r.ActorId == 0)) return;
        var entry = g.History.FirstOrDefault(e => e.SiteId == site.Id && e.Year == year &&
            (!lost || e.Text.Contains("滅びた")));
        g.Rumors.Add(new()
        {
            Name = site.Name + (lost ? "の最期" : "の由来"),
            Subject = lost ? "滅びた集落" : site.Kind == SiteKind.Tower ? "塔" : "建造物",
            SiteId = site.Id,
            X = site.X,
            Y = site.Y,
            EventYear = year,
            Detail = entry?.Text ?? (lost ? site.Description : site.Origin)
        });
    }

    public static void SeedRumors(Game g)
    {
        RecordLegends(g);
        foreach (var site in g.Sites.Where(s => s.Kind == SiteKind.Ruin).Take(8)) PlaceReport(g, site);
        foreach (var site in g.Sites.Where(s => s.Kind == SiteKind.Tower && s.Wizard)) PlaceReport(g, site);
        foreach (Site town in g.Sites.Where(s => s.IsTown)) AssignKnowledge(g, town);
        InformWizards(g);
    }

    // New places are integrated without recalculating old reports or their witnesses.
    public static void NewReports(Game g, Site site)
    {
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
            if (r.Subject == "不老不死の竜")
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
        string vertical = Math.Abs(dy) * 2 < Math.Abs(dx) || dy == 0 ? "" : dy < 0 ? "北" : "南";
        string horizontal = Math.Abs(dx) * 2 < Math.Abs(dy) || dx == 0 ? "" : dx < 0 ? "西" : "東";
        return vertical + horizontal;
    }

    public static string RumorText(Game g, Rumor r)
    {
        if (r.Level < 1) return "手掛かりなし";
        bool hidden = Perception.Hidden(g, r.ActorId);
        string subject = hidden ? "何か" : r.Subject;
        string compass = Direction(r.X - Game.W / 2, r.Y - Game.H / 2);
        string region = compass.Length == 0 ? "世界の中央" : $"世界の{compass}側";
        if (r.Level == 1) return $"{region}に伝わる{subject}の噂。";
        if (r.Level == 2)
        {
            Site? near = g.Sites.Where(s => s.IsTown).MinBy(s => Math.Abs(s.X - r.X) + Math.Abs(s.Y - r.Y));
            if (near == null) return $"{region}の{subject}。";
            string where = Direction(r.X - near.X, r.Y - near.Y);
            int d = Math.Max(Math.Abs(near.X - r.X), Math.Abs(near.Y - r.Y));
            return $"{near.Name}から{where}へ約{Math.Max(10, (d + 5) / 10 * 10)}歩。{subject}の記録あり。";
        }
        var site = g.Site(r.SiteId);
        string origin = site?.Name ?? $"{region}の野生地";
        string date = r.EventYear > 0 ? $"{r.EventYear}年、" : "";
        string floor = Game.LevelName(r.Z);
        string detail = hidden ? "何かの目撃記録。正体は不明。" : r.ActorId != 0 && (g.CreatureRecords.GetValueOrDefault(r.ActorId)?.Stage ?? 0) < 2
            ? $"{r.Name}の目撃記録。耐性や技は未確認。" : r.Detail;
        if (r.Z != 0 && site != null)
        {
            string entrance = g.Player.Z == 0 ? $"（{Game.BearingFrom(g.Player.X, g.Player.Y, site.X, site.Y)}）" : "";
            string area = r.X == site.X && r.Y == site.Y ? "中央" : $"中央から{Game.BearingFrom(site.X, site.Y, r.X, r.Y)}";
            return $"{origin}  地表の階段{entrance}から{floor}へ。\nその階の{area}。{date}{detail}";
        }
        string bearing = g.Player.Z == r.Z ? $"  {Game.BearingFrom(g.Player.X, g.Player.Y, r.X, r.Y)}" : "";
        return $"{origin}  {floor}{bearing}\n{date}{detail}";
    }

    public static bool Talk(Game g, Actor npc)
    {
        if (!CanSpeak(g, npc)) return false;
        if (npc.Role is Role.Animal or Role.Beast) return Fail(g, "こちらの言葉は通じない。");
        if (npc.Role == Role.Captive) return Fail(g, "「縄をほどいてくれないか」");
        if (npc.Affinity < -10) return Fail(g, "「話すことはない」 贈り物で信頼を取り戻そう。");
        int previous = npc.Affinity;
        int welcome = Math.Clamp(2 + Personality.Change(npc, TraitEffect.Conversation), 1, 10);
        npc.Affinity = Math.Min(100, previous + welcome + Talents.Rapport(g.Player));
        var topic = g.Rumors.FirstOrDefault(r => !r.Obsolete && r.Level < 3 &&
            r.Witnesses.Contains(npc.Id) && !r.Sources.Contains(npc.Id));
        if (topic != null || npc.Affinity > previous)
        {
            Talents.Train(g, g.Player, Talent.交渉);
            Stats.Gain(g, g.Player, Stat.魅力, 4);
        }
        if (topic == null)
        {
            var home = g.Site(npc.SiteId);
            var local = g.History.Where(e => home != null && e.Text.Contains(home.Name)).ToList();
            string tale = local.Count == 0 || g.Roll(2) == 0 ? npc.Background : g.Pick(local).Text;
            g.Log($"{npc.DisplayName(g)}「{tale}」");
            return true;
        }
        topic.Sources.Add(npc.Id);
        Stats.Gain(g, g.Player, Stat.知力, 4);
        int weight = npc.Knowledge == 3 ? 3 : Math.Clamp(npc.Knowledge + (npc.Affinity >= 30 ? 1 : 0), 1, 2);
        topic.Level = Math.Min(3, topic.Level + weight);
        string certainty = topic.Level switch { 1 => "曖昧", 2 => "明確", _ => "確実" };
        g.Log($"{npc.DisplayName(g)}の証言【{certainty}】{topic.DisplayName(g)}");
        g.Log(RumorText(g, topic));
        return true;
    }

    public static void UpdateRumors(Game g)
    {
        foreach (var r in g.Rumors)
        {
            if (r.Obsolete) continue;
            if (r.ActorId != 0 && g.Actors.Find(a => a.Id == r.ActorId) is { Alive: false }) r.Obsolete = true;
            if (r.ItemId != 0 && (Equipped(g.Player).Any(i => i.Id == r.ItemId) ||
                g.Player.Bag.Exists(i => i.Id == r.ItemId && !Markets.Unpaid(i)))) r.Obsolete = true;
        }
    }
}
