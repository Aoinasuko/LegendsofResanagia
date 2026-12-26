namespace Resanagia;

public partial class Game
{
    public int StructurePercent = 100;
    public int HistoryYears = 500;

    // Scale each XML roll independently, leaving zero disabled and rounding halves up.
    internal int StructureCount(int count) => (count * StructurePercent + 50) / 100;
}

public static partial class WorldGen
{
    static string[] First => Vocabulary.Get("WorldHistory.First");
    static string[] Middle => Vocabulary.Get("WorldHistory.Middle");
    static string[] End => Vocabulary.Get("WorldHistory.End");
    static string[] Polities => Vocabulary.Get("WorldHistory.Polities");
    static string[] Omens => Vocabulary.Get("WorldHistory.Omens");
    static string[] Tokens => Vocabulary.Get("WorldHistory.Tokens");

    public static string Name(Game g) => g.Pick(First) + g.Pick(Middle) + g.Pick(End);

    public static void Record(Game g, string suffix, string text, int siteId = 0, bool isRuin = false)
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
        g.History.Add(new(g.Year, title + text, siteId, IsRuin: isRuin));
    }

    static Nation NewNation(Game g)
    {
        string name;
        int polity;
        do
        {
            string stem = Name(g);
            polity = g.Roll(Polities.Length);
            name = stem + Polities[polity];
        } while (g.Nations.Any(n => n.Name == name));
        Nation nation = new() { Id = g.Id(), Name = name, Founded = g.Year, PolityId = Vocabulary.PolityIds[polity] };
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
        // The village tradition belongs to the location. Never advance the
        // history stream or change player-founded settlements and the capital.
        bool primitive = kind == SiteKind.Village && !player &&
            Sample(g.Seed ^ 0x31D4C3, x, y) % 100 < PrimitiveVillage.Chance;
        var s = new Site
        {
            Id = g.Id(),
            NationId = nation.Id,
            X = x,
            Y = y,
            Kind = kind,
            Primitive = primitive,
            Name = name,
            Founded = g.Year,
            Description = kind switch
            {
                SiteKind.Village => primitive ? Loc.T("Palisade.Village") : "交易路を守る小さな村。",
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
        string origin = !independent ? HistoryStories.Compose(g, g.Year, "Village", nation.Name, name) :
            player ? HistoryStories.Compose(g, g.Year, "Found", g.Player.Name, name, nation.Name) :
            HistoryStories.Compose(g, g.Year, "Capital", name, nation.Name);
        if (primitive) origin += Loc.T("Palisade.Founded." + (Sample(g.Seed ^ 0x9BC5, x, y) % 3), name);
        Record(g, independent ? "建国" : "", origin, s.Id);
        if (s.Tribute != "") Record(g, "盟約", HistoryStories.Compose(g, g.Year, "Pact", name, s.Tribute));
        BuildTown(g, s, services, Heritage.Found(g, s, nation));
        OpenTownGate(g, s);
        if (g.Year > g.HistoryYears)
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
                    if (cell.SiteId != s.Id || !cell.Walkable || cell.Facility != Facility.None || cell.Terrain == Terrain.Door ||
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

    static bool Expand(Game g, SiteKind? required = null, bool initial = false)
    {
        Site parent = g.Pick(g.Sites.Where(s => s.IsTown).ToList());
        // Most early settlements belong to the regions around the first capitals.
        int realms = g.Nations.Count(n => n.Ruined == 0);
        bool newRealm = realms < 4 || realms < 12 && g.Roll(initial ? 15 : 5) == 0;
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

    static void Dissolve(Game g, Nation nation, Site lastHolding)
    {
        if (Towns(g, nation).Count != 0) return;
        nation.Ruined = g.Year;
        foreach (var n in g.Nations) n.Wars.Remove(nation.Id);
        nation.Wars.Clear();
        foreach (var keep in g.Sites.Where(s => s.Kind == SiteKind.Fort && s.NationId == nation.Id))
        {
            keep.Description = "滅んだ国の守備隊が放棄した砦。" + keep.Description;
            Record(g, "", HistoryStories.Compose(g, g.Year, "Abandon", keep.Name, nation.Name), keep.Id);
        }
        Record(g, "落日", HistoryStories.Compose(g, g.Year, "Fall", nation.Name));
        Society.FallRelic(g, nation, lastHolding);
        if (g.Catalog.Count != 0) Roads.FoundBands(g);
    }

    static void Ruin(Game g, Site site, string cause, bool playerAction = false, bool memorial = true)
    {
        Markets.Ruin(g, site);
        site.Ruined = g.Year;
        site.Kind = SiteKind.Ruin;
        site.MinLevel = StructureCatalog.RuinMin;
        site.MaxLevel = StructureCatalog.RuinMax;
        site.Difficulty = StructureCatalog.RuinDanger;
        site.Description = site.Primitive ? Loc.T("Palisade.Ruin", g.Year, cause) :
            $"{g.Year}年に滅んだ旧市街。{cause}の跡が残る。";
        int rx = site.RadiusX, ry = site.RadiusY;
        for (int y = site.Y - ry; y <= site.Y + ry; y++)
            for (int x = site.X - rx; x <= site.X + rx; x++)
            {
                var tile = g.At(x, y);
                if (tile.SiteId != site.Id) continue;
                tile.Facility = Facility.None;
                tile.BoardId = 0;
                if (Construction.At(g, x, y, 0) != null) continue;
                if (tile.WoodFence)
                {
                    // These extra walls must not change the outcomes of later wars.
                    if (Sample(g.Seed ^ g.Year, x, y) % StructureCatalog.WallSurvival != 0)
                    {
                        tile.WoodFence = false;
                        tile.Terrain = Terrain.Ground;
                    }
                }
                else if (tile.Terrain == Terrain.Door || tile.Terrain == Terrain.Wall && g.Roll(StructureCatalog.WallSurvival) != 0)
                    tile.Terrain = Terrain.Ground;
            }
        Altars.Ruin(g, site);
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
        Record(g, "の惨禍", HistoryStories.Compose(g, g.Year, "Ruin", site.Name, cause), site.Id, isRuin: true);
        if (g.Year > g.HistoryYears && g.Rumors.Count > 0) Society.NewReports(g, site);
        if (memorial) Commission(g, site, Project.Memorial, cause, playerAction);
        Dissolve(g, Owner(g, site), site);
    }

    static void Declare(Game g, Nation a, Nation b, string reason, bool playerAction = false)
    {
        a.Wars.Add(b.Id);
        b.Wars.Add(a.Id);
        Record(g, "戦争", HistoryStories.Compose(g, g.Year, "War", reason, a.Name, b.Name));
        var frontier = Towns(g, a).MinBy(s => Towns(g, b).Min(t => Distance(s, t)))!;
        Commission(g, frontier, Project.Frontier, b.Name + "との戦争", playerAction);
        Society.WarRelic(g, a, b, frontier);
        MartialArts.War(g, frontier, b);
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
        if (g.Roll(100) < 44 && (target != g.Sites[0] || g.Year > g.HistoryYears))
            Ruin(g, target, a.Name + "の包囲戦");
        else
        {
            target.NationId = a.Id;
            target.Governments.Add(new(g.Year, a.Id));
            Record(g, "条約", HistoryStories.Compose(g, g.Year, "Treaty", a.Name, b.Name, target.Name));
            Heritage.Accession(g, target, a, b, false);
            Dissolve(g, b, target);
        }
    }

    static void OneYear(Game g)
    {
        // The founding census and the first trade route predate any losses.
        if (g.Year == 1)
        {
            PublicWorks(g);
            SurveyTradeRoute(g);
            return;
        }
        int count = g.Sites.Count(s => s.IsTown);
        // New sites continue to appear in populous worlds. A depleted world recovers faster.
        if (g.Year > g.HistoryYears && count < g.StructureCount(LandscapeSettings.Current.MaxSurvivingTowns) + 10 && g.Roll(count < 12 ? 6 : count < 40 ? 11 : 24) == 0)
            Expand(g);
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
                Record(g, "の乱", HistoryStories.Compose(g, g.Year, "Revolt", largest.Name, border.Name, rebel.Name));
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
        bool firstLossDue = g.Year == g.HistoryYears && !g.Sites.Any(s => s.Kind == SiteKind.Ruin);
        if (firstLossDue || count > 10 && g.Roll(80) == 0)
        {
            var vulnerable = g.Sites.Where(s => s.IsTown && (s != g.Sites[0] || g.Year > g.HistoryYears)).ToList();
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
        Faiths.Initialize(g);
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
        var settings = LandscapeSettings.Current;
        int foundingCount = Math.Max(g.Sites.Count, g.StructureCount(g.Roll(settings.MinTowns, settings.MaxTowns + 1)));
        for (int attempts = 0; g.Sites.Count < foundingCount; attempts++)
        {
            if (attempts >= foundingCount * 4) throw new InvalidDataException("初期の街と村を置ける土地が足りません。");
            Expand(g, g.Roll(4) == 0 ? SiteKind.Town : SiteKind.Village, initial: true);
        }
        int census = Math.Max(foundingCount + 4, g.StructureCount(ModApi.RandomFor(g, "Core.Settlements", 0, 0)
            .Next(settings.MinSurvivingTowns, settings.MaxSurvivingTowns + 1)));
        var relics = new Society.AncientRelics(g);
        // Leave the first six guardian caves and the ordinary public works budget intact.
        var occupiedCaves = Strongholds.Caves(g);
        var bosses = BossBirth.Schedule(g);
        var survey = SurveySchedule(g);
        int settlements = Strongholds.Ruins(g).Length;
        var frontier = new List<(Site Village, int Year)>();
        int nextCave = 0;
        for (g.Year = 1; g.Year <= g.HistoryYears; g.Year++)
        {
            if (ModHooks.Active) ModHooks.Year(g, true, true);
            OneYear(g);
            FrontierHistory(g, settlements, frontier);
            foreach (var plan in survey[g.Year]) Survey(g, plan.Form, plan.Ordinal);
            // A dense, short history may need several discoveries in one year.
            while (nextCave < occupiedCaves.Length && g.Year >= 60 + (g.HistoryYears - 100) * nextCave / occupiedCaves.Length)
            {
                int before = g.Sites.Count;
                Commission(g, g.Pick(g.Sites.Where(s => s.IsTown).ToList()), Project.Prospect, pack: occupiedCaves[nextCave]);
                if (g.Sites.Count == before) break;
                nextCave++;
            }
            Discipline.Year(g);
            if (g.Year == g.HistoryYears)
            {
                foreach (var kind in new[] { SiteKind.Slum, SiteKind.Village, SiteKind.Tribe })
                    if (!g.Sites.Any(s => s.IsTown && s.Kind == kind)) Expand(g, kind);
                if (!g.Sites.Any(s => s.IsTown && Landmass(g, s.X, s.Y) > 0))
                {
                    // With only two islands both centre tiles can be occupied by ruins.
                    // Prefer the old centre locations, then survey nearby dry sites.
                    var candidate = (from r in Enumerable.Range(0, 9)
                                     from island in g.Islands
                                     from d in Directions
                                     let x = island.X + r * 64 * d.Item1
                                     let y = island.Y + r * 64 * d.Item2
                                     where Vacant(g, x, y, true, true)
                                     select (x, y)).FirstOrDefault();
                    if (candidate.x > 0) Settle(g, candidate.x, candidate.y, SiteKind.Village, null);
                }
            }
            // Colonies scheduled for abandonment contribute only to the ruins census.
            // New settlements replace losses from wars, while four final plots remain
            // available for any missing settlement types and the island port above.
            int goal = g.Year == g.HistoryYears ? census :
                foundingCount + (census - 4 - foundingCount) * (g.Year - 1) / (g.HistoryYears - 2);
            int missing = goal - g.Sites.Count(s => s.IsTown) + frontier.Count(p => p.Village.IsTown);
            for (int attempts = 0; missing > 0; attempts++)
            {
                if (attempts >= census * 4) throw new InvalidDataException("開拓地が不足しています。");
                if (Expand(g)) missing--;
            }
            BossBirth.Yearly(g, bosses);
            SocialHistory.Year(g, true);
            MartialArts.Year(g);
            if (ModHooks.Active) ModHooks.Year(g, true, false);
        }
        BuildRavines(g);
        Highways(g);
        g.CommitTerrain();
        relics.PlaceAntiquities(g);
        if (nextCave != occupiedCaves.Length)
            throw new InvalidDataException("群れの洞窟を置ける土地が足りません。");
        Strongholds.Settle(g);
        // Other historical stories seed their prose from the chronicle count.
        // Publish schools after all their founding years have been simulated.
        foreach (var art in g.Arts) g.History.Add(new(art.Year, art.Origin, art.SiteId));
        g.History = g.History.OrderBy(c => c.Year).ToList();
    }

    public static void AdvanceYear(Game g)
    {
        g.Year++;
        if (ModHooks.Active) ModHooks.Year(g, false, true);
        int before = g.History.Count;
        OneYear(g);
        Family.Year(g);
        Technology.Advance(g);
        Cooking.Year(g);
        Discipline.Year(g);
        Roads.Year(g);
        SocialHistory.Year(g, false);
        MartialArts.Year(g);
        if (ModHooks.Active) ModHooks.Year(g, false, false);
        if (g.History.Count > before) g.Log(g.History[^1].Text);
    }

    static bool Reject(Game g, string why) { g.Log(why); return false; }

    public static bool CanFound(Game g, int x, int y) => Vacant(g, x, y, true, true);

    public static bool Found(Game g, Actor companion)
    {
        if (g.Player.Z != 0 || companion.Z != 0) return Reject(g, Loc.T("Log.WorldHistory.Found.01"));
        if (!companion.Alive || !companion.Companion || companion.Role == Role.Animal || !g.Actors.Contains(companion))
            return Reject(g, Loc.T("Log.WorldHistory.Found.02"));
        int x = g.Player.X, y = g.Player.Y;
        if (!CanFound(g, x, y)) return Reject(g, Loc.T("Log.WorldHistory.Found.03"));
        var s = Settle(g, x, y, SiteKind.Village, null, true);
        companion.Companion = false;
        companion.Role = Role.Resident;
        companion.Facility = Facility.Home;
        companion.SiteId = s.Id;
        companion.HomeX = companion.X = x + 1;
        companion.HomeY = companion.Y = y;
        string name = companion.DisplayName(g);
        Record(g, "", HistoryStories.Compose(g, g.Year, "Mayor", name, s.Name));
        g.Log(Loc.T("Log.WorldHistory.Found.04", name, s.Name));
        return true;
    }

    internal static bool Sack(Game g, Site site)
    {
        if (!site.IsTown || !g.Raids.Contains(site.Id)) return false;
        // Survivors of the last town must have somewhere to start over, since
        // the next generation needs a home even after a complete conquest.
        if (g.Sites.Count(s => s.IsTown) == 1)
        {
            if (FindSpace(g, true) is not (int x, int y)) return Reject(g, Loc.T("Log.WorldHistory.Sack.01"));
            var shelter = Settle(g, x, y, SiteKind.Village, null);
            Record(g, "の離散", HistoryStories.Compose(g, g.Year, "Refuge", site.Name, shelter.Name));
        }
        Ruin(g, site, g.Player.Name + "の襲撃", true);
        g.Log(Loc.T("Log.WorldHistory.Sack.02", site.Name));
        return true;
    }

    public static bool War(Game g, Site origin, Site target)
    {
        if (g.Player.Z != 0 || !origin.IsTown || !target.IsTown || origin.NationId == target.NationId)
            return Reject(g, Loc.T("Log.WorldHistory.War.01"));
        var a = Owner(g, origin); var b = Owner(g, target);
        if (a.Wars.Contains(b.Id)) return Reject(g, Loc.T("Log.WorldHistory.War.02"));
        Declare(g, a, b, $"{g.Player.Name}が{origin.Name}で広めた密告", true);
        foreach (var actor in g.Actors.Where(c => c.Alive && c.SiteId == target.Id && !c.Companion))
        {
            actor.Affinity -= 15;
            if (actor.Role == Role.Guard) actor.Hostile = true;
        }
        g.Log(Loc.T("Log.WorldHistory.War.03", a.Name, b.Name, target.Name));
        return true;
    }
}




