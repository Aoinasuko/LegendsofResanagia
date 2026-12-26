namespace Resanagia;

internal static partial class MartialArts
{
    sealed record Style(ArtForm Form, string[] Equipment, int Debut, int Min, int Max, string[] Endings);

    static readonly string[] schoolOrigins = ["MartialHistory.School", "MartialHistory.Contest",
        "MartialHistory.Escort", "MartialHistory.Patrol"];
    static Style[] styles = [];
    static string[] schools = [], useEffects = [], hitEffects = [], breathEffects = [];
    static int annual, wartime, ancientMin, ancientMax;

    internal static void Load()
    {
        var root = XmlData.Root("MartialArts.xml", "MartialArts");
        root.Only("annual", "war", "ancientMin", "ancientMax");
        annual = root.Number("annual", 0, 100);
        wartime = root.Number("war", 0, 100);
        ancientMin = root.Number("ancientMin", 1, 500);
        ancientMax = root.Number("ancientMax", ancientMin, 500);
        var list = new List<Style>();
        bool names = false, effects = false;
        foreach (var e in root.Elements())
        {
            if (e.HasElements) throw e.Error("技能の設定に子要素は使えません。");
            string[] Words(string key) => e.Required(key).Split(' ', StringSplitOptions.RemoveEmptyEntries);
            string[] Names(string key)
            {
                string[] values = Loc.Xml("MartialArts", e.Required("id"), key, e.Required(key)).Split('|', StringSplitOptions.TrimEntries);
                if (values.Contains("")) throw e.Error("技能名に空の候補があります。");
                return values;
            }
            switch (e.Name.LocalName)
            {
                case "Names" when !names:
                    e.Only("id", "prefixes");
                    schools = Names("prefixes");
                    names = true;
                    break;
                case "Effects" when !effects:
                    e.Only("id", "use", "hit", "breath");
                    useEffects = Words("use");
                    hitEffects = Words("hit");
                    breathEffects = Words("breath");
                    foreach (var key in useEffects)
                        if (!SharedEffects.Skill(key, out var skill) || SharedEffects.Of(skill).Harmful)
                            throw e.Error($"自身への効能が不正です。「{key}」");
                    foreach (var key in hitEffects.Concat(breathEffects))
                        if (!ElementData.Attacks.ContainsKey(key) &&
                            (!SharedEffects.Skill(key, out var skill) || !SharedEffects.Of(skill).Harmful))
                            throw e.Error($"命中時の効能が不正です。「{key}」");
                    useEffects = useEffects.Where(SharedEffects.SkillAllowed).ToArray();
                    hitEffects = hitEffects.Where(SharedEffects.SkillAllowed).ToArray();
                    breathEffects = breathEffects.Where(SharedEffects.SkillAllowed).ToArray();
                    if (useEffects.Length == 0 || hitEffects.Length == 0 || breathEffects.Length == 0)
                        throw e.Error("sources 適用後の技能候補が不足しています。use、hit、breath を確認してください。");
                    effects = true;
                    break;
                case "Style":
                    e.Only("id", "equipment", "debut", "min", "max", "endings");
                    var form = e.Choice<ArtForm>("id");
                    int min = e.Number("min", 1, 300);
                    var equipment = Words("equipment");
                    foreach (var id in equipment)
                    {
                        bool valid = form switch
                        {
                            ArtForm.Guard or ArtForm.Bash => id == "shield",
                            ArtForm.Breath => id == "head",
                            _ => ItemDefinitions.All.TryGetValue(id, out var item) && item.Kind == Kind.Weapon && Gear.Starter(id)
                        };
                        if (!valid) throw e.Error($"技能に使えない武具です。「{id}」");
                    }
                    list.Add(new(form, equipment, e.Number("debut", 1, 300), min, e.Number("max", min, 300), Names("endings")));
                    break;
                default: throw e.Error("未知または重複した技能設定です。");
            }
        }
        if (!names || !effects || list.Count == 0 || list.DistinctBy(s => s.Form).Count() != list.Count)
            throw root.Error("Names、Effects、重複のない Style が必要です。");
        styles = list.ToArray();
    }

    static T Sample<T>(Random rng, T[] pool) => pool[rng.Next(pool.Length)];

    internal static void Year(Game g)
    {
        var rng = ModApi.RandomFor(g, "Core.MartialArts.Schools", 0, g.Year);
        var debuts = styles.Where(s => s.Debut == g.Year).ToArray();
        if (debuts.Length == 0 && rng.Next(100) >= annual) return;
        var towns = g.Sites.Where(s => s.IsTown).ToArray();
        if (towns.Length == 0) return;
        if (debuts.Length == 0) Invent(g, rng, Sample(rng, towns), Sample(rng, styles));
        foreach (var style in debuts) Invent(g, rng, Sample(rng, towns), style, debut: true);
    }

    internal static void War(Game g, Site frontier, Nation enemy)
    {
        var rng = ModApi.RandomFor(g, "Core.MartialArts.War", frontier.Id, ((long)g.Year << 32) | (uint)enemy.Id);
        if (rng.Next(100) < wartime) Invent(g, rng, frontier, Sample(rng, styles), enemy: enemy);
    }

    static string ArtName(Game g, Random rng, Style style)
    {
        string name = "";
        for (int i = 0; i < 16; i++)
        {
            name = Loc.T("MartialHistory.Name", Sample(rng, schools), Sample(rng, style.Endings));
            if (g.Arts.All(a => a.Name != name)) return name;
        }
        return Loc.T("MartialHistory.Number", name, g.Arts.Count + 1);
    }

    static MartialArt Invent(Game g, Random rng, Site site, Style style, bool debut = false,
        Nation? enemy = null, bool ancient = false)
    {
        var form = style.Form;
        string name = ArtName(g, rng, style);
        string origin = ancient ? Loc.T("MartialHistory.Ancient", site.Name)
            : enemy != null ? Loc.T("MartialHistory.War", enemy.Name, site.Name, name)
            : Loc.T(Sample(rng, schoolOrigins), site.Name, name);
        string equipment = debut ? style.Equipment[0] : Sample(rng, style.Equipment);
        int level = debut ? 1 : rng.Next(1, ancient ? 36 : Math.Min(26, 5 + g.Year / 40));
        int range = form is ArtForm.Wave or ArtForm.Pierce or ArtForm.Breath ? rng.Next(3, 9) : 1;
        int hits = form == ArtForm.Flurry ? debut ? 2 : rng.Next(2, 5) : 1;
        int duration = form == ArtForm.Guard ? rng.Next(3, 8) : 0;
        string use = form == ArtForm.Guard || rng.Next(100) < (ancient ? 38 : 21) ? Sample(rng, useEffects) : "";
        string hit = form switch
        {
            ArtForm.Guard => "",
            ArtForm.Breath => debut ? breathEffects[0] : Sample(rng, breathEffects),
            ArtForm.Strike when debut => hitEffects[0],
            _ => rng.Next(100) < (ancient ? 82 : 58) ? Sample(rng, hitEffects) : ""
        };
        int chance = hit == "" ? 0 : form == ArtForm.Breath || debut ? 100 : rng.Next(4, 11) * 10;
        int cooldown = rng.Next(3, 7) + duration + hits - 1 + range / 3 + (use != "" ? 2 : 0) + (hit != "" ? 1 : 0);
        var art = new MartialArt(g.Arts.Count + 1, name, ancient ? 0 : g.Year, site.Id, origin, form, equipment,
            level, cooldown, rng.Next(style.Min, style.Max + 1), range, hits, use, hit,
            rng.Next(3, 9) + level / 5 + (ancient ? 3 : 0), chance, duration, ancient);
        g.Arts.Add(art);
        if (!ancient && g.Year > g.HistoryYears) g.History.Add(new(g.Year, origin, site.Id));
        return art;
    }

    internal static void Bury(Game g)
    {
        var rng = ModApi.RandomFor(g, "Core.MartialArts.Caches", 0, 0);
        int count = rng.Next(ancientMin, ancientMax + 1);
        var ordinary = g.Arts.Where(a => !a.Ancient).ToArray();
        var sites = g.Sites.Where(s => s.Kind == SiteKind.Dungeon && s.MinZ < 0).ToArray();
        rng.Shuffle(sites);
        // Keep at least one ancient text in the short ruins, even on sparse maps.
        int ruin = Array.FindIndex(sites, s => s.DesignId == "relicRuin");
        if (ruin > 0) (sites[0], sites[ruin]) = (sites[ruin], sites[0]);
        var occupied = g.Ground.Select(i => (i.X, i.Y, i.Z)).Concat(g.Actors.Select(a => (a.X, a.Y, a.Z))).ToHashSet();

        int cursor = 0;
        for (int i = 0; i < count + ordinary.Length; i++)
        {
            bool ancient = i < count;
            bool placed = false;
            for (int attempt = 0; attempt < sites.Length; attempt++)
            {
                var site = sites[cursor++ % sites.Length];
                int z = ancient ? rng.Next(site.MinZ, 0) : -1;
                var floors = CacheFloors(g, site, z).Where(p => !occupied.Contains((p.X, p.Y, z))).ToArray();
                if (floors.Length == 0) continue;
                var (x, y) = Sample(rng, floors);
                var art = ancient ? Invent(g, rng, site, Sample(rng, styles), ancient: true) : ordinary[i - count];
                var book = Manual(g, art);
                (book.X, book.Y, book.Z) = (x, y, z);
                occupied.Add((x, y, z));
                g.Ground.Add(book);
                placed = true;
                break;
            }
            if (!placed) throw new InvalidDataException("技術書を置ける迷宮や遺跡がありません。");
        }
    }

    // Trace the whole stair chain. A reachable landing on the last floor alone
    // would not rule out an earlier collapse or a blocked intervening floor.
    static IEnumerable<(int X, int Y)> CacheFloors(Game g, Site site, int z)
    {
        Queue<(int X, int Y, int Z)> queue = new();
        HashSet<(int, int, int)> seen = [];
        queue.Enqueue((site.X, site.Y, 0));
        while (queue.TryDequeue(out var pos))
        {
            var (x, y, level) = pos;
            if (!seen.Add(pos)) continue;
            var t = g.At(x, y, level);
            if (t.SiteId != site.Id || !t.Walkable || t.Terrain is Terrain.Lava or Terrain.Water ||
                t.DoorLocked || t.SecretDoor) continue;
            if (level > z && t.Down && g.At(x, y, level - 1).Up)
                queue.Enqueue((x, y, level - 1));
            if (level == 0) continue;
            if (level == z && t.Terrain == Terrain.Floor && t.Pillar == null && t.Trap == null &&
                t.FaithAltar == null && !t.Up && !t.Down && !g.At(x, y, z + 1).Open) yield return (x, y);
            queue.Enqueue((x - 1, y, level));
            queue.Enqueue((x + 1, y, level));
            queue.Enqueue((x, y - 1, level));
            queue.Enqueue((x, y + 1, level));
        }
    }
}
