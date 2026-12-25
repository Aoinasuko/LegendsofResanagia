using System.Xml.Linq;

namespace Resanagia;

internal static class PersonalityChecks
{
    internal static void Check(bool ok, string why)
    {
        if (!ok) throw new InvalidOperationException("性格 / " + why);
    }

    static void Extension()
    {
        var root = XmlData.Root("Personality.xml", "Personality");
        var extra = XElement.Parse("""<Axis id="testPromise" left="律儀" right="気まぐれ" weight="100" effect="Gift" amount="-3"/>""");
        root.AddFirst(extra);
        try
        {
            var g = new Game { Seed = 231 };
            var original = new Actor { Role = Role.Resident, Id = 17 };
            Personality.Assign(g, original);
            Personality.Read(root);
            var person = new Actor { Role = original.Role, Id = original.Id };
            Personality.Assign(g, person);
            Check(person.Traits.Count == original.Traits.Count + 1 &&
                original.Traits.All(p => person.Traits[p.Key] == p.Value), "追加しても既存の軸は変わらない");
            foreach (string key in person.Traits.Keys) person.Traits[key] = 0;
            person.Traits["testPromise"] = -100;
            Check(Personality.Summary(person).Contains("律儀") && Personality.Change(person, TraitEffect.Gift) == 3,
                "追加した軸が表示され、補正に参加");
            void Invalid(string reason)
            {
                try { Personality.Read(root); }
                catch (InvalidDataException) { return; }
                Check(false, reason);
            }
            extra.SetAttributeValue("id", original.Traits.Keys.First());
            Invalid("重複した軸");
            extra.SetAttributeValue("id", "testPromise");
            extra.SetAttributeValue("weight", 0);
            Invalid("不正な相性の重み");
            extra.SetAttributeValue("weight", 1);
            extra.SetAttributeValue("effect", "Missing");
            Invalid("不明な効果");
        }
        finally { Personality.Load(); }
    }

    public static void Run()
    {
        Extension();
        TownFightChecks.Run();
        var g = new Game { Seed = 7192, Year = 501 };
        var town = new Site { Id = g.Id(), X = 100, Y = 100, Name = "水ノ里", Kind = SiteKind.Village };
        g.Sites.Add(town);
        var p = g.Player;
        p.Id = g.Id(); p.X = p.Y = 100; p.Name = "リア";
        var a = FamilyChecks.Mate(g, p, "人間");
        var b = FamilyChecks.Mate(g, p, "人間");
        b.Name = "ナギ"; b.X = 99;
        a.SiteId = b.SiteId = town.Id;
        a.Affinity = b.Affinity = 0;
        Check(Personality.Axes.Length >= 10 && a.Traits.Count == Personality.Axes.Length &&
            a.Traits.Values.All(v => v is >= -100 and <= 100) && !a.Traits.SequenceEqual(b.Traits), "個体ごとの性格");
        Check(Personality.Summary(p) == "", "新しい旅人には自動付与しない");
        uint state = g.State;
        var twin = new Actor { Id = a.Id, Role = a.Role };
        Personality.Assign(g, twin);
        Check(state == g.State && twin.Traits.SequenceEqual(a.Traits), "乱数状態を進めず再現");
        foreach (var axis in Personality.Axes) a.Traits[axis.Id] = 1;
        a.Traits["order"] = 96; a.Traits["patience"] = 92; a.Traits["sociability"] = -98;
        Check(Personality.Summary(a).Trim() == "性格    社交的・混沌・怒りやすい", "中心から離れた三つだけを順に表示");
        foreach (var axis in Personality.Axes)
        {
            a.Traits[axis.Id] = -100;
            b.Traits[axis.Id] = axis.Complementary ? -100 : 100;
            twin.Traits[axis.Id] = -b.Traits[axis.Id];
        }
        Check(Personality.Compatibility(a, twin) == 100 && Personality.Compatibility(a, b) == 0 &&
            Personality.Compatibility(b, a) == 0, "通常軸と補完軸、相性の対称性");
        Check(Personality.FirstImpression(a, twin, 20) > Personality.FirstImpression(a, b, 20) &&
            Personality.Friendship(a, twin, 20) > Personality.Friendship(a, b, 20), "親しさの初期値と変化");
        Check(Personality.FirstImpression(a, b, -15) <= Personality.FeudThreshold &&
            Personality.FirstImpression(a, twin, -15) > Personality.FeudThreshold, "相性と過去の不和から因縁が生まれる");
        Check(Personality.Reward(a, 50) == 60 && Personality.Reward(b, 50) == 40 &&
            Personality.Change(a, TraitEffect.Restock) == -1 && Personality.Change(b, TraitEffect.Restock) == 1,
            "報酬と入荷の差");
        Check(Society.Talk(g, a) && Society.Talk(g, b) && a.Affinity > b.Affinity, "社交性による会話の差");
        p.Bag.AddRange([ItemDefinitions.Supply(g, "rations"), ItemDefinitions.Supply(g, "rations")]);
        a.Affinity = b.Affinity = 0;
        Check(Society.Gift(g, a) && Society.Gift(g, b) && a.Affinity > b.Affinity, "贈り物への反応");
        Family.Generate(g);
        a.Bonds![b.Id] = b.Bonds![a.Id] = 0;
        g.Day += 30;
        Family.Day(g);
        int low = a.Bonds[b.Id];
        a.Bonds[b.Id] = b.Bonds[a.Id] = 0;
        b.Traits = new(twin.Traits);
        g.FamilyDay -= 30;
        Family.Day(g);
        Check(a.Bonds[b.Id] > low && b.Bonds[a.Id] == a.Bonds[b.Id], "同じ季節の同性住民同士で相性が交友に反映");
        a.Affinity = b.Affinity = 0;
        a.Traits["patience"] = 100;
        b.Traits["order"] = 100;
        Sim.Provoke(g, new() { Id = g.Id(), SiteId = town.Id, Role = Role.Resident });
        Check(a.Affinity == -38 && b.Affinity == -12, "目撃者の怒りの違い");
        string path = Path.Combine(Path.GetTempPath(), $"personality-{Guid.NewGuid():N}.lor");
        try
        {
            var save = new Store(path);
            save.Save(g);
            var copy = save.Load();
            var ca = copy.Actors.Single(x => x.Id == a.Id);
            var cb = copy.Actors.Single(x => x.Id == b.Id);
            Check(ca.Traits.SequenceEqual(a.Traits) && Personality.Compatibility(ca, cb) == Personality.Compatibility(a, b)
                && ca.Bonds![cb.Id] == a.Bonds[b.Id], "性格・相性・親しさの保存");
        }
        finally { File.Delete(path); }
    }
}

internal sealed partial class Adventure
{
    internal void CheckPersonality(string folder, bool preview)
    {
        g = store.Load(); active = true; page = Page.Play;
        var home = g.Sites[0];
        var tavern = Doors(home).First(d => d.Type == Facility.Tavern);
        var host = g.Actors.Single(a => a.SiteId == home.Id && a.Role == Role.Merchant && a.Facility == Facility.Tavern);
        (P.X, P.Y, P.Z) = (tavern.X, tavern.Y, 0);
        void Focus(string term)
        {
            int index = rows.FindIndex(r => r.Name.Contains(term));
            PersonalityChecks.Check(index >= 0 && page == Page.List, title + " に " + term + " がない");
            Key(Keys.Home);
            for (int i = 0; i < index; i++) Key(Keys.Down);
        }
        PersonalityChecks.Check(g.Actors.All(a => a.Traits.Count == Personality.Axes.Length), "世界中の NPC に性格がある");
        var rival = g.Actors.First(a => a.SiteId == home.Id && a.Role == Role.Resident && a.SpouseId != host.Id);
        (host.Bonds ??= [])[rival.Id] = Personality.FeudThreshold;
        Key(Keys.T); Focus(host.Name);
        PersonalityChecks.Check(rows[cursor].Text.Contains(Personality.Summary(host)), "会話相手のプロフィール");
        Key(Keys.Enter); Focus("家族と交友関係"); Key(Keys.Enter); Focus("相性 ");
        PersonalityChecks.Check(rows[cursor].Text.Contains("との相性") && rows[cursor].Text.Contains("性格"), "住民同士の相性");
        PersonalityChecks.Check(rows.Any(r => r.Name.Contains("険悪") && r.Text.Contains("親しさ -75")), "険悪な交友の目印");
        if (!preview) return;
        var grid = new Grid();
        Draw(grid);
        using var display = new Display(10);
        display.Render(grid);
        display.Image.Save(Path.Combine(folder, "Personality.png"), System.Drawing.Imaging.ImageFormat.Png);
    }
}
