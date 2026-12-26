namespace Resanagia;

public enum DecorKind { 飾り, 絨毯, 観葉植物, 食卓, 腰掛け, 衝立, 飾り棚, 寝台 }
public sealed record DecorDesign(int Id, int Year, int NationId, int SiteId, bool National,
    DecorKind Kind, string Name, char Glyph, int Color, string Material, string Story);

public partial class Game
{
    // Designs are permanent, even when no copy survives. A room only needs
    // the one-based index of its design for each furnished square.
    public List<DecorDesign> Decor = [];
    public Dictionary<long, int> Interiors = [];
}

internal static class Heritage
{
    static string[] Patterns => Vocabulary.Get("Heritage.Patterns");
    static readonly (string Name, int Hue)[] Dyes = [
        ("茜", 0xf38e82), ("山吹", 0xeac05b), ("藤", 0xc49eea), ("浅葱", 0x60cecd),
        ("青藍", 0x7aaff9), ("珊瑚", 0xffaa89), ("若草", 0xabdb81), ("象牙", 0xf3e1c6)];

    public static DecorDesign? At(Game g, int x, int y, int z) =>
        z == 0 && g.Interiors.TryGetValue(Game.Index(x, y, z), out int id) ? g.Decor[id - 1] : null;

    public static string Describe(Game g, DecorDesign d)
    {
        var town = g.Site(d.SiteId)!;
        var nation = g.Nations.First(n => n.Id == d.NationId);
        string origin = d.National ? Loc.T("Text.Heritage.Describe.01") : Loc.T("Text.Heritage.Describe.02");
        string kind = d.Kind == DecorKind.寝台 ? Loc.T("Beds.Kind") : d.Kind.ToString();
        return Loc.T("Text.Heritage.Describe.03", d.Glyph, kind, origin, d.Year, nation.Name, town.Name, Loc.Label(d.Material), d.Story) +
            (town.Ruined == 0 ? "" : Loc.T("Text.Heritage.Describe.04", town.Ruined));
    }

    static Random Style(Game g, Site s) => new(unchecked(g.Seed * 9311 + s.Id * 307 + g.Year * 83 + g.Decor.Count));

    static string Material(Random rng, string group)
    {
        var choices = MaterialDefinitions.All.Values.Where(m => m.Group == group).ToArray();
        return choices[rng.Next(choices.Length)].Name;
    }

    static DecorDesign Create(Game g, Site town, DecorKind kind, string name, int color,
        string material, string story, bool national = false)
    {
        char glyph = kind switch
        {
            DecorKind.飾り => '*',
            DecorKind.絨毯 => '_',
            DecorKind.観葉植物 => 'v',
            DecorKind.食卓 => 'o',
            DecorKind.腰掛け => 'h',
            DecorKind.寝台 => 'b',
            DecorKind.衝立 => '|',
            _ => ']'
        };
        var d = new DecorDesign(g.Decor.Count + 1, g.Year, town.NationId, town.Id, national,
            kind, name, glyph, color, material, story);
        g.Decor.Add(d);
        g.History.Add(new(g.Year, $"「{name}」{story}", town.Id, DecorId: d.Id));
        return d;
    }

    // A new settlement inherits its country's standard but commissions its
    // own textiles, woodwork and potted plants.
    internal sealed record Suite(DecorDesign Emblem, DecorDesign Rug, DecorDesign Plant, DecorDesign Table,
        DecorDesign Seat, DecorDesign Bed);
    static DecorDesign Standard(Game g, Site town, Nation nation, Random rng, string occasion)
    {
        var dye = Dyes[rng.Next(Dyes.Length)];
        string pattern = Patterns[rng.Next(Patterns.Length)];
        return Create(g, town, DecorKind.飾り, $"{nation.Name}の{pattern}飾り", dye.Hue, Material(rng, "cloth"),
            $"{occasion}。{town.Name}の染物師が{pattern}の紋を{dye.Name}色に染め、領内の家々に飾るようになった。", true);
    }

    internal static Suite Found(Game g, Site town, Nation nation)
    {
        var rng = Style(g, town);
        var emblem = g.Decor.Find(d => d.National && d.NationId == nation.Id) ??
            Standard(g, town, nation, rng, $"{nation.Name}の建国を祝うため、職人が各地から集まった");
        string opening = town.PlayerFounded ? $"{g.Player.Name}の開拓を記念して" :
            town.Tribute != "" ? $"{town.Tribute}を交易の証とする誓いを後世に伝えようと" :
            town.Kind == SiteKind.Slum ? "古着からほどいた糸を持ち寄り" : "最初の家の床を冷えから守ろうと";
        string pattern = Patterns[rng.Next(Patterns.Length)];
        var dye = Dyes[rng.Next(Dyes.Length)];
        var rug = Create(g, town, DecorKind.絨毯, $"{town.Name}の{pattern}絨毯", dye.Hue, Material(rng, "cloth"),
            $"{opening}、{town.Name}の織り手が{dye.Name}色の糸で{pattern}を織り込んだ。");

        var biome = g.At(town.X, town.Y).Biome;
        var herbs = g.Plants.Where(p => p.Biomes.Contains(biome) && p.Type != "キノコ").ToArray();
        var plant = herbs.Length > 0 ? herbs[rng.Next(herbs.Length)] : g.Plants[rng.Next(g.Plants.Count)];
        int leaf = rng.Next(4) switch { 0 => 0x83d998, 1 => 0xb6e074, 2 => 0x73d9b4, _ => 0x98c863 };
        var pot = Create(g, town, DecorKind.観葉植物, $"{town.Name}の{plant.Name}鉢", leaf,
            $"{Material(rng, "stone")}の鉢・{plant.Name}",
            $"{town.Name}に移り住んだ庭師が{(herbs.Length > 0 ? "近くで採った" : "故郷から携えた")}{plant.Name}を鉢に植えた。新居に一鉢贈る習わしの始まりだ。");

        string wood = Material(rng, "wood");
        var table = Create(g, town, DecorKind.食卓, $"{town.Name}の{wood}の円卓", 0xe5b57f, wood,
            $"{town.Name}を築いた家族が一緒に食卓を囲めるよう、木工職人が{wood}の天板を丸く削り、縁に{pattern}の模様を刻んだ。");
        var seat = Create(g, town, DecorKind.腰掛け, $"{town.Name}の三脚椅子", 0xd0986e, wood,
            $"{town.Name}の大工が最初の食卓を作った端材で、土間でもぐらつきにくい三本脚の椅子をこしらえた。");
        var bed = Create(g, town, DecorKind.寝台, Loc.T("Beds.Name", town.Name, Loc.Label(wood)), 0x8ddbb2,
            wood, Loc.T("Beds.Origin", town.Name, Loc.Label(wood)));
        return new(emblem, rug, pot, table, seat, bed);
    }

    // The three squares inside a tavern entrance belong to the keeper, recruit
    // and informant. Keep the next square behind the keeper free for the shelf.
    static bool TavernCounter(Game g, int x, int y) =>
        g.At(x - 1, y).Facility == Facility.Tavern && g.At(x - 2, y).Terrain == Terrain.Door ||
        g.At(x + 1, y).Facility == Facility.Tavern && g.At(x + 2, y).Terrain == Terrain.Door ||
        g.At(x, y - 1).Facility == Facility.Tavern && g.At(x, y - 2).Terrain == Terrain.Door ||
        g.At(x, y + 1).Facility == Facility.Tavern && g.At(x, y + 2).Terrain == Terrain.Door;

    // Group furniture around the centre and outer corners. Keep the doorway
    // and the three squares around its inner edge free for shopkeepers, shelves
    // and tavern staff. A piece is scenery on a walkable floor, never a wall.
    internal static void Furnish(Game g, Site town, Suite suite, Facility use, WorldGen.Plot p)
    {
        int left = town.X + p.Left + 1, top = town.Y + p.Top + 1;
        int right = left + p.Width - 3, bottom = top + p.Height - 3;
        int midX = (left + right) / 2, midY = (top + bottom) / 2;
        int doorX = town.X + p.DoorX, doorY = town.Y + p.DoorY;
        List<(int X, int Y)> open = [];
        for (int y = top; y <= bottom; ++y)
            for (int x = left; x <= right; ++x)
                if (Math.Max(Math.Abs(x - doorX), Math.Abs(y - doorY)) > 1 &&
                    (use != Facility.Tavern || !TavernCounter(g, x, y))) open.Add((x, y));
        void Put(DecorDesign design, int x, int y)
        {
            var spot = open.MinBy(c => Math.Abs(c.X - x) + Math.Abs(c.Y - y));
            open.Remove(spot);
            g.Interiors.Add(Game.Index(spot.X, spot.Y, 0), design.Id);
        }
        bool gathering = use is Facility.Home or Facility.Tavern or Facility.Inn or Facility.Hall;
        Put(gathering ? suite.Table : suite.Rug, midX, midY);
        Put(suite.Emblem, doorX <= midX ? right : left, doorY <= midY ? bottom : top);
        // A small bar still needs a seat, a rug and a bed before a potted plant.
        if (use != Facility.Smith && use != Facility.Barracks &&
            open.Count > Workstations.ForShop(use).Count() + (use == Facility.Tavern ? 3 : 1))
            Put(suite.Plant, left, top);
        if (gathering)
        {
            Put(suite.Rug, doorX, doorY);
            Put(suite.Seat, midX + (doorX <= midX ? 1 : -1), midY);
        }
        else if (open.Count >= 10) Put(suite.Seat, right, bottom);
        if (open.Count >= 6 && use is Facility.Tavern or Facility.Hall or Facility.Temple or Facility.Church)
        {
            var column = open.MinBy(c => Math.Abs(c.X - midX) + Math.Abs(c.Y - (doorY <= midY ? bottom : top)));
            open.Remove(column);
            g.At(column.X, column.Y).Pillar = use == Facility.Tavern ? "oak" : use == Facility.Hall ? "granite" : "marble";
        }
        // Local beds use the same sparse index as the rest of the furnishings.
        // The entrance and the counter stay open even in a three-by-three shop.
        if (open.Count > 0) Put(suite.Bed, left, bottom);
        if (open.Count >= 3 && use is Facility.Home or Facility.Barracks or Facility.Inn)
            Put(suite.Bed, right, top);
        if (use == Facility.Church) Altars.Church(g, town, open);
    }

    // Add a later commission to an existing room. A change of rulers should
    // leave visible traces of both eras, including the former country's arms.
    static void Display(Game g, Site town, DecorDesign design, Facility preferred)
    {
        var rng = Style(g, town);
        int Score(int x, int y, Facility room)
        {
            if (At(g, x, y, 0) != null || Construction.At(g, x, y, 0) != null ||
                room == Facility.Tavern && TavernCounter(g, x, y)) return -1;
            int score = (room == preferred ? 90 : room == Facility.Home ? 50 : 40) + rng.Next(8);
            for (int v = y - 1; v <= y + 1; ++v)
                for (int u = x - 1; u <= x + 1; ++u)
                {
                    if (g.At(u, v).Terrain == Terrain.Door) return -1;
                    if (At(g, u, v, 0) != null) score -= 8;
                    if (g.At(u, v).Terrain == Terrain.Wall) score += 2;
                }
            return score;
        }
        int best = -1;
        long spot = 0;
        foreach (var (x, y, t) in g.Cells(town, 0))
        {
            if (t.Facility == Facility.None || t.Terrain != Terrain.Floor || t.ShelfId != 0 || t.Pillar != null) continue;
            int score = Score(x, y, t.Facility);
            if (score <= best || t.FaithAltar != null || !Workstations.RoomForDecor(g, town, t.Facility)) continue;
            best = score;
            spot = Game.Index(x, y, 0);
        }
        if (best >= 0) g.Interiors.Add(spot, design.Id);
    }

    public static void Accession(Game g, Site town, Nation next, Nation prior, bool independent)
    {
        var rng = Style(g, town);
        if (independent)
        {
            var standard = Standard(g, town, next, rng, $"{town.Name}が{prior.Name}を離れ、{next.Name}が独立した");
            Display(g, town, standard, Facility.Hall);
            return;
        }
        Display(g, town, g.Decor.First(d => d.National && d.NationId == next.Id), Facility.Barracks);
        var dye = Dyes[rng.Next(Dyes.Length)];
        var screen = Create(g, town, DecorKind.衝立, $"{town.Name}の{g.Year}年の双紋衝立", dye.Hue, Material(rng, "wood"),
            $"講和で{town.Name}は{prior.Name}から{next.Name}へ割譲された。職人は古い紋と新しい紋を一枚の衝立に並べ、再び争いが起きないよう願った。");
        Display(g, town, screen, Facility.Hall);
    }

    public static void Commission(Game g, Site town, Site work)
    {
        if (!town.IsTown || work.Project is Project.Refuge or Project.Memorial) return;
        var rng = Style(g, town);
        string wood = Material(rng, "wood");
        var (kind, room, reason) = work.Project switch
        {
            Project.Tower => (DecorKind.飾り棚, Facility.Magic, "竜の研究に使う標本を並べるため"),
            Project.Observatory => (DecorKind.衝立, Facility.Hall, "星図を広げる学者の手元に風が当たらないよう"),
            Project.Frontier => (DecorKind.腰掛け, Facility.Barracks, "夜番から戻る衛兵のため"),
            Project.Prospect => (DecorKind.飾り棚, Facility.Smith, "採掘隊が持ち帰った鉱石を並べるため"),
            Project.Labyrinth => (DecorKind.衝立, Facility.Temple, "迷路の図面を人目から隠すため"),
            _ => (DecorKind.腰掛け, Facility.Market, "工事に集まった職人たちの休憩用に")
        };
        var d = Create(g, town, kind, $"{work.Name}の{kind}", Dyes[rng.Next(Dyes.Length)].Hue, wood,
            $"{town.Name}の職人は「{work.Name}」の事業に携わった。{reason}、{wood}の{kind}を作った。");
        Display(g, town, d, room);
    }
}
