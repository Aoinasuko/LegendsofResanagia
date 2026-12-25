using static Resanagia.Ink;
namespace Resanagia;

internal sealed partial class Adventure
{
    static readonly string[] Biomes = BiomeData.All.Select(b => b.Name).ToArray();
    static readonly string[] TerrainNames = ["大地", "草むら", "樹木", "木の実", "岩壁", "川", "滝", "オアシス", "溶岩", "街道", "壁", "床", "扉", "橋", "階段", "吹き抜け", "崖", "海"];
    static readonly string[] Facilities = ["屋外", "民家", "酒場", "鍛冶屋", "魔法店", "市場", "宿屋", "役所", "衛兵宿舎", "神殿", "教会"];
    static readonly string[] Places = ["街", "村", "スラム", "部族の里", "廃墟", "迷宮", "塔", "砦", "竜の住処"];
    static string TileName(Tile t) => t.Terrain == Terrain.Stairs && !t.Up && !t.Down ? "段道" : TerrainNames[(int)t.Terrain];
    static readonly string[] Roles = ["旅人", "住民", "衛兵", "商人", "傭兵", "囚われ人", "野生動物", "魔物", "幻獣", "悪魔", "巨人", "不老不死の竜"];
    static readonly string[] Rarities = ["コモン", "アンコモン", "レア", "エピック", "レジェンダリー", "ユニーク"];
    static readonly int[] Tints = BiomeData.All.Select(b => b.Color).ToArray();
    static readonly int[] RareColors = [0xf3f3ef, 0x69da80, 0x579bff, 0xc479fa, 0xff9a38, 0xff5058];
    static int Hue(Item i) => i.Identified ? RareColors[(int)i.Rarity] : Dim;
    internal static (char Glyph, int Color) FacilityMark(Facility f) => f switch
    {
        Facility.Home => ('H', 0xccb69d),
        Facility.Tavern => ('T', Sun),
        Facility.Smith => ('S', 0xff8656),
        Facility.Magic => ('M', Lilac),
        Facility.Market => ('$', 0xffdb80),
        Facility.Inn => ('I', Moss),
        Facility.Hall => ('C', Aqua),
        Facility.Barracks => ('G', Sky),
        Facility.Temple => ('P', 0xfff2da),
        Facility.Church => ('R', 0x8ef5c7),
        _ => (' ', Dim)
    };
    internal static char Symbol(Item i) => i.Kind switch
    {
        Kind.Weapon => ')',
        Kind.Armor => ']',
        Kind.Potion or Kind.Blood => '!',
        Kind.Book => '?',
        Kind.Scroll => '~',
        Kind.Food => '%',
        Kind.Torch => 'i',
        Kind.Material => '*',
        Kind.Container => '=',
        Kind.Arrow => '↑',
        Kind.Sign => '|',
        Kind.Cage => '&',
        Kind.Corpse => 'X',
        Kind.Ingredient => 'k',
        Kind.Tool => ':',
        Kind.Resource => 'r',
        Kind.Seed => 's',
        Kind.Wand => '/',
        _ => throw new ArgumentOutOfRangeException(nameof(i.Kind))
    };
    internal static (char Ch, int Ink) TileStyle(Tile t, int hash)
    {
        if (t.Pillar != null) return ('O', MaterialDefinitions.All[t.Pillar].Group == "wood" ? 0xe3ae70 : 0xd5dae9);
        int hue = Tints[(int)t.Biome];
        return t.Terrain switch
        {
            Terrain.Ground => (".,'."[hash % 4], Mix(hue, Base, .24)),
            Terrain.Grass => ("\"',;"[hash % 4], hue),
            Terrain.Tree => ("Y♣♠"[hash % 3], hue),
            Terrain.Berry => (':', 0xf399a7),
            Terrain.Rock => ('^', 0xa7acbb),
            Terrain.Water => ('~', t.Depth > 2 ? 0x469abc : 0x74cef8),
            Terrain.Sea => (hash % 3 == 0 ? '≈' : '~', Mix(0x78e6de, 0x336aaf, t.Depth / 36.0)),
            Terrain.Fall => ('≈', 0xbdeafe),
            Terrain.Oasis => ('~', Aqua),
            Terrain.Lava => ('~', 0xff6c36),
            Terrain.Wall => ('#', t.Facility != Facility.None ? 0xa9a59a : 0x858995),
            Terrain.Door => ('+', Sun),
            Terrain.Stairs when t.Up && t.Down => ('↕', Aqua),
            Terrain.Stairs => t.Up ? ('<', Aqua) : t.Down ? ('>', Sun) : ('=', Dim),
            Terrain.Chasm => ('○', Lilac),
            Terrain.Cliff => ('▼', Coral),
            Terrain.Road => ('·', 0xd3b589),
            Terrain.Bridge => ('=', Bridges.Color(t.BridgeMaterial)),
            Terrain.Floor when t.FloorMaterial != null && Construction.Plans.TryGetValue("floor", out var floor) => (floor.Glyph, floor.Color),
            Terrain.Floor => ('.', t.SiteId > 0 ? 0x978975 : Dim),
            _ => (' ', Dim)
        };
    }
    string Date => $"{g.Year}年  {"春夏秋冬"[g.Day / 30]}節 {g.Day % 30 + 1,2}日  {g.Minute / 60:00}:{g.Minute % 60:00}";
    string Location => Local?.Name ?? Biomes[(int)Here.Biome];
    string Bearing(int x, int y) => Game.BearingFrom(P.X, P.Y, x, y);

    const int MapHeight = 34;

    void Field(Grid c)
    {
        g.TrimTerrain();
        c.Clear();
        var nearby = new List<Actor>();
        bool inspect = page == Page.Inspect;
        int radius = Sim.Radius(g);
        var actors = g.Actors.Where(a => a.Alive && a.Distance(P) <= 24 && !Perception.Hidden(P, a)).ToLookup(a => (a.X, a.Y));
        var loot = g.Ground.Where(a => P.Distance(a.X, a.Y, a.Z) <= 24).ToLookup(a => (a.X, a.Y));
        var local = Local;
        var town = local is { IsTown: true };
        var signs = new Dictionary<(int, int), Facility>();
        if (town)
        {
            foreach (var door in Doors(local!))
            {
                // A damaged building may have lost both walls flanking the door.
                var position = (door.X, door.Y);
                foreach (var (dx, dy) in new[] { (-1, 0), (1, 0), (0, -1), (0, 1) })
                {
                    var wall = g.At(door.X + dx, door.Y + dy);
                    if (wall.Terrain != Terrain.Wall || Construction.At(g, door.X + dx, door.Y + dy, P.Z) != null) continue;
                    if (signs.ContainsKey((door.X + dx, door.Y + dy))) continue;
                    position = (door.X + dx, door.Y + dy);
                    break;
                }
                signs.TryAdd(position, door.Type);
            }
        }
        int topY = P.Y - MapHeight / 2;
        if (inspect || page == Page.Aim) topY = Math.Clamp(topY, lookY - MapHeight + 1, lookY);
        for (int row = 0; row < MapHeight; row++)
            for (int col = 0; col < 49; col++)
            {
                int x = P.X + col - 24, y = topY + row;
                if (!g.Inside(x, y, P.Z)) continue;
                var t = g.At(x, y, P.Z); int d = P.Distance(x, y);
                bool vis = Sim.CanSee(g, x, y);
                bool plan = town && t.SiteId == Here.SiteId;
                if (vis) g.Remember(x, y, P.Z, t);
                // The daytime town plan includes nearby countryside, never unseen creatures.
                bool outskirts = town && radius == 20 && t.SiteId == 0 && !t.Seen && !vis;
                if (!vis && !t.Seen && !plan && !outskirts) continue;
                int hash = (int)((uint)(x * 73856093 ^ y * 19349663) % 277);
                var (glyph, fg) = TileStyle(t, hash);
                if (t.Terrain == Terrain.Rock && Mining.Outcrop(g, x, y, P.Z) is { } ore) (glyph, fg) = (ore.Glyph, ore.Color);
                var decor = Heritage.At(g, x, y, P.Z);
                if (decor != null) (glyph, fg) = (decor.Glyph, decor.Color);
                if (Construction.At(g, x, y, P.Z) is { } furnishing) (glyph, fg) = (furnishing.Glyph, furnishing.Color);
                if (t.BandId != 0) (glyph, fg) = ('F', Coral);
                if (t.ShelfId != 0) (glyph, fg) = ('=', Sun);
                int bg = t.Terrain switch
                {
                    Terrain.Road => 0x272521,
                    Terrain.Bridge => Mix(Ink.Void, fg, .16),
                    Terrain.Wall => 0x29303b,
                    Terrain.Floor => P.Z < 0 ? 0x28212b : P.Z > 0 ? 0x172930 : 0x201f22,
                    Terrain.Cliff => 0x502229,
                    Terrain.Chasm => 0x3d2354,
                    Terrain.Stairs when t.Up || t.Down => t.Up ? 0x16433d : 0x584328,
                    Terrain.Water or Terrain.Fall or Terrain.Oasis => 0x102e43,
                    Terrain.Sea => Mix(0x104557, 0x0b1c38, t.Depth / 35.0),
                    Terrain.Lava => 0x481f1b,
                    Terrain.Door => 0x4b3724,
                    _ => Mix(Ink.Void, Tints[(int)t.Biome], .035 + (hash % 6) * .008)
                };
                if (t.Facility != Facility.None && t.Terrain == Terrain.Floor)
                    bg = Mix(bg, t.Facility switch { Facility.Tavern => Gold, Facility.Magic => Lilac, Facility.Temple => Sky, Facility.Church => Moss, _ => Dim }, .08);
                if (decor?.Kind == DecorKind.絨毯) bg = Mix(bg, decor.Color, .24);
                if (!vis)
                {
                    fg = Mix(Ink.Void, fg, t.Up || t.Down ? .91 : plan ? .78 : outskirts ? .36 : P.Z != 0 ? .55 : .29); bg = Mix(Ink.Void, bg, plan ? .64 : .46);
                }
                else
                {
                    if (Farming.At(g, x, y, P.Z) is { } stand)
                    {
                        (glyph, fg) = PlantGlyph(g, stand);
                        if (stand.Plot != null) bg = stand.Mature(g) ? 0x4b3620 : 0x15362c;
                    }
                    if (Errands.Board(g, t) != null) { glyph = '?'; fg = Gold; bg = 0x392c14; }
                    double shadow = Construction.Lit(g, x, y, P.Z) ? .06 : Math.Pow(d / (double)radius, 2) * .54 + (radius < 20 ? .19 : 0);
                    fg = Mix(fg, Ink.Void, shadow); bg = Mix(bg, Ink.Void, shadow);
                    if (Sim.CloudAt(g, x, y, P.Z) != null && !t.Up && !t.Down) { glyph = '※'; fg = Lilac; bg = 0x372043; }
                    if (t.ShelfId == 0 && t.BandId == 0 && loot[(x, y)].FirstOrDefault() is { } i && !t.Up && !t.Down) { glyph = Symbol(i); fg = Hue(i); bg = 0x293246; }
                    if (g.Fields.Count > 0 && !t.Up && !t.Down && Discipline.At(g, x, y, P.Z) is { } area)
                    {
                        glyph = area.Symbol; fg = area.Formula.Spell ? Lilac : Aqua; bg = area.Armed ? 0x552033 : 0x143849;
                    }
                    if (g.FlowFront.Count != 0 && Sim.FlowHint(g, x, y, P.Z).Length > 0)
                        bg = t.Terrain == Terrain.Lava ? 0x973f11 : 0x136795;
                    if (Cooking.Burning(g, x, y, P.Z)) { glyph = '^'; fg = Sun; bg = 0x58240e; }
                    if (t.Trap is { Found: true }) { glyph = '^'; fg = Coral; bg = 0x512327; }
                    else if (loot[(x, y)].Any(i => i.Trap is { Found: true })) { glyph = '='; fg = Coral; bg = 0x512327; }
                    if (actors[(x, y)].FirstOrDefault() is { } a)
                    {
                        glyph = a.Glyph; fg = a.Color;
                        if (d > 0)
                        {
                            CreatureLore.Observe(g, a);
                            nearby.Add(a);
                        }
                        if (a.Companion) bg = 0x174643;
                        if (a.Sleep > 0 || a.Unconscious) fg = Mix(fg, Dim, .5);
                        if (a.Hostile) bg = 0x502129;
                    }
                }
                if (signs.TryGetValue((x, y), out var sign) && (t.Terrain == Terrain.Wall || !vis || !actors[(x, y)].Any()))
                {
                    (glyph, fg) = FacilityMark(sign);
                    if (radius < 20 && !vis) fg = Mix(Ink.Void, fg, .52);
                    bg = Mix(Ink.Void, fg, .13);
                }
                if (d == 0) { glyph = '@'; fg = 0x161814; bg = Sun; }
                if (page == Page.Aim && vis && trace.Cells.Contains((x, y)))
                {
                    bg = (x, y) == (trace.X, trace.Y) ? 0x876423 : 0x175c67;
                    if (d == 0) fg = Sun;
                }
                if (page == Page.Aim && x == lookX && y == lookY)
                {
                    fg = 0x111825;
                    bg = trace.Error.Length == 0 ? Aqua : Coral;
                }

                c.Put(1 + col * 2, row, glyph, fg, bg, 2);
            }
        DrawSidebar(c, nearby);
        c.Rule(1, MapHeight, Grid.W - 2);
        if (page == Page.Aim)
        {
            c.Fill(0, 41, 136, 3, Ink.Panel);
            DrawAim(c);
            return;
        }
        if (inspect)
        {
            int x = 49 + (lookX - P.X) * 2, y = lookY - topY;
            char symbol = c.Cells[y * Grid.W + x].Glyph;
            c.Put(x, y, !Sim.CanSee(g, lookX, lookY) ? '?' : symbol is ' ' or '\0' ? '+' : symbol, Base, Aqua, 2);
            c.Put(x, MapHeight, '▲', Aqua, -1, 2);
            c.Put(0, y, '>', Aqua);
            c.Print(103, 20, "調査   " + Bearing(lookX, lookY), Aqua);
            c.Paragraph(103, 22, 30, InspectText(), Paper, 11);
        }
        int logLines = page is Page.DigDirection or Page.BuildDirection ? 6 : inspect || Walking || page == Page.RunDirection ? 8 : 9;
        var lines = LogLines(g.Messages.TakeLast(logLines)).TakeLast(logLines).ToArray();
        for (int i = 0; i < lines.Length; i++)
            c.Print(3, MapHeight + 1 + i, lines[i].Text, lines[i].Color);
        if (page is Page.DigDirection or Page.BuildDirection)
        {
            c.Fill(0, 41, 136, 3, Ink.Panel);
            c.Print(3, 41, page == Page.DigDirection ? "D    伐採・採掘・柱の撤去・壁の破壊    道具は自動選択" :
                "B    建築    場所を指定してから工法と材質を選ぶ", Gold);
            c.Print(3, 42, "[方向キー / テンキー] 方角    [5 / .] 足元    [Esc] 取り消す", Aqua);
            c.Print(3, 43, page == Page.DigDirection ? "[1] 精錬と地質図鑑    作業中も時間は進む" :
                "[2] 家具の利用・解体と工法一覧    最後に建てたものを優先して選ぶ", Dim);
        }
        else if (inspect || Walking || page == Page.RunDirection)
        {
            c.Fill(0, 43, Grid.W, 1, Ink.Panel);
            c.Center(0, 43, Grid.W, page == Page.RunDirection ? "連続歩行    [方向] 最長20歩進む    [Esc] 戻る" : inspect ? "調査    [方向] 移動   [Shift+方向] ５歩   [Home] 自分   [Enter] 対象を選ぶ   [; / Esc] 戻る" : WalkingHint, Aqua);
        }
    }
}



