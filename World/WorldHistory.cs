namespace Resanagia;

public static partial class WorldGen
{
    static readonly string[] First = ["ア", "イル", "エル", "オル", "カ", "クレ", "グ", "ゲル", "サ", "シア", "シャ", "セ", "タ", "ダ", "ディ", "ド", "ナ", "ネ", "ハ", "バル", "ファ", "フ", "ヘ", "マ", "ミ", "ヤ", "ラ", "リ", "ル", "ワ"];
    static readonly string[] Middle = ["ラ", "リ", "レ", "ノ", "ビ", "ア", "ド", "ス", "シ", "カ", "ナ", "ロ", "セ", "テ", "フィ", "ディ", "メ", "ヴァ"];
    static readonly string[] End = ["ナ", "ル", "ン", "リア", "ド", "ロン", "ム", "ール", "ス", "ルタ", "ロア", "ティア", "ザ", "ツ", "リス", "ノア", "スカ", "ト", "レア", "セム"];
    static readonly string[] Polities = ["王国", "公国", "連邦", "諸侯領", "帝国", "共和国", "同盟"];
    static readonly string[] Omens = ["薄明", "黄金", "琥珀", "夕凪", "白銀", "紺碧", "黎明", "真紅", "群青", "朱", "七色", "翡翠", "蒼天", "雷鳴", "宵闇", "茨", "黒曜", "春暁"];
    static readonly string[] Tokens = ["旗", "笛", "剣", "月", "星", "棘", "盾", "雨", "灯", "梟", "橋", "帆", "鷹", "槍", "冠", "風", "百合", "環", "翼", "矢", "盃"];

    public static string Name(Game g) => g.Pick(First) + g.Pick(Middle) + g.Pick(End);

    public static void Record(Game g, string suffix, string text, int siteId = 0)
    {
        string title = "";
        if (suffix != "")
        {
            for (int i = 0; i < 16; i++)
            {
                title = $"〈{g.Pick(Omens)}の{g.Pick(Tokens)}{suffix}〉";
                if (!g.History.Any(c => c.Text.StartsWith(title, StringComparison.Ordinal))) break;
            }
        }
        g.History.Add(new(g.Year, title + text, siteId));
    }

    static Nation NewNation(Game g)
    {
        string name;
        do name = Name(g) + g.Pick(Polities); while (g.Nations.Any(n => n.Name == name));
        Nation nation = new() { Id = g.Id(), Name = name, Founded = g.Year };
        g.Nations.Add(nation);
        return nation;
    }

    static Nation Owner(Game g, Site s) => g.Nations.First(n => n.Id == s.NationId);
    static List<Site> Towns(Game g, Nation n) => g.Sites.Where(s => s.IsTown && s.NationId == n.Id).ToList();

    static Site Settle(Game g, int x, int y, SiteKind kind, Nation? nation, bool player = false)
    {
        bool independent = nation == null;
        nation ??= NewNation(g);
        string suffix = kind switch { SiteKind.Tribe => "集落", SiteKind.Village => "村", SiteKind.Slum => "街", _ => "市" };
        string name;
        do name = Name(g) + suffix; while (g.Sites.Any(s => s.Name == name));
        var s = new Site
        {
            Id = g.Id(),
            NationId = nation.Id,
            X = x,
            Y = y,
            Kind = kind,
            Name = name,
            Founded = g.Year,
            Description = kind switch
            {
                SiteKind.Village => "交易路を守る小さな村。",
                SiteKind.Tribe => "古い誓いを守り、金貨を忌む部族。",
                SiteKind.Slum => "街壁が崩れ、衛兵の目も届きにくい。",
                _ => "街壁と衛兵に守られた交易都市。"
            },
            Tribute = kind == SiteKind.Tribe ? g.Pick(ItemDefinitions.Tributes).Name : "",
            PlayerFounded = player,
            Discovered = player,
            Compact = kind is SiteKind.Village or SiteKind.Tribe
        };
        s.Governments.Add(new(g.Year, s.NationId));
        g.Sites.Add(s);
        var services = Services(g, s);
        if (independent)
            Record(g, "建国", player ? $"{g.Player.Name}が{name}を築き、{nation.Name}を興した。" : $"{name}を都として{nation.Name}が興った。", s.Id);
        else Record(g, "", $"{nation.Name}の開拓者が{name}を築いた。", s.Id);
        if (s.Tribute != "") Record(g, "盟約", $"{name}では偽金による飢饉を恐れ、{s.Tribute}のみを交易の証と定めた。");
        BuildTown(g, s, services, Heritage.Found(g, s, nation));
        OpenTownGate(g, s);
        if (g.Year > 500)
        {
            // Even a previously unoccupied building plot can contain animals
            // and dropped items. Do not entomb either under the new foundations.
            int ry = s.RadiusY, rx = s.RadiusX;
            foreach (var a in g.Actors.Where(a => a.Alive && a.Z == 0 && g.At(a.X, a.Y).SiteId == s.Id))
            {
                var spot = g.At(a.X, a.Y);
                if (spot.Walkable && spot.Facility == Facility.None && !(a.X == x + 1 && a.Y == y)) continue;
                for (int i = 0; i < (2 * rx + 1) * (2 * ry + 1); i++)
                {
                    int xx = x - rx + i % (2 * rx + 1), yy = y - ry + i / (2 * rx + 1);
                    Tile cell = g.At(xx, yy);
                    if (!cell.Walkable || cell.Facility != Facility.None || cell.Terrain == Terrain.Door ||
                        g.Occupant(xx, yy) != null || (Math.Abs(xx - x) <= 2 && Math.Abs(yy - y) <= 2)) continue;
                    a.X = xx; a.Y = yy;
                    break;
                }
            }
            foreach (var item in g.Ground.Where(item => item.Z == 0 && g.At(item.X, item.Y).SiteId == s.Id && !g.At(item.X, item.Y).Walkable))
            {
                item.X = x;
                item.Y = y;
            }
            int area = Landmass(g, x, y);
            var neighbor = g.Sites.Where(t => t.IsTown && t != s && Landmass(g, t.X, t.Y) == area).MinBy(t => Distance(t, s));
            if (neighbor != null) Road(g, neighbor, s);
            g.CommitTerrain();
            if (g.Catalog.Count > 0)
            {
                Society.PopulateTown(g, s);
                Society.SeatInformant(g, s);
                Guilds.Generate(g);
            }
            Roads.OpenLinks(g);
            if (g.Catalog.Count != 0) Errands.Refresh(g);
        }
        return s;
    }

    static bool Expand(Game g, SiteKind? required = null)
    {
        Site parent = g.Pick(g.Sites.Where(s => s.IsTown).ToList());
        bool newRealm = g.Roll(5) == 0 || g.Nations.Count(n => n.Ruined == 0) < 4;
        var place = FindSpace(g, true, newRealm ? null : parent);
        if (place == null) return false;
        SiteKind kind = required ?? g.Roll(100) switch
        {
            < 5 => SiteKind.Tribe,
            < 21 => SiteKind.Slum,
            < 49 => SiteKind.Town,
            _ => SiteKind.Village
        };
        Settle(g, place.Value.x, place.Value.y, kind, newRealm ? null : Owner(g, parent));
        return true;
    }

    static void Dissolve(Game g, Nation nation)
    {
        if (Towns(g, nation).Count != 0) return;
        nation.Ruined = g.Year;
        foreach (var n in g.Nations) n.Wars.Remove(nation.Id);
        nation.Wars.Clear();
        foreach (var keep in g.Sites.Where(s => s.Kind == SiteKind.Fort && s.NationId == nation.Id))
        {
            keep.Description = "滅んだ国の守備隊が放棄した砦。" + keep.Description;
            Record(g, "", $"【{keep.Name}】{nation.Name}からの補給が絶え、守備隊が砦を放棄した。", keep.Id);
        }
        Record(g, "落日", $"{nation.Name}は最後の領土を失い、滅亡した。");
        if (g.Catalog.Count != 0) Roads.FoundBands(g);
    }

    static void Ruin(Game g, Site site, string cause, bool playerAction = false)
    {
        Markets.Ruin(g, site);
        site.Ruined = g.Year;
        site.Kind = SiteKind.Ruin;
        site.MinLevel = StructureCatalog.RuinMin;
        site.MaxLevel = StructureCatalog.RuinMax;
        site.Difficulty = StructureCatalog.RuinDanger;
        site.Description = $"{g.Year}年に滅んだ旧市街。{cause}の跡が残る。";
        int rx = site.RadiusX, ry = site.RadiusY;
        for (int y = site.Y - ry; y <= site.Y + ry; y++)
            for (int x = site.X - rx; x <= site.X + rx; x++)
            {
                var tile = g.At(x, y);
                if (tile.SiteId != site.Id) continue;
                tile.Facility = Facility.None;
                tile.BoardId = 0;
                if (Construction.At(g, x, y, 0) != null) continue;
                if (tile.Terrain == Terrain.Door || tile.Terrain == Terrain.Wall && g.Roll(StructureCatalog.WallSurvival) != 0) tile.Terrain = Terrain.Ground;
            }
        if (playerAction) Justice.Flee(g, site);
        else
        {
            foreach (var a in g.Actors.Where(a => a.Alive && a.SiteId == site.Id && !a.Companion &&
                a.Role is Role.Guard or Role.Resident or Role.Recruit or Role.Merchant).ToArray())
            {
                a.Dead = true;
                Society.OnDeath(g, a);
            }
        }
        Record(g, "の惨禍", $"{site.Name}が{cause}で滅びた。", site.Id);
        if (g.Year > 500 && g.Rumors.Count > 0) Society.NewReports(g, site);
        Commission(g, site, Project.Memorial, cause, playerAction);
        Dissolve(g, Owner(g, site));
    }

    static void Declare(Game g, Nation a, Nation b, string reason, bool playerAction = false)
    {
        a.Wars.Add(b.Id);
        b.Wars.Add(a.Id);
        Record(g, "戦争", $"{reason}を機に{a.Name}と{b.Name}が開戦した。");
        var frontier = Towns(g, a).MinBy(s => Towns(g, b).Min(t => Distance(s, t)))!;
        Commission(g, frontier, Project.Frontier, b.Name + "との戦争", playerAction);
    }

    static void Campaign(Game g, Nation a, Nation b)
    {
        if (g.Roll(4) != 0 || !a.Wars.Contains(b.Id)) return;
        var scoreA = Towns(g, a).Count + 2;
        var scoreB = Towns(g, b).Count + 2;
        if (g.Roll(scoreA + scoreB) >= scoreA) (a, b) = (b, a);
        a.Wars.Remove(b.Id);
        b.Wars.Remove(a.Id);
        var targets = Towns(g, b);
        Site target = g.Pick(targets);
        // The starting town survives the historical simulation, but can change hands.
        if (g.Roll(100) < 44 && (target != g.Sites[0] || g.Year > 500))
            Ruin(g, target, a.Name + "の包囲戦");
        else
        {
            target.NationId = a.Id;
            target.Governments.Add(new(g.Year, a.Id));
            Record(g, "条約", $"{a.Name}が勝利し、{b.Name}から{target.Name}を割譲された。");
            Heritage.Accession(g, target, a, b, false);
            Dissolve(g, b);
        }
    }

    static void OneYear(Game g)
    {
        int count = g.Sites.Count(s => s.IsTown);
        if (count < 25 && g.Roll(count < 12 ? 6 : 11) == 0) Expand(g);
        var nations = g.Nations.Where(n => n.Ruined == 0).ToList();
        if (g.Roll(28) == 0 && nations.Count < 12)
        {
            var largest = nations.MaxBy(n => Towns(g, n).Count)!;
            var towns = Towns(g, largest);
            if (towns.Count >= 3)
            {
                Site border = g.Pick(towns);
                Nation rebel = NewNation(g);
                border.NationId = rebel.Id;
                border.Governments.Add(new(g.Year, rebel.Id));
                Record(g, "の乱", $"{largest.Name}が分裂し、{border.Name}に{rebel.Name}が誕生した。");
                Heritage.Accession(g, border, rebel, largest, true);
                if (g.Roll(3) == 0) Declare(g, largest, rebel, border.Name + "の独立");
                nations.Add(rebel);
            }
        }
        if (g.Roll(17) == 0 && nations.Count > 1)
        {
            Nation a = g.Pick(nations);
            var eligible = nations.Where(n => n != a && !a.Wars.Contains(n.Id)).ToList();
            if (eligible.Count > 0)
                Declare(g, a, g.Pick(eligible), g.Pick(new[] { "関税の引き上げ", "王位継承争い", "水源の封鎖", "鉱山の領有争い", "使節の失踪" }));
        }
        foreach (var a in nations)
            foreach (var id in a.Wars.Where(id => id > a.Id).ToArray())
                Campaign(g, a, g.Nations.Single(b => b.Id == id));
        if (count > 10 && g.Roll(80) == 0)
        {
            var vulnerable = g.Sites.Where(s => s.IsTown && (s != g.Sites[0] || g.Year > 500)).ToList();
            if (vulnerable.Count > 1) Ruin(g, g.Pick(vulnerable), g.Pick(new[] { "大地震", "火災", "凶作", "幻獣の襲撃" }));
        }
        PublicWorks(g);
        SurveyTradeRoute(g);
    }

    public static void Generate(Game g)
    {
        g.State = unchecked((uint)g.Seed * 2654435761u + 0x9E3779B9u);
        if (g.State == 0) g.State = 1;
        g.Name = Name(g);
        Landscape(g);
        Flora.Generate(g);
        Discipline.Start(g);
        var capital = Settle(g, Cx, Cy, SiteKind.Town, null);
        // The ancient trading route crosses the river east of the capital.
        // Its bridge remains even if the far settlement is later destroyed.
        Settle(g, Cx + g.Roll(190, 280), Cy, SiteKind.Village, Owner(g, capital));
        Settle(g, Cx - g.Roll(105, 245), Cy + g.Roll(-65, 66), SiteKind.Village, Owner(g, capital));
        foreach (var island in g.Islands.Take(2))
            Settle(g, island.X, island.Y, SiteKind.Town, null);
        for (int i = 0; i < 3; i++)
        {
            if (FindSpace(g, true) is not (int x, int y)) continue;
            Settle(g, x, y, SiteKind.Town, null);
        }
        for (g.Year = 1; g.Year <= 500; g.Year++)
        {
            OneYear(g);
            Discipline.Year(g);
            if (g.Year == 500)
            {
                foreach (var kind in new[] { SiteKind.Slum, SiteKind.Village, SiteKind.Tribe })
                    if (!g.Sites.Any(s => s.IsTown && s.Kind == kind)) Expand(g, kind);
                if (!g.Sites.Any(s => s.IsTown && Landmass(g, s.X, s.Y) > 0))
                {
                    var island = g.Islands.First(i => Vacant(g, i.X, i.Y, true, true));
                    Settle(g, island.X, island.Y, SiteKind.Village, null);
                }
            }
        }
        BuildRavines(g);
        Highways(g);
        g.CommitTerrain();
        g.History = g.History.OrderBy(c => c.Year).ToList();
    }

    public static void AdvanceYear(Game g)
    {
        g.Year++;
        int before = g.History.Count;
        OneYear(g);
        Family.Year(g);
        Technology.Advance(g);
        Cooking.Year(g);
        Discipline.Year(g);
        Roads.Year(g);
        if (g.History.Count > before) g.Log(g.History[^1].Text);
    }

    static bool Reject(Game g, string why) { g.Log(why); return false; }

    public static bool CanFound(Game g, int x, int y) => Vacant(g, x, y, true, true);

    public static bool Found(Game g, Actor companion)
    {
        if (g.Player.Z != 0 || companion.Z != 0) return Reject(g, "村を築くには仲間と地表に戻ろう。");
        if (!companion.Alive || !companion.Companion || companion.Role == Role.Animal || !g.Actors.Contains(companion))
            return Reject(g, "定住する人の仲間が必要だ。");
        int x = g.Player.X, y = g.Player.Y;
        if (!CanFound(g, x, y)) return Reject(g, "周囲に空き地が足りない。集落や遺跡、世界の端から離れよう。");
        var s = Settle(g, x, y, SiteKind.Village, null, true);
        companion.Companion = false;
        companion.Role = Role.Resident;
        companion.Facility = Facility.Home;
        companion.SiteId = s.Id;
        companion.HomeX = companion.X = x + 1;
        companion.HomeY = companion.Y = y;
        Record(g, "", $"{companion.Name}が{s.Name}に腰を据え、初代村長になった。");
        g.Log($"{companion.Name}と{s.Name}を開拓した。");
        return true;
    }

    internal static bool Sack(Game g, Site site)
    {
        if (!site.IsTown || !g.Raids.Contains(site.Id)) return false;
        // Survivors of the last town must have somewhere to start over, since
        // the next generation needs a home even after a complete conquest.
        if (g.Sites.Count(s => s.IsTown) == 1)
        {
            if (FindSpace(g, true) is not (int x, int y)) return Reject(g, "最後の避難先を築ける土地がない。");
            var shelter = Settle(g, x, y, SiteKind.Village, null);
            Record(g, "の離散", $"{site.Name}の難民を受け入れるため、{shelter.Name}に避難所ができた。");
        }
        Ruin(g, site, g.Player.Name + "の襲撃", true);
        g.Log($"{site.Name}は廃墟と化した。");
        return true;
    }

    public static bool War(Game g, Site origin, Site target)
    {
        if (g.Player.Z != 0 || !origin.IsTown || !target.IsTown || origin.NationId == target.NationId)
            return Reject(g, "別の国の集落を選ぼう。");
        var a = Owner(g, origin); var b = Owner(g, target);
        if (a.Wars.Contains(b.Id)) return Reject(g, "両国はすでに交戦中だ。");
        Declare(g, a, b, $"{g.Player.Name}が{origin.Name}で広めた密告", true);
        foreach (var actor in g.Actors.Where(c => c.Alive && c.SiteId == target.Id && !c.Companion))
        {
            actor.Affinity -= 15;
            if (actor.Role == Role.Guard) actor.Hostile = true;
        }
        g.Log($"{a.Name}と{b.Name}が開戦。{target.Name}の衛兵が敵対した。");
        return true;
    }
}




