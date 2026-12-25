using static Resanagia.Ink;
namespace Resanagia;

internal sealed partial class Adventure
{
    void Journal(bool old = false, int selected = 0)
    {
        var records = g.Rumors.Where(r => r.Obsolete == old && (r.Level > 0 || r.Obsolete)).Select((r, j) =>
        {
            if (old && r.ItemId != 0)
                return new Row($"[入手済]  {r.Name}", $"{r.EventYear}年   {r.Detail}\n\n[Enter] 製作の歴史を見る",
                    () => History(itemId: r.ItemId, cancel: () => Journal(true, j)), Gold);
            var people = g.Actors.Where(a => r.Sources.Contains(a.Id)).Select(a => a.DisplayName(g));
            string degree = new[] { "不明", "曖昧", "明確", "確実" }[r.Level];
            return new Row($"[{degree}]  {(r.Level > 0 ? r.DisplayName(g) : Perception.Hidden(g, r.ActorId) ? "何か" : r.Subject)}", Society.RumorText(g, r) +
                "\n\n証言者\n" + string.Join("\n", people) + (r.Level == 3 ? "\n\n[Enter] 世界地図で位置を確認" : "\n\n別の人からも証言を集めよう。"),
                r.Level == 3 ? () => { if (r.Z != 0 && g.Site(r.SiteId) is { } home) Atlas(home.X, home.Y); else Atlas(r.X, r.Y); }
            : null, old ? Dim : r.Level == 3 ? Aqua : r.Level == 2 ? Gold : Paper);
        }).ToList();
        if (records.Count == 0) records.Add(new("まだ情報はない", old ? "すでに倒した敵や手に入れた品の情報はこちらに移る。" :
            "町の人の隣で [T] を押し、噂話を聞こう。酒場や役所で竜を知る人を探してみよう。"));
        Open(old ? "情報一覧    /    不要な情報" : "情報一覧    /    追跡中", records, null, selected, JournalTabs, () =>
        {
            if (!old && TabStep < 0) CreatureBook();
            else if (old && TabStep > 0) Notes();
            else Journal(!old);
        });
    }
    void History(int tab = 0, int itemId = 0, Action? cancel = null)
    {
        var names = new[] { "年代記", "諸国", "発明と製法", "集落と遺跡", "技術の系譜", "薬と呪文の研究", "家具の来歴" };
        var known = Known().ToHashSet();
        IEnumerable<Row> records = tab switch
        {
            0 => g.History.AsEnumerable().Reverse().Select(e =>
            {
                var site = g.Site(e.SiteId);
                bool located = site != null && known.Contains(site);
                if (e.DecorId != 0) return DecorRecord(g.Decor[e.DecorId - 1], located);
                string summary = e.Text.Contains("根城") ? RecordText(e.Text) : e.Text;
                string detail = site == null ? summary : (e.ItemId == 0 ? "" : site.Name + "\n") +
                    SiteInfo(site, !e.Text.Contains(site.Origin)) + (located ? "\n\n[Enter] 地図を見る" : "\n\n所在地は未確認");
                return new Row($"{e.Year,4}年  {summary}", detail, located ? () => Atlas(site!.X, site.Y) : null,
                    e.ItemId != 0 ? Coral : site != null ? Aqua : e.Text.StartsWith('〈') ? Gold : Paper);
            }),
            1 => g.Nations.Select(n => new Row(n.Name, $"{n.Founded}年 建国   {(n.Ruined == 0 ? "存続" : n.Ruined + "年 滅亡")}" +
                Family.Crown(n) + "\n" + Technology.Summary(g, n.Id, true) + "\n\n交戦国\n" + string.Join("\n", g.Nations.Where(t => n.Wars.Contains(t.Id)).Select(t => t.Name)) +
                "\n\n領地\n" + string.Join("\n", g.Sites.Where(s => s.IsTown && s.NationId == n.Id).Select(s => s.Name)), null, n.Ruined == 0 ? Aqua : Dim)),
            2 => g.Catalog.OrderBy(i => i.Year).Select(i => new Row($"{i.Year,4}年   {i.Name}", ItemText(i), null, Hue(i))),
            6 => g.Decor.AsEnumerable().Reverse().Select(d => DecorRecord(d, known.Contains(g.Site(d.SiteId)!))),
            5 => g.Formulas.AsEnumerable().Reverse().Select((f, n) =>
                ResearchRecord(f, () => { History(5, itemId, cancel); cursor = n; })),
            4 => g.Discoveries.AsEnumerable().Reverse().Select(d => new Row(
                $"{d.Product.Year,4}年   {d.Product.Name}", ResearchDetails(d), () => Lineage(d, itemId, cancel),
                d.Product.Kind == Kind.Potion ? Moss : Sky)),
            _ => known.OrderBy(s => s.Founded).Select(s => new Row(s.Name, SiteInfo(s) +
                (s.Origin.Length == 0 ? $"\n\n{s.Founded}年に誕生" : "") + "\n\n[Enter] 地図を見る", () => Atlas(s.X, s.Y)))
        };
        int selected = tab == 0 && itemId != 0 ? g.History.Count - 1 - g.History.FindIndex(e => e.ItemId == itemId) : 0;
        Open($"歴史閲覧    /    {g.Name}    /    {names[tab]}", records, cancel, selected,
            "[Tab] 年代記 / 国 / 製法 / 土地 / 技術 / 研究 / 家具", () => History(Cycle(tab + TabStep, names.Length), itemId, cancel));
    }
    string ResearchDetails(Discovery d)
    {
        var item = d.Product;
        var previous = Technology.Parent(g, d);
        string markets = string.Join("\n", d.Learned.Select(pair =>
        {
            var town = g.Site(pair.Key)!;
            var seller = g.Actors.Find(a => a.Alive && a.Role == Role.Merchant && a.SiteId == town.Id &&
                Markets.Stock(g, a).Any(i => i.DiscoveryId == item.Id));
            string stock = !town.IsTown ? "滅亡" : seller == null ? "在庫なし" : Facilities[(int)seller.Facility] + "に在庫あり";
            return $"{pair.Value,4}年   {town.Name}   {stock}";
        }));
        return $"{g.Nations.Single(n => n.Id == d.NationId).Name}   {g.Site(d.SiteId)!.Name}\n" +
            $"{(item.Kind == Kind.Potion ? "薬学" : "防具")}   第{d.Stage}世代\n\n" +
            $"原型   {previous.Name}\n{item.Effect}   {previous.Power} → {item.Power}" +
            (item.Kind == Kind.Armor ? $"\n重量   {Inventory.Kg(previous.Weight)} → {Inventory.Kg(item.Weight)}" : "") +
            $"\n\n{item.Recipe}\n\n製法が伝わった街\n{markets}\n\n[Enter] 改良を遡る";
    }

    void Lineage(Discovery d, int itemId, Action? cancel)
    {
        int index = cursor;
        List<Row> entries = [];
        var item = d.Product;
        while (true)
        {
            entries.Add(new($"{item.Year,4}年   {item.Name}", ItemText(item), null, Hue(item)));
            var source = g.Discoveries.Find(r => r.Product.Id == item.Id);
            if (source == null) break;
            item = Technology.Parent(g, source);
        }
        Open($"製法の系譜    /    {d.Product.Name}", entries, () => { History(4, itemId, cancel); cursor = index; });
    }
    static string Service(Facility f) => f switch
    {
        Facility.Tavern => "食事と傭兵の雇用（35 G）。入口で [T] → 情報屋。鑑定や噂の調査、生活の知恵を買える。",
        Facility.Smith => "武器・防具・鍛冶素材を扱う。製法の伝授と作業台の貸出。",
        Facility.Magic => "魔法書、巻物、魔力薬、紙とインク。製薬や製本を学べる。",
        Facility.Market => "松明、食料、薬、部族との交換品。ときどき義手や義足が入荷する。製薬や道具作りを学べる。",
        Facility.Inn => "食事付きの宿泊（5 G）。",
        Facility.Hall => "周辺地図の発行、他国への工作。",
        Facility.Temple => "解毒と傷の治療（12 G）。失った部位の再生は教会 [R] で受けられる。",
        Facility.Church => $"全身再生の奇跡（{Restoration.Fee} G）。全ての傷と傷跡を癒し、失った部位と義肢を生身に戻す。",
        Facility.Home => "地元の暮らしを知る人が住んでいる。",
        _ => "衛兵の詰め所。昼夜交代で巡回する。"
    };
    IEnumerable<(int X, int Y, Facility Type)> Doors(Site town)
    {
        foreach (var (x, y, tile) in g.Cells(town, 0))
        {
            if (tile.Terrain != Terrain.Door) continue;
            foreach (var (dx, dy) in new[] { (0, -1), (0, 1), (1, 0), (-1, 0) })
            {
                var f = g.At(x + dx, y + dy).Facility;
                if (f != Facility.None) { yield return (x, y, f); break; }
            }
        }
    }
    void Guide()
    {
        if (HasLevels) { OpenFloors(); return; }
        if (Local is not { IsTown: true } s) { Atlas(P.X, P.Y); return; }
        var records = Doors(s).OrderBy(d => d.Type == Facility.Tavern ? 0 : (int)d.Type).Select(d =>
            new Row($"{Facilities[(int)d.Type]}   {FacilityMark(d.Type).Glyph}   {Bearing(d.X, d.Y)}", Service(d.Type) +
                "\n\n[Enter] 入口まで歩く\n[T] 近くの人に話す\n[Shift+B] 施設を利用する\n\n" + SiteInfo(s),
                () => Travel(d.X, d.Y), FacilityMark(d.Type).Color));
        Open(s.Name + "    /    街の案内", records.Append(BoardGuide(s)).Append(
            new Row("郷土の家具", "この地に残る家具の来歴を調べる。\n\n*  飾り    _  絨毯    v  観葉植物\no  食卓    h  腰掛け\n|  衝立    ]  飾り棚", () => LocalDecor(s), Lilac)));
    }
    Row DecorRecord(DecorDesign d, bool located)
    {
        var town = g.Site(d.SiteId)!;
        return new($"{d.Year,4}年  {d.Glyph}  {d.Name}", Heritage.Describe(g, d) +
            (located ? "\n\n[Enter] 発祥地を地図で見る" : "\n\n発祥地の場所は未確認"),
            located ? () => Atlas(town.X, town.Y) : null, d.Color);
    }
    void LocalDecor(Site town)
    {
        var furnishings = g.Cells(town, 0).GroupBy(c => Heritage.At(g, c.X, c.Y, 0))
            .Where(group => group.Key != null).OrderByDescending(group => group.Key!.Year);
        Open(town.Name + "    /    郷土の家具", furnishings.Select(group =>
        {
            var d = group.Key!;
            var sample = group.MinBy(c => P.Distance(c.X, c.Y));
            return new Row($"{d.Glyph}   {d.Name}", Heritage.Describe(g, d) +
                $"\n\nこの地に {group.Count()} 点\n最寄りの品    {Facilities[(int)sample.Tile.Facility]}   {Bearing(sample.X, sample.Y)}\n[Enter] 目印を付ける",
                () => Mark(sample.X, sample.Y, d.Name), d.Color);
        }), Guide);
    }
    void Civic(Facility facility = Facility.None)
    {
        if (CampMenu()) return;
        if (P.Z != 0 || Local is { EndZ: not 0 }) { Guide(); return; }
        if (Local is not { IsTown: true } town)
        {
            var settlers = g.Actors.Where(a => a.Alive && a.Companion && !Perception.Hidden(P, a) && !a.Detained && !Family.Child(a) && a.Z == 0 && a.Role != Role.Animal);
            if (!settlers.Any()) { g.Log("村を築くには、定住する仲間が必要だ。"); return; }
            Open("新しい村を築く", settlers.Select(a => new Row(a.Name, Profile(a) + "\n定住すると一行から離れます。",
                () => Confirm("村を築く", a.Name + "が定住し、村長になります。", () => Act(() => WorldGen.Found(g, a))))));
            return;
        }
        if (facility == Facility.None) facility = Here.Facility;
        if (facility == Facility.None) facility = Doors(town).FirstOrDefault(d => P.Distance(d.X, d.Y) == 0).Type;
        var opts = new List<Row>();
        if (Justice.Wanted(g, town.Id))
        {
            opts.Add(new("手配中   施設の利用を拒まれた", SiteInfo(town), null, Coral));
            facility = Facility.None;
        }
        else if (Guilds.Branches(g, town).Any()) opts.Add(new("ギルド支部を訪れる", "この集落の支部とサービスを確認する。", GuildMenu, Gold));
        if (facility is Facility.Smith or Facility.Tavern or Facility.Market or Facility.Magic)
            opts.Add(new("製作    /    料理・鍛冶・製薬・道具・製本", "製法や材料、熱源と作業台を確認できる。", CraftMenu, Gold));
        if (facility == Facility.Inn) opts.Add(new("泊まる   5 G", Service(facility), () => RestOptions(true), Gold));
        if (facility == Facility.Church) opts.Insert(0, ChurchService(town));
        if (facility == Facility.Temple) opts.Add(new("祈祷を受ける   12 G", Service(facility), () => Healing(() => Act(() =>
        {
            if (P.Gold < 12) { g.Log("金貨が足りない。"); return false; }
            P.Gold -= 12; Sim.Detox(P, 10000); Sim.Heal(g, P, 10000); g.Log("祈りの光が傷を癒した。"); return true;
        }), () => Civic(facility)), Aqua));
        if (facility == Facility.Hall)
        {
            opts.Add(new("周辺地図の発行   3 G", "まだ訪ねていない遺跡などを、近い順に三か所まで地図に記す。", () => Act(() =>
            {
                var nearby = g.Sites.Where(s => !s.Discovered && !s.IsTown && s.Kind != SiteKind.Lair)
                    .OrderBy(s => P.Distance(s.X, s.Y)).Take(3).ToArray();
                if (nearby.Length == 0 || P.Gold < 3) { g.Log("地図を発行できなかった。"); return false; }
                P.Gold -= 3; foreach (var s in nearby) s.Discovered = true;
                g.Log("世界地図に記した。 " + string.Join("、", nearby.Select(s => s.Name))); return true;
            }), Gold));
            opts.Add(new("他国への工作", "密告をきっかけに戦争を引き起こす。相手の国の衛兵に注意。", () =>
                Open("密告の標的", g.Sites.Where(s => s.IsTown && s.NationId != town.NationId).Select(s => new Row(s.Name,
                    SiteInfo(s), () => Confirm("開戦を仕向ける", s.Name + "の国との戦争を引き起こします。", () => Act(() => WorldGen.War(g, town, s)))))), Coral));
        }
        foreach (var a in Visible(1).Where(a => !a.Hostile)) opts.Add(new(a.Name + " に話しかける", Profile(a), () => Meet(a)));
        opts.Add(new("街の案内", SiteInfo(town), Guide));
        Open(town.Name + "    /    " + Facilities[(int)facility], opts);
    }
    string ControlGuide()
    {
        string Entry(int i)
        {
            if (i >= Shortcuts.Actions.Length) return "";
            var (name, command) = Shortcuts.Actions[i];
            string key = Shortcuts.Label(Settings.Bindings.GetValueOrDefault(command, command));
            return $"{key,-8} {name}";
        }
        var lines = new List<string>
        {
            "矢印・テンキーで移動と近接攻撃。右下はテンキー3。",
            "Shift+方向で連続歩行。Tab の中で / 検索、F 登録。",
            ""
        };
        int half = (Shortcuts.Actions.Length + 1) / 2;
        for (int i = 0; i < half; i++)
        {
            string left = Entry(i);
            lines.Add(left + new string(' ', Math.Max(1, 28 - Grid.Width(left))) + Entry(i + half));
        }
        lines.Add("");
        lines.Add("Esc  一時停止 → オプション → キーコンフィグ");
        if (Settings.Bindings.Count != 0) lines.Add("追加キーを優先表示。基本キーも使えます。");
        return string.Join('\n', lines);
    }
    void Help()
    {
        var prior = page; int selected = cursor;
        Open("旅の手引き    /    LEGENDS OF RESANAGIA", [
            new("操作早見表   /   フィールド", ControlGuide(), null, Aqua),
            new("右欄の見方", "上段は世界名、気温、日時と現在地。中段は自分の全体HP、MP、満腹度と身の状態。水中では残りの息も表示する。負傷した部位のうち、危険な順に３か所を表示する。全身の部位別HPは [h] で確認できる。\n\n下段は視界内の生物を近い順に５体まで表示する。記号の背景が赤い相手は敵、青緑は仲間。\n\n知識が確信的になるとHPが分かる。■ は１個が最大HPの１割。「不死の骸」なら頭、ほかの全体HPのない生物なら胴や胸などのコア部位を示す。[;] で調べたい相手に合わせ、Enter で選ぼう。"),
            new("探索・生物の知識", "[s]   隠し扉・床や容器の罠を探す。\n[c]   発見した罠を選んで解除する。\n[.]   何もせず１ターン待つ。\n[h]   自分の体調を見る。\n\n" + SearchHint + "\n赤い ^ は床の罠、赤い = は危険な容器。解除に失敗すると罠が発動する。\n\n[J] から左で生物の記録へ。交戦で知識が深まる。一度見た生物なら酒場の情報屋に調べてもらえる。\n\n世界地図には訪れた区画と隣の８区画を記録する。探索した地図と生物の知識は次の旅人が引き継ぐ。"),
            new("行動を探す・登録する", "[Enter] ここでできること。話せる相手、階段、足元の品、近くの家具を一覧にする。\n\n[Tab] 全行動。左右で分類を選び、[/] で検索。看板・道標・書く、などの言葉で探せる。検索中の Esc は検索語を解除。\n\n[F] でお気に入りを登録・解除する。登録すると先頭に表示される。\n\n[A] 道具を使う  [G] または [,] 拾う"),
            new("移動と調査・ログ", "[Shift+方向] 最長20歩。分岐や危険の手前で停止。キー入力で中止する。[Esc] はそのまま一時停止。\n\n[;] または [X] で調査。方向キーで１歩、Shift 併用で５歩。Enter で対象を選ぶ。もう一度 [;] で閉じる。\n\n[/] または [L] でログを開閉。上下で１行ずつ、PageUp・PageDown で１頁ずつ移動。Home で最古、End で最新。"),
            new("01   不老不死の血","世界のどこかにある「不老不死の竜の住処」を探し、水色の D、リザナギアに挑もう。\n\n竜のブレスは触れた部位の耐性を無視する。強い武具、治癒薬、仲間を揃えると心強い。竜は地下４階にいる。",null,Gold),
            new("02   最初の一日","[V] から酒場を選び、入口まで歩こう。隣の人に [T] で話しかけて噂を集める。傭兵は35 Gで雇える。\n\n[I] から鑑定の魔法書を読み、魔法店で火矢の本を買うのもよい。\n\n[J] の「確実」な情報を選ぶと地図で位置を確認できる。"),
            new("03   歩く・調べる","方向キーかテンキーで移動。斜めはテンキーの 7 9 1 3。Q E Z は左上・右上・左下。敵の方向を押すと近接攻撃。\n\n[.] １ターン待機   [Space] １行動待機\n[;] または [X] で調査。方向キーで対象に合わせ、Enter で選択。[;] で戻る。\n[G]  足元の物を拾う・開く\n[F]  草や木の実などを食べる\n[/] または [L]  ログを開閉。上下でスクロール。"),
            new("04   街と仲間","[T] 隣の相手に話す。商人なら売買と鑑定、捕虜なら救出、動物なら餌付け。\n[V] 街の案内。施設の数や場所は街ごとに異なる。\n[Shift+B] 宿屋・神殿・教会・役所の入口や室内で手続き。教会 [R] は欠損も治せる。\n[Shift+B] 荒野で仲間を定住させ村を築く。\n[P] 仲間と自分の能力を調べる。空腹の仲間には食べ物を渡そう。"),
            new("05   装備・魔法・情報","[I] 未鑑定でも使ったり装備したりすると、同じ品の名前を覚える。詳しい性能は鑑定で分かる。\n\n唯一品は未鑑定でも [Enter] →「製作の歴史を見る」で年代記を開ける。手放した後は [J] → [Tab] の「不要な情報」から読み返せる。\n\n[K] 未鑑定の本で覚えた魔法の正体は自分で唱えると分かる。MPが足りないと、発動後に不足１につき全体HPを５失う。\n[J] 情報一覧。複数の証言で曖昧、明確、確実の順に判明。\n[Shift+H] 年代記・諸国・発明・集落を閲覧。\n[Tab] タブの切替"),
            new("06   休息と危険","[R] 眠る。夜は暗い。松明を使い、眠るなら宿が安全。頭・首・胴・脳のいずれかの HP が尽きると即死。腕は命中、脚は回避に影響する。高低差、毒、気温にも注意。\n\n死亡後は二年後の同じ世界で、存命の実子を選ぶか新たな旅人を作成できる。"),
            new("07   記号の読み方",
                "@ 人間系  F 妖精  G ノーム   h 人型   g ゴブリン  o オーク\n" +
                "a 昆虫  b スライム  c 鶏  d 犬・狐  e 目玉  f 猫  l 精霊\n" +
                "D 竜  & 悪魔  H 巨人  B コウモリ  P 菌類  X 幻獣  W 亡霊\n\n" +
                "# 壁    + 扉    ^ 岩    ~ 水・溶岩    = 橋\nR 鉱石  ◆ 宝石  O 支柱\n" +
                "w 作物  h 薬草  m キノコ  v 若芽  V 収穫期\n\n" +
                "施設    $ 市場   P 神殿   R 教会   I 宿屋\n" +
                "室内    o 食卓  h 腰掛け  _ 絨毯  v 観葉植物\n" +
                "        * 紋飾り  | 衝立  ] 飾り棚\n\n" +
                ") 武器  ] 防具  ! 薬    ? 魔法書  / 魔法杖\n~ 巻物  % 食料  i 松明  * 交換品  ↑ 矢\n" +
                "X 死体  k 調味料  r 資材  s 種    : 道具\n= 容器  | 看板  & 檻\n\n" +
                "残留効果    ! 罠    % 霧    * 魔法陣    ~ 薬液\n" +
                "[;] で調査し、[Enter] で対象を選ぶ。\n\n金の背景が自分。赤い背景は敵、緑は仲間。"),
            new("08   地図・記録","[M] 地域図は１マスが100×100歩。\n[Space] 群島全図と切り替える。\n[Tab] 拠点を選ぶ。Enter で目印を付ける。\n[U] 目印へ移動。歩行中は任意のキーで止まる。\n\n[Shift+S] 保存    全画面はオプション → グラフィック\n[Esc] 一時停止。メニューでは１つ戻る。\nオプションで表示、通知音、追加キーを設定。自動移動中も [Esc] で停止して開ける。\nウィンドウを閉じると自動保存される。"),
            new("09   階段・吹き抜け・崖","<  上り階段  [PgUp] または Shift＋,\n>  下り階段  [PgDn] または Shift＋.\n○  吹き抜け    ▼  崖\n\n穴へ歩くと下の床まで落下する。[X] で落差を調べよう。\n\n[V] 遺跡や渓谷では階層図。上下で階を切り替え、Tab で階段を選択する。\n[U] 地表へ向かう既知の階段を使う。"),
            new("10   海と川・筏","[Y] 筏を準備してから水へ。最初の街から東へ110歩の橋で川を渡れる。\n\n筏なしで踏み込むと最大３層沈む。息が尽きると胴に毎ターン５ダメージ。\n\n[PgUp] 浮上    [PgDn] 潜水\n水面まで戻ったら [Y] で筏に乗ろう。"),
            new("11   渡りの術","地図で探索した陸地や案内を得た地点を選び [G]。６MP で遠方や離島へ渡れる。400歩より遠い目印には [U] からも使える。\n\n地表の陸地で敵がいないときに使う。初めは1,000歩ごとに５分間詠唱。負傷や敵の接近で中断する。\n\n５歩以内の仲間は一緒に移動する。"),
            new("12   地下と追跡","地下は昼でも暗い。松明を持とう。\n\n浅層    地下１～30階\n深層    地下31～50階\n\n最も深い迷宮は地下50階まで続く。\n全階で同時に時間が進む。敵は目撃した階段や新しい足跡を頼りに、別の階まで追ってくる。"),
            new("13   持ち物と速度","[I] 持ち物は27種類まで。装備中の品も重さに含む。合計30 kgを超すと動きが鈍る。\n\n速度100で１行動５分。速度50では10分、200では２行動で５分。重すぎる荷物は安全な場所に置いていこう。\n\n[G] 足元の箱や鞄（=）を開く。\n[I] 携行中の容器を開く。\n[Tab] しまう・取り出すを切り替える。"),
            new("14   傷と治療","[h] で体調を開き、[↑↓] で部位の働き・負傷・欠損を調べる。[Tab] で耐性や変異へ。\n外層への攻撃が内層に届くと、外層の実損の50%が内傷になる。部位ごとの確率は [h] で確認できる。\n\n治癒薬や魔法は全身なら各部位に通常量、部位なら１か所に２倍、傷なら１つに３倍。出血や凍傷を優先しよう。\n\nHPが０の部位は欠損し、通常の治癒では再生しない。欠損再生の薬・術か教会で治そう。雑貨屋の義手・義足は [I] で装着できる。"),
            new("15   武具と熟練度","[W] 部位を選んで装備。隣にペットがいるときは獣衣や獣鎧も選べる。\n[Tab] 武器の熟練度・装備による耐性も確認できる。\n\n片手武器なら二刀流や盾との併用が可能。弓と両手武器は左右の腕と手が必要。\n腕か手を失うと、その手の武器や盾を足元に落とす。義手か再生でその側に装備できる。\n[Shift+O] で矢を選び [O] で射撃。武器を使うと種類ごとに熟練度が上がり、威力と命中が増す。"),
            new("16   属性と変異","[h] の耐性は１段階５％で被害と発症率に働く。局所と全身の効果は合算される。火矢などの術には魔法耐性も有効。\n\n煙と蒸気の中では吸い込んだときの効果にも注意。水で火を消し、水損を防ぐ鞄で薬や本を守ろう。\n\n変異薬や混沌で体が変わることがある。利点も欠点もある。"),
            new("17   技術と博物館","[Shift+H] で歴史を開き [Tab] で「技術の系譜」へ。薬や鎧の改良前後と伝わった街を確認できる。現地の市場や鍛冶屋を訪れよう。\n\n[I] で鑑定済みの唯一品を選び「博物館に登録」。手元の品は残る。別の世界を始めてもタイトルの [M] で性能と来歴を見返せる。\n\n長い説明は [Shift+PgUp/Dn] でスクロール。"),
            new("18   矢と薬","鍛冶屋の棚で矢を買い、[Shift+O] で使う束を選ぶ。重さと威力は材質で変わる。\n\n「薬を塗る」で薬１本を使い、束の残りすべてを加工できる。火油なら火炎、雷油なら電撃を与える。\n\n[O] で射撃。外れても１本使う。撃ち尽くしたら次の束を選ぼう。"),
            new("19   棚と支払い","金色の「=」に立って [G] で品を手に取り、店を出る前に店主の隣で [T] を押して支払う。返却は [I] から。\n\n未払いの持ち出しや [D] で店の壁を壊すと店主や衛兵が敵対する。５～７日ごとに新しい品が入荷する。"),
            new("20   街道と根城","[X] で道標や遺体を調べる。[A] で手荷物か足元の看板に書き込む。\n\n護衛と荷馬を連れた行商人に [T] で話し、取引したり次の町を教わったりできる。\n\n盗賊は遺体から装備を奪う。根城の守備を倒し、赤い「F」の隣で [Shift+B] を押して破壊すると、隠された品を取り戻せる。"),
            new("21   家族と継承","[P] で家系を確認。親しい成人同士なら [T] から婚姻を申し込める。伴侶のそばで [R] を押すと特別な休息を選べる。妊娠から出産まで45日。\n\n死亡画面の [Enter] で二年進む。実子が生きていれば一覧から選び、その子自身の持ち物や技能で旅を続けられる。親の遺品は死亡地点を探そう。"),
            new("22   ギルド","街や村の中で [Shift+B → ギルド]。支部ごとにサービスが異なる。\n\n戦士は武器ごとの修練を重ねられる。魔術師は魔法書と巻物を販売。欲しい術は次の入荷に合わせて注文しよう。盗賊は盗品を買い取り、奴隷も扱う。"),
            new("23   捕虜と反乱","隣にいる成人の人型 NPC を [P → 捕虜と待遇] で選ぶ。麻痺や意識不明の間に拘束し、壁と扉のある独房か、市場で買って [I] で置いた檻に収容する。\n\n面会は１時間おき。意志が尽きると奴隷として同行させられる。食事や待遇を確認しよう。反乱度が100に達すると敵対する。"),
            new("24   六大能力と成長","[N] で筋力・耐久・器用・知力・魔力・魅力の基礎値、装備や変異の補正と経験値を確認できる。100点で基礎が１上がり、余りは持ち越す。\n\n関連する行動や栄養のある食事で成長する。[I] の食料には今食べた場合の獲得量も出る。\n\n物理命中は器用と筋力（弓は知力）、回避は器用と耐久で決まる。"),
            new("25   行動技能と魔法","[N] → [Tab] で行動技能、呪文熟練、種族適性の順に切り替える。種族に応じて初期レベルと経験の伸びが変わる。通常６点で１レベル、上限は99。\n\n交渉で買値が下がる。調合で矢の追加威力が上がる。水泳で長く潜れる。\n\n[K] の術は魔法書の強さと本人の熟練度で効果が変わる。攻撃魔法は命中率も確認しよう。武器の熟練度は [W] → [Tab]。"),
            new("26   料理と解体", "[Shift+F] → 料理。焚火や旅鍋で調理し、足元や荷物の死体を解体できる。\n\n[A] → と殺用ナイフで隣の意識不明の相手を解体し、人肉・獣肉・切り身のいずれか１点と残った内臓を得る。相手は死亡する。\n\n[T] で教わるか、食材２点と調味料で試作しよう。人肉や毒は加熱後も危険。"),
            new("27   鍛冶と道具作り", "[Shift+F] で製作一覧。鍛冶屋で [T] を押し、武器や防具の製法を教わる。材料を棚から [G] で取り、[T] で支払う。不要な装備は解体して材料にできる。\n\n道具の製法は市場や鍛冶屋で学べる。店の作業台を借りるか、携帯用を [I] で設置する。"),
            new("28   製薬・製本と読書", "魔法店で [T] を押して製法を教わり、[Shift+F] で製作する。術を覚えて正体を知れば、その術の製法も使える。薬は調薬台、魔法書と巻物は写本机で作る。\n\n[I] や [A] で魔法書を読む。普通の本は３～５回、強い術の本は１～２回で崩れる。失敗しても読書技能は育つが、混乱や暴走に注意。\n\n成功すると [K] で唱えられる回数が５～30回増える。０回で灰色になった術は、もう一度本を読んで補充しよう。巻物は１回使い切り。"),
            new("29   栽培と繁殖", "[Shift+F] → 栽培・採取。草原や村で自生株を探し、市場で種や種菌を買う。適温の土地で種まき、水やり、収穫ができる。\n\n地下茎で増える種類に畑が侵食される。手入れで根を仕切ろう。植物図鑑からは適温や飛散物の作用も調べられる。"),
            new("30   薬と呪文の研究", "[Shift+H] → [Tab] を５回。研究を選び [Enter] で材料や先行研究をたどる。[Shift+F] → 液体の採取で原料を集め、製薬で薬を作ろう。\n\n発生手段 → 条件 → 効能の順に読む。滞在には連続２ターンが必要。飲んだり矢に塗った場合、滞在効果は出ない。"),
            new("31   照準と残る効果", "[K] で歴史から生まれた術を選ぶか、[I] で巻物を読む、薬を投げる。方向キーで照準、[Tab] で標的切替、[Home] で足元、[Enter] で発動。\n\n光線は貫通し、発射物は手前に当たる。罠や霧は地面に置ける。薬液や爆発は自分も巻き込む。"),
            new("32   依頼と報酬", "広場の「?」の上か隣で [Shift+J]。住民に [T] で直接頼み事を聞いてもよい。薬草や品物、動物の肉を届けたり、名指しされた盗賊を倒したりしよう。\n\n受注中の依頼は野外でも [Shift+J] で読める。毎節１日と16日に入れ替わる。期限までに依頼人に [T] で報告すると、報酬と信頼が得られる。"),
            new("33   酒場の情報屋", "[V] で酒場へ向かい、入口で [T] → 情報屋。旅人の噂は 3 G、裏を取った情報は 20 G。生活の知恵は 8 G で、植物の生態や料理、製薬、製本を学べる。[J] → [Tab] ２回で読み返せる。\n\n店には未鑑定の武具や薬、本や巻物も並ぶ。会計後、情報屋なら 5 G で鑑定を頼める。"),
            new("34   襲撃の目撃者", "直接でも間接でも、あなたが住民を１人殺すと襲撃になる。衛兵が鎮圧に向かい、戦える衛兵がいなくなると住民が逃げる。逃げた人が他の集落に着くと、襲撃の噂が広がり始める。\n\n手配中の街では商売や依頼を断られ、衛兵や傭兵に攻撃される。君主の耳に届けば、街を離れても討伐隊が追ってくる。"),
            new("35   伐採と採掘", "道具を持ち [D] → 方向。木は斧、岩はつるはし。[5] か [.] で足元に竪穴。地表はショベル、地下はつるはしを自動で使う。能力や道具で所要時間が変わる。掘ったら隣に退避する。[B] → 穴の方向で階段か床を作ろう。\n\n[1] → [Tab] で鉱脈や宝石の分布を確認。鉱石は金床のそばで地金に精錬できる。"),
            new("36   建築と家具", "市場・鍛冶屋・魔法店の店主から [T] で工法を学ぶ。[B] → 方向（足元は [5] か [.]）→ 工法と材質を選び [Enter]。前回の建築にカーソルが合う。作業中も周囲は動き、負傷すると中断。\n\nベッドのそばで [R] 休息すると自然治癒が速まる。自作の壁にたいまつを掛けると、取り付けた側を照らす。家具のそばで [2]。防具立てと装備をまとめて交換できる。"),
            new("37   全体HPと気絶", "全体HPが０以下になると通常は気絶し、半分まで回復すると復帰する。頭・首・胴の傷は全体HPを２倍減らす。頭・首・胴・脳のいずれかを失うと即死する。\n\n心臓などを失うと臓器不全に陥り、毎ターン全体HPが減る。この間に全体HPが０になると死亡する。急いで欠損を再生しよう。\n\n[;] で相手を調べよう。全体HPのない生物は気絶しない。「不死の骸」を持つゾンビや骸骨は首や胴が壊れても動き、頭の破壊で倒れる。"),
            new("38   性格と賢さ", "[X] で住民の目立つ性格３つと賢さを確認。[T] で家族や交友関係も調べられる。性格は相性や交渉にも影響する。仲が険悪な住民同士は喧嘩し、殺し合いになることもある。\n\n賢さが低い者は危険な薬でも飲む。人間並みなら自分への被害を避け、賢さが高い者は敵の耐性や仲間の位置も考えて術を使う。"),
            new("39   魔法杖", "魔法店や宝箱で見つかる「/」は、軸と触媒に術を封じた道具。[I] で選び、方向キーや [Tab] で狙って [Enter]。MPは使わない。\n\n残り０回でも捨てずに、[K] の魔力充填や巻物で回復しよう。魔法店か塔で魔術師に [T] で頼むと、１回分につき３ Gで満充填できる。"),
            new("40   収納の共有", "自作の鞄・箱・宝箱は [I]、地面に置いた収納は [G] で開く。自作の防具立ては近くで [2]。最初は非共有。\n\n共有すると、近くの仲間や自分の村の住民が必要な道具を取り出して使う。残しておきたい品は非共有の収納へ移しておこう。"),
            new("41   郷土の家具", "街で [V] → 郷土の家具を開くと、現地に残る家具の由来が読める。[Enter] で最寄りの品に目印を付ける。室内では [X] で家具を選び [Enter]。\n\n[Shift+H] → [Tab] ６回で家具の来歴。国の紋をあしらった飾りや地元の絨毯、戦争や交易から生まれた品を年代順にたどれる。"),
            new("42   住民同士の争い", "[T] → 家族と交友関係で、親しさが −75 以下の相手は「険悪」と表示される。近くで顔を合わせると、短い喧嘩や、命を落とすまで続く決闘が起きることがある。\n\n住民が相手を殺した場合、地元の衛兵は殺した本人を追う。"),
            new("43   橋の建設", "街道の = は川を渡る橋。木橋は黄褐色、石橋は青灰色。[X] で材質と橋の下を調べられる。\n\n雑貨屋か鍛冶屋で工法を学び、岸や橋から [B] → 方向 → 橋。木材か石材を使い、１マスずつ水や吹き抜けを渡そう。橋の上に壁や家具を置ける。橋を壊すと真上の建築物も壊れる。"),
            new("44   崩落と支柱", "どの岩、壁、柱、自作の上り階段からも７歩以上離れたマスは、真上が崩落する。斜めも１歩。支えが次々に失われると、さらに上の階も崩れる。巻き込まれると押し出され、材質に応じて負傷する。\n\nO は通り抜けられる柱。[X] で調べ、坑道を広げる前に [B] で支柱を立てよう。既存の柱の撤去は [D] → 方向、自作の柱は [2]。"),
            new("45   液体の流れ", "水や溶岩の近くで床を抜くと、液体が下の階に流れ込む。流れに巻き込まれると人も動物も押し流される。\n\n掘り進める前に退路を確保しよう。浸水した坑道では空気の残量に気を配り、近くの乾いた床に逃げよう。"),
            new("46   床と階段", "初めから使える工法。木材、石材、金属のうち１種類を床なら１個、階段なら２個用意する。[B] → 穴の方向で床を張ると穴を塞げる。階段なら下の階につながる。\n\n平地で [B] → [5] → 階段を選び、[PgUp] で２階へ。[B] → 隣の方向で床を広げよう。上階を支える柱は下の階に建てる。[PgDn] で下りる。[2] で解体。")
        ], () => { page = prior; cursor = selected; });
    }
}

