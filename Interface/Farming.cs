using static Resanagia.Ink;

namespace Resanagia;

internal sealed partial class Adventure
{
    internal static (char Glyph, int Tint) PlantGlyph(Game g, Farming.Stand stand)
    {
        if (!stand.Mature(g)) return ('v', stand.Plot?.Watered == true ? Aqua : Moss);
        var (glyph, tint) = stand.Plot != null ? ('V', Gold) : stand.Species.Type switch
        {
            "キノコ" => ('m', Lilac),
            "薬草" => ('h', Aqua),
            _ => ('w', Sun)
        };
        return (glyph, stand.Dangerous ? Coral : tint);
    }

    string FarmDate(long when)
    {
        if (when <= g.Turn) return "収穫できる";
        long future = g.Day * 1440 + g.Minute + 5 * (when - g.Turn);
        long day = future / 1440;
        return $"{g.Year + day / 120}年 {"春夏秋冬"[(int)(day / 30 % 4)]}節{day % 30 + 1}日 {future / 60 % 24:00}:{future % 60:00}";
    }

    string PlantSummary(int x, int y)
    {
        if (Farming.At(g, x, y, P.Z) is not { } s) return "";
        string name = (s.Plot == null ? "野生の" : "畑の") + s.Species.Name;
        string risk = !s.Mature(g) ? FarmDate(s.Ready) + "\n" :
            s.Dangerous ? (s.Species.Touch > 0 ? "接触注意 " : "") + (s.Species.Airborne ? "飛散注意" : "") + "\n" : "";
        return name + "\n" + risk;
    }

    string FarmDescription(Farming.Stand stand)
    {
        var plant = stand.Species;
        var plot = stand.Plot;
        string location = $"{Biomes[(int)g.At(stand.X, stand.Y).Biome]}  {Bearing(stand.X, stand.Y)}    {Sim.Temperature(g, stand.X, stand.Y, 0)} ℃";
        string state = plot == null ? "採取    収穫物 1 個と種 1 個" :
            $"収穫    {plot.Amount} 個と種 2 個    {(plot.Watered ? "水やり済み" : "水やりなし")}\n" +
            (stand.Mature(g) ? "今が収穫時期。" : "収穫予定    " + FarmDate(plot.Ready));
        if (stand.Patch is { } patch)
            state = $"{Game.BearingFrom(stand.X, stand.Y, patch.FromX, patch.FromY)} の株から広がった\n" +
                (stand.Mature(g) ? state : "成熟予定    " + FarmDate(patch.Ready));
        if (plot != null)
            state += plot.ProtectedUntil > g.Turn ? $"\n侵食防止    あと {(plot.ProtectedUntil - g.Turn + 11) / 12} 時間" : "\n[草取り・手入れ] で侵食を防げる。";
        string warning = plant.Touch > 0 ? "\n踏むときも摘むときも接触に注意。" : "";
        if (plant.Airborne) warning += "\n飛散物は足元と周囲 1 マスに届く。";
        return location + "\n" + state + "\n\n" + Flora.Describe(plant) + warning;
    }

    Row PlantRow(Farming.Stand stand, Action cancel)
    {
        var plant = stand.Species;
        string title = !stand.Mature(g) ? (stand.Plot != null ? "栽培中" : "若芽") : stand.Plot == null ? "採取" : "収穫";
        string note = FarmDescription(stand);
        bool canAct = stand.Mature(g) && P.Distance(stand.X, stand.Y, 0) <= 1;
        if (!canAct && stand.Mature(g)) note += "\n\n隣まで近づくと採取できる。";
        void Take()
        {
            void Harvest() => Act(() => Farming.Reap(g, stand));
            if (plant.Touch > 0)
                Confirm("触れると反応する植物を摘む", "採取時にも接触の効果が発生する。\n\n" + note, Harvest, cancel);
            else Harvest();
        }
        var style = PlantGlyph(g, stand);
        return new Row($"{title}  {Column(plant.Name, 23)}{Bearing(stand.X, stand.Y)}", note, canAct ? Take : null, style.Tint);
    }

    void FarmingMenu()
    {
        int level = Talents.Level(P, Talent.農業);
        var nearby = Farming.Nearby(g).Select(c => Farming.At(g, c.X, c.Y, 0)).OfType<Farming.Stand>().ToList();
        int seeds = P.Bag.Count(i => i.Kind == Kind.Seed && !Markets.Unpaid(i));
        List<Row> entries =
        [
            new($"耕して種をまく    手持ち {seeds} 個",
                "種・種菌は市場の棚で買える。草原や村で植物を採取すると、種も手に入る。\n\n" +
                "自生地と適温の合う草むらか大地を選ぼう。足元と隣接 8 マスが対象。道具は不要。\n\n" +
                $"農業 Lv {level}    成長時間 −{(level - 1) / 2}%    収量 +{(level - 1) / 25}\n種まきと収穫で上達する。",
                SeedInventory, Moss),
            new($"畑の記録    {g.Plots.Count} 区画",
                "離れていても適温の時間だけ育つ。収穫予定は季節や昼夜の気温を含んでいる。\n\n[Enter] 一覧を開き、行きたい畑に目印を付ける。", Gardens, Gold),
            new("近くの自生地を探す", "視界内の野草やキノコを調べ、地図に目印を付ける。\n\nw  作物    h  薬草    m  キノコ\nv  生育中    V  収穫期\n\n赤い字の植物は触れると反応したり飛散物を出したりする。[X] で近づく前に調べよう。", WildPlants, Aqua),
            new("草取り・手入れ", "飛んできた種や伸びた地下茎からも若芽が出る。不要な株を取り除くか、根の仕切りを直して侵食から畑を守ろう。", WeedMenu, Moss),
            new("繁殖の記録", "旅先の植物がどこから広がったのか、直近の 24 件を確認する。", SpreadHistory, Dim)
        ];
        foreach (var stand in nearby.OrderByDescending(s => s.Plot != null))
        {
            entries.Add(PlantRow(stand, FarmingMenu));
            if (stand.Plot is not { Watered: false } plot || stand.Mature(g)) continue;
            bool local = Farming.LocalWater(g);
            string cost = local ? "近くの水源を使う。無料。" : "蒸留水 1 本を使う。市場と魔法店で買える。";
            long ready = Farming.Forecast(g, stand.Species, stand.X, stand.Y, plot.Sown, plot.Hours, true);
            bool available = ready < plot.Ready && (local || Farming.Flask(g) != null);
            string effect = ready >= plot.Ready ? "まもなく収穫できるので水やりは不要。" :
                $"収穫予定\n水やり前    {FarmDate(plot.Ready)}\n水やり後    {FarmDate(ready)}";
            string text = cost + "\n\n" + effect + "\n\n水やりは一株につき 1 回。近くに川・オアシス・集落があれば蒸留水は消費しない。";
            void Irrigate() => Act(() => Farming.Water(g, stand));
            entries.Add(new($"水やり  {Column(stand.Species.Name, 21)}{Bearing(stand.X, stand.Y)}", text,
                !available ? null : local ? Irrigate : () => Confirm("蒸留水を 1 本使う", text, Irrigate, FarmingMenu),
                available ? Sky : Dim));
        }
        if (nearby.Count == 0) entries.Add(new("採取できる植物なし", "地表で w・h・m に隣接すると採取できる。", null, Dim));
        Open($"栽培・採取    /    農業 Lv {level}    /    {Location}   {Sim.Temperature(g, P.X, P.Y)} ℃",
            entries, CraftMenu, nearby.Count > 0 ? 5 : 0);
    }

    void WeedMenu()
    {
        List<Row> entries = [
            new("畑に根の仕切りを施す", "周囲 1 マスと足元の畑を 3 日間、地下茎や菌糸による侵食から守る。\n\nまいた直後の種も 1 日間は保護される。仕切りを直せるのは前の手入れから 1 日後。", () => Act(() => Farming.Tend(g)), Moss)
        ];
        foreach (var (x, y) in Farming.Nearby(g))
        {
            if (Farming.At(g, x, y, P.Z) is not { Plot: null } stand) continue;
            string text = "根から刈り取る。収穫物は得られない。\n3 日間、野草が生えず、すぐに種をまける。\n\n" + FarmDescription(stand);
            entries.Add(new($"除去   {Column(stand.Species.Name, 24)}{Bearing(x, y)}", text,
                () => Confirm("野草を刈り取る", text, () => Act(() => Farming.Weed(g, stand)), WeedMenu), PlantGlyph(g, stand).Tint));
        }
        Open("畑の手入れ    /    足元と周囲 1 マス", entries, FarmingMenu);
    }

    void SpreadHistory()
    {
        var entries = g.PlantChanges.AsEnumerable().Reverse().Select(c =>
            new Row(Column(c.Name, 23) + Bearing(c.X, c.Y), RecordText(c.Text) + "\n\n[Enter] 定着した場所に目印を付ける。\n新しい株がすでに育っていることもある。",
                () => Mark(c.X, c.Y, c.Name + "が定着した場所"), c.Text.Contains("侵食") ? Coral : Moss)).ToList();
        if (entries.Count == 0) entries.Add(new("まだ記録がない", "訪れた土地や畑で、日付が変わるたびに繁殖を判定する。", FarmingMenu, Dim));
        Open("繁殖の記録    /    新しい順", entries, FarmingMenu);
    }

    void WildPlants()
    {
        var list = new List<Farming.Stand>();
        int radius = Sim.Radius(g);
        if (P.Z == 0)
            for (int y = P.Y - radius; y <= P.Y + radius; ++y)
                for (int x = P.X - radius; x <= P.X + radius; ++x)
                    if (Farming.At(g, x, y, 0) is { Plot: null } stand && Sim.CanSee(g, x, y)) list.Add(stand);
        var entries = list.OrderBy(s => P.Distance(s.X, s.Y)).Select(s =>
            new Row(Column(s.Species.Name, 24) + Bearing(s.X, s.Y), FarmDescription(s) + "\n\n[Enter] 地図に目印を付ける。",
                () => Mark(s.X, s.Y, s.Species.Name + "の自生地"), PlantGlyph(g, s).Tint)).ToList();
        if (entries.Count == 0) entries.Add(new("植物が見当たらない", "地表の草むらが多い場所を探そう。", FarmingMenu, Dim));
        Open("視界内の自生地    /    現在地から近い順", entries, FarmingMenu);
    }

    void Gardens()
    {
        var entries = g.Plots.Values.OrderBy(p => p.Ready).Select(plot =>
        {
            var plant = g.Plants.First(p => p.Id == plot.PlantId);
            var stand = new Farming.Stand(plot.X, plot.Y, plant, plot);
            string title = Column(plant.Name, 22) + (stand.Mature(g) ? "収穫できる" : FarmDate(plot.Ready));
            return new Row(title, FarmDescription(stand) + "\n\n[Enter] 地図に目印を付ける。",
                () => Mark(plot.X, plot.Y, plant.Name + "の畑"), PlantGlyph(g, stand).Tint);
        }).ToList();
        if (entries.Count == 0) entries.Add(new("栽培中の畑がない", "市場の棚で種を買ってみよう。", FarmingMenu, Dim));
        Open("畑の記録    /    収穫の早い順", entries, FarmingMenu);
    }

    void SeedInventory()
    {
        var entries = Inventory.Stacks(P.Bag.Where(i => Farming.FromSeed(g, i) != null)).Select(s =>
        {
            var seed = s.Item;
            var plant = Farming.FromSeed(g, seed)!;
            string status = plant.Biomes.Contains(Here.Biome) && P.Z == 0 ? "この地域に適応" : "ほかの地域向け";
            return new Row(Column(seed.Name, 28) + $"× {s.Count}", $"{status}\n\n{Flora.Describe(plant)}\n\n[Enter] まく場所を選ぶ。",
                () => PlantSeedMenu(seed, true), Moss);
        }).ToList();
        if (entries.Count == 0)
            entries.Add(new("種や種菌を持っていない", "市場で種を買うか、地表で植物を採取しよう。容器から取り出し、未払いなら会計を済ませる。", FarmingMenu, Dim));
        Open("種まき    /    種と種菌", entries, FarmingMenu);
    }

    void PlantSeedMenu(Item seed, bool fromGarden = false)
    {
        if (Farming.FromSeed(g, seed) is not { } plant) return;
        int level = Talents.Level(P, Talent.農業);
        var entries = new List<Row>();
        foreach (var (x, y) in Farming.Nearby(g))
        {
            if (!Farming.Clear(g, x, y)) continue;
            var tile = g.At(x, y);
            bool fits = Farming.CanGrow(g, plant, x, y);
            string label = $"{Column(Bearing(x, y), 14)}{Biomes[(int)tile.Biome]}  {TileName(tile)}  {Sim.Temperature(g, x, y)} ℃";
            string forecast = fits ? "収穫予定    " + FarmDate(Farming.Forecast(g, plant, x, y, g.Turn, Farming.GrowthHours(plant, level), false)) +
                $"\n収量    {Farming.Yield(plant, level)} 個と種 2 個" : "自生地または適温の条件を満たさない。";
            string text = $"{Bearing(x, y)}\n{forecast}\n\n{Flora.Describe(plant)}";
            void Sow() => Act(() => Farming.Sow(g, seed, x, y));
            entries.Add(new(label, text, !fits ? null : (plant.Touch > 0 || plant.Airborne) ?
                () => Confirm("危険な植物を育てる", text, Sow, () => PlantSeedMenu(seed, fromGarden)) : Sow,
                fits ? Moss : Dim));
        }
        if (entries.Count == 0)
            entries.Add(new("耕せる場所がない", "空いている地表の草むらや大地に隣接して種をまこう。\n\n" + Flora.Describe(plant), null, Dim));
        Open(seed.Name + "    /    まく場所を選ぶ", entries, fromGarden ? SeedInventory : () => Pack());
    }
}
