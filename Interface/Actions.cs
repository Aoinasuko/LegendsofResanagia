
using static Resanagia.Ink;

namespace Resanagia;

internal sealed partial class Adventure
{
    // Only stable action IDs are saved. Targets and availability are resolved on each visit.
    sealed record Choice(string Id, int Group, string Name, string Key, string Info, Action Run, string Reason = "");
    static readonly string[] Groups = ["すべて", "移動・探索", "持ち物・戦闘", "人・街", "作業", "記録", "お気に入り"];
    const int ActionRows = 20;
    bool allActions;
    int actionGroup;
    string actionQuery = "";
    List<Choice> choicesHere = [];
    List<Choice> shownActions = [];
    string Shortcut(Keys key) => Shortcuts.Label(Settings.Bindings.GetValueOrDefault(key, key));

    void ActionMenu(bool all)
    {
        page = Page.Actions;
        allActions = all;
        actionGroup = 0;
        actionQuery = "";
        choicesHere = all ? AllChoices() : NearbyChoices();
        FilterActions();
    }

    List<Choice> NearbyChoices()
    {
        List<Choice> list = [];
        void Add(string name, Keys key, string info, Action run, int x, int y)
        {
            string place = x == P.X && y == P.Y ? "足元" : Bearing(x, y);
            list.Add(new("", 0, place + "  " + name, Shortcut(key), info, run));
        }
        void HereAction(string name, Keys command, string info) =>
            Add(name, command, info, () => ExecuteField(command), P.X, P.Y);

        foreach (var a in Visible(1))
        {
            bool pay = P.Bag.Any(i => i.ShopId == a.Id);
            string intent = pay ? "に支払う" : a.Hostile ? "に働きかける" : "と話す";
            Add(a.Name + intent, Keys.T, (pay ? "代金 " + Society.Total(g, a) + "\n" : "") + Profile(a),
                () => Meet(a), a.X, a.Y);
        }
        if (Here.Up || Here.Aquatic && P.Z < 0)
            HereAction(Here.Aquatic ? "浮上する" : "階段を上る", Keys.PageUp, "１階上に移動する。");
        if (Here.Down || Here.Aquatic && Here.Depth + P.Z > 0)
            HereAction(Here.Aquatic ? "潜る" : "階段を下りる", Keys.PageDown, "１階下に移動する。");
        if (Here.ShelfId != 0 && g.Ground.Any(AtFeet))
            Add("商品棚を見る", Keys.G, "品を手にした後は、店主に支払ってから店を出よう。", GroundItems, P.X, P.Y);
        foreach (var item in g.Ground.Where(AtFeet))
        {
            string name = Markets.Unpaid(item) ? "商品" : item.Kind == Kind.Sign ? "看板を読む・書く" : item.Kind == Kind.Container ? "開く" : "拾う";
            Add(name + "  " + item.Label, Keys.G, ItemText(item), () => GroundItem(item, () => ActionMenu(false)), P.X, P.Y);
        }
        if (Errands.Nearby(g) is { } board)
            Add("依頼掲示板", Keys.Shift | Keys.J, "この集落の依頼を読む。", ErrandMenu, board.BoardX, board.BoardY);
        if (g.Camps.Find(c => !c.Destroyed && P.Distance(c.X, c.Y, 0) <= 1) is { } camp)
            Add(camp.Name + "の旗", Keys.Shift | Keys.B, camp.Origin, () => CampMenu(), camp.X, camp.Y);
        if (Local is { IsTown: true } town)
        {
            string name = Here.Facility != Facility.None ? Facilities[(int)Here.Facility] : town.Name;
            HereAction(name + "の施設", Keys.Shift | Keys.B, "支部の利用や、今いる施設の手続きを行う。");
        }
        for (int y = P.Y - 1; y <= P.Y + 1; y++)
            for (int x = P.X - 1; x <= P.X + 1; x++)
            {
                if (!Sim.CanSee(g, x, y)) continue;
                var entries = new List<Row>();
                PlacedRows(entries, x, y);
                foreach (var row in entries)
                    if (row.Choose != null) Add(row.Name.Replace(Bearing(x, y), "").Trim(), Keys.D2, row.Text, row.Choose, x, y);
                if (Farming.At(g, x, y, P.Z) is { } stand)
                {
                    var plant = PlantRow(stand, () => ActionMenu(false));
                    if (plant.Choose != null) Add(plant.Name.Replace(Bearing(x, y), "").Trim(), Keys.Shift | Keys.F, plant.Text, plant.Choose, x, y);
                }
                int tx = x, ty = y;
                foreach (var sign in g.Ground.Where(i => i.Kind == Kind.Sign && i.X == tx && i.Y == ty && i.Z == P.Z && !AtFeet(i)))
                    Add("看板を読む", Keys.X, sign.Inscription, () => { StartInspect(tx, ty); LookKey(Keys.Enter, false, sign); }, x, y);
            }
        if (Sim.Edible(g, P.X, P.Y, P.Z) && P.Hunger < 100)
            HereAction("草や木の実を食べる", Keys.F, "足元のものをその場で食べる。毒に注意。");
        if (Traps.Nearby(g).Any())
            HereAction("罠を解除する", Keys.C, "発見済みの罠を選ぶ。失敗すると罠が発動する。");
        if (P.Z < 0 || g.Ground.Any(i => AtFeet(i) && i.Kind == Kind.Container))
            HereAction("隠し扉・罠を探す", Keys.S, SearchHint);
        HereAction("周囲を調査する", Keys.X, "方向キーでカーソルを移動し、Enter で対象を選ぶ。");
        if (HasUsableItem()) HereAction("道具を使う", Keys.A, "手持ちや足元の品から使うものを選ぶ。");
        return list;
    }

    List<Choice> AllChoices()
    {
        List<Choice> result = [];
        bool inTown = Local is { IsTown: true } && P.Z == 0;
        foreach (var (name, cmd) in Shortcuts.Actions)
        {
            if (cmd == Keys.Tab) continue;
            var (group, info) = cmd switch
            {
                Keys.Enter => (1, "周囲の人物・足元の品物・設備を調べて行動を選ぶ。"),
                Keys.X => (1, "調査カーソルを移動し、地形・人物・アイテム・看板や道標の文字を読む。X でも開閉。"),
                Keys.V => (1, "施設の場所・階層と階段・世界地図を確認。"),
                Keys.M => (1, "世界地図で拠点を選び、目印をつける。渡りの術で移動。"),
                Keys.U => (1, "目印へ自動歩行。地下や塔では地表に向かう階段へ。水中では浮上する。"),
                Keys.Y => (1, "筏に乗る・降りる。水に入る前に準備する。"),
                Keys.PageUp => (1, "上り階段を使う。水中では浮上。Shift+, でも上る。"),
                Keys.PageDown => (1, "下り階段を使う。水中では潜水。Shift+. でも下りる。"),
                Keys.Space => (1, "その場で１行動待つ。テンキー5も同じ。ピリオドは速度に関係なく１ターン待つ。"),
                Keys.S => (1, SearchHint),
                Keys.C => (1, "発見済みの床や容器の罠を選んで解除する。失敗すると罠が発動する。"),
                Keys.I => (2, "持ち物の使用・鑑定・着脱・収納・共有・置く・返品・博物館登録。"),
                Keys.A => (2, "道具を使う。看板・道標に文字を書く、薬を飲む・投げる、巻物や魔法書を読む、魔法杖を振る、種をまく。"),
                Keys.G => (2, "足元の品・商品棚・宝箱・鞄を開く。看板の読み書き。コンマでも拾える。"),
                Keys.W => (2, "武器、防具、装飾品、ペット用防具を装備。熟練度と耐性を確認。"),
                Keys.H => (2, "全体HP、部位の働きと負傷・欠損、属性耐性と突然変異を調べる。"),
                Keys.N => (2, "六大能力、技能、呪文の熟練、種族適性を調べる。"),
                Keys.F => (2, "足元の草や木の実を食べる。毒に注意。"),
                Keys.R => (2, "休息・睡眠。安全な場所を選ぶ。"),
                Keys.K => (2, "覚えた呪文を唱える。鑑定・治癒・魔力充填も含む。"),
                Keys.O => (2, "弓で撃つ。矢を準備し、射撃する相手を選ぶ。"),
                Keys.Shift | Keys.O => (2, "矢の束を選択し、薬を塗る。"),
                Keys.T => (3, "話す・噂・売買・代金の支払い・雇用・救出・攻撃・手なずけ・婚姻。"),
                Keys.P => (3, "仲間、家系、婚姻、捕虜と待遇を確認。"),
                Keys.Shift | Keys.B => (3, "街の施設、宿屋、神殿、教会での再生、役所、ギルド、開拓・定住、盗賊の根城の破壊。"),
                Keys.Shift | Keys.J => (3, "依頼掲示板の近くで募集、ほかでは引き受けた仕事を確認。"),
                Keys.D => (4, "木を伐る・穴を掘る・採掘・支柱撤去・壁を壊す。方向を指定。"),
                Keys.B => (4, "工法と材質を選び、壁・床・階段・橋・柱・家具を建てる。"),
                Keys.D1 => (4, "鉱石・宝石と地質の図鑑。金床のそばで精錬。"),
                Keys.D2 => (4, "設置物の利用・解体・共有・防具立ての着替え・建築の工法。"),
                Keys.Shift | Keys.F => (4, "料理・栽培・採取・鍛冶・製薬・道具製作・製本など。"),
                Keys.J => (5, "噂の断片、不要な情報、生活の知恵、発見した生物の知識を確認。"),
                Keys.Shift | Keys.H => (5, "年代記・国・土地・技術・研究・家具の歴史を調べる。"),
                Keys.L => (5, "旅の記録を画面全体で読む。L でも開閉。"),
                Keys.Shift | Keys.S => (5, "今の冒険をセーブして続ける。"),
                _ => throw new InvalidOperationException(name)
            };
            string why = cmd switch
            {
                Keys.C when !Traps.Nearby(g).Any() => "足元・隣接するマスや手持ちの容器に発見済みの罠がない。",
                Keys.A when !HasUsableItem() => "使える道具がない。",
                Keys.G when !g.Ground.Any(AtFeet) => "足元に品がない。",
                Keys.U when g.MarkX < 0 && P.Z == 0 => "地図に目印が必要。",
                Keys.PageUp when !Here.Up && !(Here.Aquatic && P.Z < 0) => "上り階段か水中で使う。",
                Keys.PageDown when !Here.Down && !(Here.Aquatic && Here.Depth + P.Z > 0) => "下り階段か潜れる水辺で使う。",
                Keys.O when Gear.Range(P.Weapon) <= 1 => "弓を装備する。",
                Keys.O or (Keys.Shift | Keys.O) when !Shafts().Any() => "会計済みの矢を用意する。",
                Keys.F when P.Hunger >= 100 => "満腹だ。",
                Keys.F when !Sim.Edible(g, P.X, P.Y, P.Z) => "食べられる植物がない。",
                _ => ""
            };
            result.Add(new(cmd.ToString(), group, name, Shortcut(cmd), info, () => ExecuteField(cmd), why));
        }
        void Extra(string id, int group, string name, string key, string info, Action run, string why = "") =>
            result.Add(new(id, group, name, key, info, run, why));
        var work = Shortcut(Keys.Shift | Keys.F);
        Extra("wait-turn", 1, "１ターン待機", ".", "その場で何もせず５分待つ。速度に左右されない。", () => ExecuteField(Keys.OemPeriod));
        Extra("run", 1, "連続歩行", "Shift+方向", "走る方向を選ぶ。最長20歩。敵や分岐、危険を見つけると停止する。", () => page = Page.RunDirection);
        Extra("guild", 3, "ギルド", Shortcut(Keys.Shift | Keys.B), "戦士の修練、魔術師の注文、盗賊の取引。", GuildMenu,
            !inTown ? "支部のある街か村で利用。" : Justice.Wanted(g, Local!.Id) ? "手配中のため利用できない。" :
            !Guilds.Branches(g, Local).Any() ? "この集落に支部がない。" : "");
        Extra("custody", 3, "捕虜と待遇", Shortcut(Keys.P), "拘束・収容・面会・解放。", PrisonMenu);
        Extra("cooking", 4, "料理", work, "焚火や旅鍋で調理。食材を採集し、死体を解体する。", CookingMenu);
        Extra("garden", 4, "栽培・採取", work, "種まき・水やり・収穫・農業。", FarmingMenu);
        Extra("liquid", 4, "液体の採取", work, "水をくむ、樹液や露を集める。", GatherLiquids);
        Extra("flora", 4, "植物図鑑", work, "作物・薬草・キノコを調べる。", () => Herbarium());
        Extra("weapon", 4, "武器鍛冶", work, "習得済みの製法で武器を鍛える。", () => Patterns(Kind.Weapon));
        Extra("armor", 4, "防具鍛冶", work, "習得済みの製法で防具を鍛える。", () => Patterns(Kind.Armor));
        Extra("potion", 4, "製薬", work, "原料と調薬台で薬を作る。", () => Plans(Kind.Potion));
        Extra("tools", 4, "道具製作", work, "鞄・容器・松明・看板・檻を作る。", () => Plans(Kind.Tool));
        Extra("book", 4, "製本・魔法書", work, "写本机で本を作る。", () => Plans(Kind.Book));
        Extra("scroll", 4, "製本・巻物", work, "写本机で巻物を作る。", () => Plans(Kind.Scroll));
        Extra("salvage", 4, "装備を解体する", work, "装着していない装備を材料に戻す。", SalvageMenu);
        Extra("station", 4, "作業台を探す・設置する", work, "借りられる店の設備、手持ちの作業台を確認。", StationMenu);
        Extra("save-menu", 5, "一時停止", "Esc", "オプション・サウンド・グラフィック・キーコンフィグ・セーブしてタイトルに戻る。", Pause);
        Extra("guide", 5, "ヘルプ", "F1", "操作早見表、旅の手引き。", Help);
        return result;
    }
}
