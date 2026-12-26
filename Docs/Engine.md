# エンジン設計と検証

[旅の手引き](README.md)　｜　[世界生成](World.md)　｜　[人と物](Society.md)　｜　[生物と時間](Simulation.md)

## 実行環境

Windows x64、C#、.NET 10。ゲームの描画単位、地形生成、経路探索、視界、戦闘、時間進行、記録形式をプロジェクト内で実装した。ウィンドウ・キー入力・日本語の文字入力に Windows Forms、グリフの出力に Windows GDI を使う。ゲーム用の外部エンジンや追加の NuGet パッケージは使わない。

実行ファイルは [Play/LegendsOfResanagia.exe](../Play/LegendsOfResanagia.exe)。.NET のランタイムを同梱する。日本語表示には Windows の日本語フォントを使用する。開発には .NET 10 SDK を使う。

## ディレクトリ

| 場所 | 内容 |
| --- | --- |
| [src](../src) | [プロジェクト](../src/LegendsOfResanagia.csproj)と本体の C# ソース |
| [XML](../XML) | 本体の定義、[翻訳とランダム生成の語彙](../XML/Language) |
| [SampleMods](../SampleMods) | XML だけの作例 2 件と、外部 DLL を使う作例 3 件 |
| [Mods](../Mods) | ソースから起動したときに有効化する MOD とその設定 |
| `Ref/Sound/` | [BGM 素材](Bgm.md)。外部素材は `Ref/` に置き、Git の管理から除外 |
| `Test/` | 開発環境専用の検証ソース。Git 管理と配布から除外 |
| [Docs](.) | ゲームの仕様、操作、検証手順 |

[Content](../src/Content) の下に本体の XML と同名のフォルダを設け、読み込み処理と関連するゲーム内処理をまとめている。例えば [Items](../src/Content/Items)、[Passives](../src/Content/Passives)、[Effects](../src/Content/Effects) が対応する。これに加えて [History](../src/Content/History) と [ItemNames](../src/Content/ItemNames) がランダム生成を担当する。画面は Interface、共通状態と読込は Engine、複数の定義にまたがる処理は Simulation、Society、World に置く。

起動時は言語設定を読み、[前提・競合と読込順](Modding.md)を検査してから、許可された [DLL のクラス](ModHooks.md) を読み込む。`RegisterDefinitions` で有効な MOD が独自の XML を登録した後、XML の対応表、[翻訳](Localization.md)、語彙を準備する。各定義を読み込んで検査が済むと `OnDefinitionsLoaded` を通知する。保存時は世界に関わる MOD の構成とバイオーム・構造物の識別子の並びも記録し、再開時には一致を確認してから `OnLoaded` を通知する。

| 位置 | 主な責務 |
|---|---|
| [src/Program.cs](../src/Program.cs) | ウィンドウ、入力の振り分け、保存・再開、本体の起動 |
| [ModCatalog.cs](../src/Engine/Modding/ModCatalog.cs) と [Mods.cs](../src/Interface/Mods.cs) | [MOD一覧](Modding.md)と起動時の共通検査、DLL の許可、設定の保存、再起動と復旧 |
| [Targeting.cs](../src/Interface/Targeting.cs) と [武器の標的](../src/Content/Weapons/Targeting.cs) | 視界内の敵から[標的を指定](Controls.md#標的を選んで撃つ)、追跡、失効の判定 |
| [CombatVisuals.cs](../src/Content/CombatVisuals/CombatVisuals.cs) | 射撃、術、吐息の視界内の経路と範囲を色付き文字で描画 |
| [Fishing](../src/Content/Fishing) と [Fishing.cs](../src/Interface/Fishing.cs) | [釣り](Fishing.md)の水面の連結判定、餌の消費、魚の抽選、技能経験 |
| [Actions.cs](../src/Interface/Actions.cs) と [ActionMenu.cs](../src/Interface/ActionMenu.cs) | [周囲の行動と全行動](Controls.md)の候補、実行条件、検索、よく使う行動の登録 |
| [Travel.cs](../src/Interface/Travel.cs) と [Walking.cs](../src/Interface/Walking.cs) | 調査、経路探索、連続歩行と停止条件の再検査 |
| [UseItems.cs](../src/Interface/UseItems.cs) と [Containers.cs](../src/Interface/Containers.cs) | 所持品と足元の使用候補、拾得の絞り込みと負荷予告 |
| [Danger.cs](../src/Interface/Danger.cs) と [Fieldwork.cs](../src/Interface/Fieldwork.cs) | 周囲に及ぶ効果、破壊や掘削の危険を行動前に確認 |
| [AttackMethods.cs](../src/Content/AttackMethods/AttackMethods.cs) | 武器と生物の技、部位による絞り込み、重み付き抽選 |
| [CombatLog.cs](../src/Simulation/CombatLog.cs) | 攻撃した側と受けた側の動詞、見える名前、通知の色 |
| [Log.cs](../src/Interface/Log.cs) | 9行のログと全画面ログの折り返し・色分け・スクロール |
| [src/Interface/Pause.cs](../src/Interface/Pause.cs) | [一時停止とオプション](Options.md)の画面と入力、設定の変更、通知音を鳴らす条件 |
| [src/Engine/Preferences.cs](../src/Engine/Preferences.cs) と [src/Engine/Shortcuts.cs](../src/Engine/Shortcuts.cs) | 設定の保存、フィールドの追加キー、競合検査と早見表の元データ |
| [src/Engine/Model.cs](../src/Engine/Model.cs) | 世界の状態、座標、各オブジェクトの ID と乱数列 |
| [XML](../XML) と [src/Engine/XmlData.cs](../src/Engine/XmlData.cs) | 起動時に本体と MOD の定義を検査。生物・品物・世界の定義に加え、[道具の用途](../XML/ToolUses.xml)、[店の在庫](../XML/ShopStocks.xml)、[釣り](../XML/Fishing.xml)、[戦闘演出](../XML/CombatVisuals.xml)を読み込む。[XML の編集方法](Data.md) |
| [Flora.cs](../src/Content/Plants/Flora.cs) と [PlantSpread.cs](../src/Content/Plants/PlantSpread.cs) | [品種](Flora.md) の生成、[畑と野生株](Farming.md) の成長、侵食と繁殖、[くわで耕した土地と集落の作物](../src/Content/Plants/Fields.cs)の管理 |
| [Alchemy.cs](../src/Content/Alchemy/Alchemy.cs) と [Apothecary.cs](../src/Content/Alchemy/Apothecary.cs) | 年ごとの[薬と呪文の発見](Alchemy.md)、原料と製法、店頭への供給 |
| [Arcana.cs](../src/Content/Alchemy/Arcana.cs) と [Residual.cs](../src/Content/Alchemy/Residual.cs) | [照準と射線](Arcana.md)、投擲、全階の罠・残留効果と滞在記録 |
| [Exposure.cs](../src/Content/Reactions/Exposure.cs) と [PlantEffects.cs](../src/Content/Reactions/PlantEffects.cs) | 放出方法、発動条件、効能、確率と耐性の判定 |
| [src/Engine/Geography.cs](../src/Engine/Geography.cs) | 64 ビットの座標、地表の生成と変更の保持、水深、探索済みの範囲 |
| [Bridges.cs](../src/World/Bridges.cs) | [橋](Bridges.md)の材質と下の地形、橋床と上の設備の破壊 |
| [Storeys.cs](../src/Content/Furniture/Storeys.cs) | [床と階段](Storeys.md)の配置・解体、階段の両端と踊り場、自作の上階の記録 |
| [Stability.cs](../src/Content/Furniture/Stability.cs) | [支柱と崩落](Collapse.md)の範囲、上の階への連鎖、退避先の探索と負傷 |
| [Flow.cs](../src/Simulation/Flow.cs) | [液体](Flow.md)の流入候補、浸水した床と開口部、流れに伴う生物の移動 |
| [src/Engine/Grid.cs](../src/Engine/Grid.cs) | 文字セル、文字幅、折り返し、色合成、変更セルの差分描画 |
| [Stats.cs](../src/Content/Skills/Stats.cs) と [Talents.cs](../src/Content/Skills/Talents.cs) | [六大能力と技能](Progression.md) の基礎値・装備・変異、部位 HP と MP の再計算、行動と呪文の成長 |
| [SkillDefinitions.cs](../src/Content/Skills/SkillDefinitions.cs) | [技能の初期値・成長率](Skills.md) と種族ごとの補正、獲得した経験の端数 |
| [ItemLevels.cs](../src/Content/Items/ItemLevels.cs) | [品物のレベル](ItemLevels.md)、攻防と能力の補正、住民と敵の初期装備 |
| [Interface](../src/Interface) | 登録、フィールド、地図、旅の手引き、会話と行動の一覧、世代交代 |
| [World](../src/World) | 地形、街道、構造物、政治、年代記と歴史上の出来事 |
| [Society](../src/Society) | 工房、現物、住民、店、物々交換、仲間、証言、[料理](Cooking.md) と [鍛冶・製作](Workshop.md) |
| [Simulation](../src/Simulation) | 生物の生成、周囲の行動、戦闘、部位、生存条件、時間 |
| [Test](../Test) | 生成の検査、個別のルール、キー入力による冒険、画像の出力 |

## 状態の流れ

1. `Adventure.Generate` が正の整数のシードを受け取る。地形と歴史、工房と地域技術、住民、敵と動物、対象にひも付いた噂の順で世界を用意する。歴史は年で安定ソートする。
2. 名前とプロフィールはプレイヤーの `Actor` に入る。旅人は `Game.Player` に分け、ほかの生物は `Game.Actors` に保持する。生物、個々の所持品、国、拠点には同じ通し番号から ID を割り当てる。
3. メニューや入力画面を開いても時間は止まったまま。ゲームに影響する操作は `Adventure.Act` を経由し、行動直前の実効速度で `Sim.SpendAction` が所要時間を計算する。成功した行動で `Game.PendingTime` に `100 / 速度` を加え、整数部分だけ `Sim.Tick` を実行する。端数は保存する。睡眠、帰還の詠唱、[伐採・採掘と建築](../src/Simulation/Fieldwork.cs)は一ターンずつ専用のループで進める。
4. 時計の更新後に全階層の生きている個体を処理する。現在の階に関係なく代謝、呼吸、睡眠、追跡、捕食などが進む。噂の達成状況を確認し、死亡と＊勝利＊の画面を通常のメニューより優先する。
5. 死亡または引退で次世代へ進むと、政治と地域技術の年次処理を二回呼び、日付と時刻を保って年だけを二年進める。移動や戦闘などの通常ターンは省略するが、出生・加齢・相続や遺品の略奪を処理する。`AwaitingHeir` を保存してから、前の旅人の ID を両親のどちらかに持つ存命の人物を列挙する。実子を選んだ場合はその人物を `Actors` から取り出して `Player` に移し、同じ ID を保つ。新規作成も選べる。再開時は保存済みの時点から候補を再計算する。

### 方向指定と作業時間

[方向入力](../src/Interface/Fieldwork.cs)は移動・攻撃と同じ八方向を使う。D と B を押した後だけ中央の 5 とピリオドを足元に割り当てる。テンキーを Num Lock オフで使ったとき、Windows が送る Home や Page Up などと独立したキーを拡張キーフラグで区別する。

- 作業時間は「作業量 × 100 ÷ 作業効率 ÷ 実効速度」を切り上げたターン数で、最低 1 ターン。1 ターンは 2 分。開始時の能力から決め、通常行動の端数は使わない。完了時にもう一度材料と地形を調べる。
- 伐採の作業量は 600、横穴と岩は 740、竪穴は 960。効率は 25 ＋ 道具の評価 ＋ 筋力 × 5 ＋ 耐久 × 3 ＋ 対応技能 × 2。評価は道具の基本性能 × 30 ＋ 品物のレベル ＋ 希少度の段階値 × 10。コモンは段階値 0。
- 建築の作業量は 160 ＋ 主材料の個数 ×（加工の手間 ＋ 材質の重量百分率）＋ 副材料の合計個数 × 90。加工の手間は木材 140、金属 260、石材 300、宝石 350、ほかは 120。効率は 35 ＋ 器用 × 6 ＋ 筋力 × 4 ＋ 道具製作 Lv × 2。どの作業も効率の下限は 50。
- 建築の選択位置は `Actor.LastPlan` と `LastMaterial` で記憶する。世代交代で別の旅人になったとき、前の旅人の選択を持ち越さない。

### 描画

画面は横 136 × 縦 44 セル。各セルに文字、前景色、背景色、占有幅を記録する。日本語の全角文字や地形の一マスを半角二セルで表し、フィールドは 49 × 34 マスを同時に表示する。セルのピクセル寸法はウィンドウの大きさに合わせて整数倍で変える。

通常の画面は文字と色だけで構成する。タイトルや登録画面にイラストを置かず、HP は現在値と最大値を出す。[死亡時の墓](../src/Interface/Grave.cs)と[＊勝利＊の王冠](../src/Interface/Screens.cs)は文字絵で描く。前回フレームと変化があるセルをオフスクリーンの画像に描き、まとめてウィンドウに転送する。名前などの入力時に限り、該当行に枠のない入力欄を置いて IME を使えるようにする。

[英字選択](../src/Interface/MenuLetters.cs)は表示と決定で同じページ先頭と予約キーを使う。入力待ち・文字入力・危険確認を優先する。通常の一覧は 26 行、全行動は 20 行でページを区切り、カーソル位置に応じて文字を振り直さない。項目が決まると Enter と共通の処理を呼ぶ。英字の押しっぱなしでは次の画面を決定しない。

操作の参考は変愚蛮怒の[所持品表示](https://github.com/hengband/hengband/blob/4cce5d59f022c616fcd8b4387b2438ac34bc7b9e/src/view/display-inventory.cpp)と[種族選択](https://github.com/hengband/hengband/blob/4cce5d59f022c616fcd8b4387b2438ac34bc7b9e/src/birth/birth-select-race.cpp)。項目の前に英字を表示し、候補を見ながら選べるようにした。

地形の既知情報と、今見えている生物・品物を区別する。壁や岩で射線が切れ、その奥の生物や品物は見えない。街にいるときは建物の案内図を暗く重ね、昼間は周辺の地形も参考として表示する。

[フィールド](../src/Interface/Field.cs)の可視マスを描く際に生物を集め、[右欄](../src/Interface/Sidebar.cs)に渡す。プレイヤーを除いた同じ階の生存者を距離順、同距離では敵対優先で5体まで選ぶ。「確信的」な生物の HP 表示には、`HeadOnly` があれば `Head`、それ以外は `HasVitality` が有効なら全体 HP、無効なら `Core` の現在値と最大値を使う。知識が足りない場合は HP の代わりに知識の段階を記す。調査や魔法の照準は同じ領域を使い、上下の端では地図をスクロールする。

画面では内部座標を地名、階数、方角と歩数で示す。照準や出発点を基準にする場合も `Game.BearingFrom` で八方向移動の距離を求める。ログなどの地点表記は表示時に整え、保存された記録や看板の本文を変更しない。

### 階層と座標

![魔術師の塔の最上階](Images/Tower.png)

- X・Y は 0 ～ 99,999、Z は −100 ～ ＋100。地表だけで 100 億マスある。キーは `((long)z * H + y) * W + x`。地下を含めて符号付き 64 ビットで扱う。各階の探索記録、植物の再生時刻、地面の品、生物とその帰宅先も階を区別する。
- 地表は座標と世界の種から `WorldGen.Natural` で生成する。街道は線分として保存し、通過する区画を検索用に登録する。集落や建造物、渓谷などの変更箇所を `Game.Surface` に保持し、上下階の建造物や渓谷の底は `Game.Levels` に持つ。海と川は水面から水深分だけ水中を参照できる。存在しない階の参照は通行不能な岩壁として扱う。
- 地表の建設では `SiteId` を設定し、区画外の恒久的な変更には `Game.Pin` を使う。`CommitTerrain` は拠点の変更を確定し、再生成できる一時データを解放する。探索時の一時データは 65,536 マスを目安に整理する。野外や水中で見た場所は 32 × 32 マスごとに 128 バイトのビット列として記録し、読み直すときに復元する。
- `Site.MinZ` と `MaxZ` は地表を含む階の範囲。`EndZ` が塔の最上階か地下の最深部になる。ダンジョンの深さの上限は `WorldGen.MaxDungeonDepth` の 50 階で、海底などを含む世界の下限 `Game.MinZ` とは独立している。同じ階の段差に使う `Height` は別に保持する。階が異なる相手には通常の近接攻撃や会話、射撃は届かない。
- [src/Content/Structures/Levels.cs](../src/Content/Structures/Levels.cs) は各階を敷地に合わせて生成し、四方向の歩行距離を測って次の階段を置く。上下の床に対応する `Up` と `Down` を立てる。縦穴の周囲には迂回路を作る。追加の穴や移動しない人物は、その場所を塞いでも隣接する床がつながっている場合にだけ置く。
- [麻ロープ](../src/Content/Items/Rope.cs) は穴の上端から着地点まで各マスの元の地形と上下の接続、両端の階を `Tile.Rope` に記録する。設置後は階段と同じ接続を使い、敵も追跡できる。火炎が触れると、同じ攻撃の効能を解決してから全区間の地形を戻し、低い位置にいた生物から順に落下を処理する。足場のある下端にいた生物は落ちない。
- [src/Simulation/SimVertical.cs](../src/Simulation/SimVertical.cs) は階段の両端、同行者と着地点を調べる。穴では同じ座標を下へたどって最初の床を探し、着地後にダメージを適用する。致死傷の場合は着地した階に遺品を置く。
- [src/Interface/Floors.cs](../src/Interface/Floors.cs) は選択中の階とその上下を並べる。閲覧階を切り替えても生物の位置や各階の視界は変化しない。世界地図が示すのは地表の入口。証言は対象そのものの階と座標も持つ。

### 経路

[世界地図の探索](../src/Engine/Cartography.cs)は 100 × 100 タイルごとの開示状態を `Game.ChartRows` にビットで保存する。到着時に現在地と隣の 8 区画だけを開く。確実な証言の目的地は案内として扱い、周囲の地形は着くまで伏せる。

[品物と魔法](ItemKnowledge.md)は二つの単位で記録する。世界の `Game.KnownItems` は品名・種類・原型・効能・処方と唯一品の ID で照合する。生成時と再開時に各アイテムから同一世界の記録を参照し、鑑定済みかどうかは現物ごとの `Item.Identified` で判断する。未試行の呪文を示す番号は各旅人の `Actor.UntriedSpells` に記録する。

[詠唱の代償](Mana.md)は [Mana.cs](../src/Content/Alchemy/Mana.cs) で計算する。詠唱の成立時に不足量を確定し、発動後に全体HPだけを減らす。魔法でMPやHPが回復した場合も、代償は詠唱開始時の不足分を基準にする。

[生物の知識](CreatureLore.md)は `Game.CreatureRecords` に個体 ID ごとに保存する。発見時に番号を振り、視界内での交戦は同じ個体につき 1 世界ターンに 1 回だけ数える。世代交代でも地図と知識は残る。

[隠し扉と罠](Traps.md)は[地形生成後](../src/Content/Structures/Mechanisms.cs)に配置し、扉は既存の通路同士をつなぐ近道になる。[探知・解除と発動](../src/Content/Structures/Traps.cs)では仕掛けを床と容器で別に管理する。足元が同じでも選んだものだけ解除する。

[地域図](../src/Interface/Atlas.cs) は 1 マスが 100 × 100 タイル。全 1,000 × 1,000 マスのうち、照準を中心に 48 × 30 マスを描画する。地形の中心点を読み、川の流路と街道の線分が区画と交差すれば強調する。Space で見る群島全図は 60 × 30 文字。目的地と現在地は元の世界と同じタイル座標を使う。閲覧しても探索済みの地形や世界の乱数列は変わらない。

[自動移動](../src/Interface/Travel.cs) は地表の 400 歩以内で経路を探す。通常の世界地図では照準、目印、歩行を扱い、[帰還](../src/Content/Alchemy/Recall.cs)の巻物または魔法を使うと訪問済みの拠点を選ぶ地図を開く。転移には 5 回の世界更新を要する。

自動移動は現在の階で八方向の A* を使う。街道、橋、階段を優先し、溶岩、吹き抜け、危険な植物や有害な残留効果、崖や負傷する下り坂は避ける。地下や上階は見たことのあるマスに限る。階段に着いたら次の操作を待つ。1 歩ごとに通常の移動とターン処理を呼び、視界内 8 歩以内の敵、進路の生物、負傷、満腹度 15 以下で止まる。待ち時間中のキー入力でも止まる。戦闘や気温を含む目的地までの無傷の到達は保証しない。

### キー操作と行動の選択

フィールドの入力はキーコンフィグの追加キーを解決してから処理する。[方向キーやテンキーの長押し](../src/Program.cs)では、最初の一歩を即時に処理し、200 ms 後から 60 ms 間隔で次の一歩を試みる。歩くたびに移動処理と描画を行う。二歩目以降は[敵や危険を確認](../src/Interface/Walking.cs)してから進み、キーを離すかフォーカスを失うと止まる。移動方向と Shift の組み合わせは連続歩行に使い、登録のない Shift ＋ 英字を単独の英字として扱わない。画面が切り替わるキーは長押しで次の画面を確定しない。文字入力中は Windows の入力欄で処理する。

- Enter はその場の対象を列挙する。Tab は全行動を開き、行動名・キー・説明を検索する。検索語を正規化し、空白で分けた全単語で絞り込む。お気に入りは `Preferences.Favorites` に操作の識別子だけを保存する。持ち物・相手・座標は毎回選び直す。
- 調査はマスの可視判定を通過した対象だけを表示する。設備や植物の行を表示するときも実行用の処理を引き継がない。詳細画面から調査キーで直接終了できる。
- 通常のフィールドでは直近9行、全画面ログでは直近1,000件のうち40行ずつを表示する。[戦闘と旅の記録](BattleLog.md)では同じメッセージが連続したときに表示だけをまとめる。折り返した後の行を単位として、上下・ページ送りと先頭・末尾の移動を処理する。
- 連続歩行は指示時の既知範囲内を最長20歩進む。目印への移動と同じ一歩ごとの判定を使い、分岐や未探索の場所でも止まる。被弾検出用のカウンターと移動予定は保存しない。フォーカスを失うと移動予定を取り消す。
- [操作確認と旅の終了](../src/Interface/Prompts.cs)はログ欄に表示する。フィールド以外では元の画面下部を使う。`y` は実行、`n` または `Esc` は取消。`PgUp / PgDn` で警告を送る。死亡後の2秒間は入力を受け付けず、次の `Enter` で墓碑へ進む。引退は `Shift+Q → y → @` で確定し、`Enter` で次の世代へ進む。引退した旅人は家族と装備を保ったまま住民になる。
- 攻撃の予告では爆発・通電・煙などの影響範囲を調べるが、命中などの乱数を振らず、視界外の相手の名前を出さない。

### 射線と演出

標的は主人公と敵の組で覚える。敵が視界を外れたり、死亡したり、仲間になったりすれば解除する。標的を指定したまま射程を外れても、自動で近い敵に撃ち直すことはない。射撃時には射程と遮蔽を検査する。NPC の弓兵も自分の矢を消費する。

戦闘の演出は通常プレイ中だけ最大 48 コマを保持する。主人公と同じ階で見えるマスを使い、`GameWindow` のタイマーで 1 コマずつ画面に重ねる。`CombatVisuals.xml` の `stepMs` は 15～150 ミリ秒で、標準は 40。キーを改めて押すと残りの演出を飛ばし、その入力を処理する。演出だけでターンは進まない。標的と演出のデータは保存しない。

### 一時停止と入力

フィールドの Esc は移動経路を消し、同じ入力で `Page.Pause` を開く。選択中の行動や一覧では取消を優先する。停止中は世界のターンを進めず、オプションとヘルプを閉じると元の選択に戻る。セーブしてタイトルに戻る場合は、保存成功後にだけ冒険を閉じる。

追加キー登録中は通常の操作を実行せず、候補キーだけを検査する。登録したキーを基本キーへ読み替えるのはフィールドのみ。F1 の早見表は同じ操作一覧から作る。画面モードはウィンドウ側で適用し、補助文字の色補正は `Grid.Print` に限定する。地形や視界を描く `Grid.Put` はそのまま使う。

### 保存

[オプション](Options.md)は世界と独立した `settings.json` に記録する。変更の都度、一時ファイルを経由して書き込み、成功後に状態を切り替える。読み込みに失敗した場合は初期値を使い、個別に無効なキーは除外して知らせる。MOD の有効状態と実行許可は各導入先の `Mods/ModList.xml` に保存する。

通常の乱数は `Game.State` に 32 ビットの状態を持つ xorshift。遠方の生物の行動には `Game.DistantState` を使う。セーブには種とこれらの乱数状態、属性効能の乱数状態 `Game.EffectState`、傷と変異、速度と行動の端数、個体ごとの能力・経験・変異補正・最大値の補正分・技能ごとの経験と端数、個体と品物のレベル、世界固有の食材と料理、植物と液体、集落の形と畑の所有者、無断収穫を目撃された回数、耕した土地と野生株の繁殖記録、薬と呪文の研究、作動前の罠、残留時間と生物ごとの滞在記録、習得済みの製法、設置した設備、各地の発明と普及年、追跡の手がかり、現物の所在や証言者の ID も含める。メニューの位置、画面用バッファ、地形の一時データ、自動移動の予定経路は保存しない。

**開発中は変更前のセーブデータとの互換性を維持する必要はない。** 互換性のない変更では [開発方針](../AGENTS.md) に従って `src/Program.cs` の `Store.Version` を更新する。旧版の読み込みや変換は行わず、新しい世界で開始する。同一版では保存・再開と世代交代を検証する。

生物は[固定種](Bestiary.md)をもとに生成し、性別、能力値、[生まれつきのパッシブ](Passives.md)の ID、使い切った救命能力、[透明と看破](Perception.md)の残り時間を記録する。本名は内部で維持し、観察者に応じて表示名を決める。

魔法書ごとの読書回数、本人の術ごとのストック、発動待ちの余震や死の宣告、火柱や液体の中身を保存する。[効能の抽選と発動](SharedEffects.md) は別々に処理する。

[部位別の身体](Anatomy.md)は個体ごとに部位の種類・名前・HP と最大 HP、外層と内層の対応・損傷確率、脳と首の位置、義肢の位置、臓器不全の原因となった攻撃者を保存する。欠損は部位 HP が 0 かどうかで判定する。

v0.08 と v0.09 の保存形式 41 は[種族と血統](RaceCatalog.md)、[生態・妊娠・成長](Ecology.md)、[集団襲撃](SpeciesActions.md)、[産卵・孵化の予定と親](Eggs.md)、[フラシア](Flasias.md)の出現周期・警告段階・守り手・古代の遺物・塔の崩落跡に加え、[入水状態と油の保護](WaterExposure.md)、[混ぜた薬](PotionMixing.md)の処方、[罠](Traps.md)に封じた呪文と落とし穴、[装備の呪い](CursedGear.md)、[溶岩](Lava.md)に触れたターン、[武技](MartialArts.md)の来歴・習得状況・再使用時刻、[扉](Traps.md)の開閉・施錠と店主、[幻獣の種族・生態・群れ](BeastSpecies.md)、[生物の初期技能・成長と強敵の体力補正](CreatureGrowth.md)、生物の攻撃手段、傷ごとの出血、場所の証言、ログの色、旅人ごとの入手順、[世界設定](Registration.md)と近接武器の塗布処方・残り命中回数を含む。識別子 `LOR41` と UTF-8 JSON をまとめて Brotli で圧縮する。新しい内容を一時ファイルに書き終えてから `world-41.lor` を置き換える。直前の保存は `world-41.lor.bak`。手動で戻す場合はゲームを閉じ、両方を別の場所にコピーしてからバックアップを `world-41.lor` という名前で戻す。v0.07 の `world-31.lor` など旧版の記録はそのまま残す。

[博物館](Museum.md) は別ファイルの `museum.json` を用いる。登録時に現物のデータと表示文を保存する。新しい世界を生成するときに発行する `Game.WorldId` と品物の ID で展示を区別し、種が同じ世界も別に扱う。

## ビルドと再現テスト

テスト・検証専用のコードはすべてリポジトリ直下の `Test/` に置く。ローカルに `Test/Verification.cs` がある場合だけ、通常ビルドで検証用の入口を使える。`--check`、`--preview`、`--validate-data`、`--check-language`、`--check-mods` はこの環境用。テストを含まないソース一式でも本体はビルド・起動できる。配布用の発行では `-p:IncludeChecks=false` を指定する。

- `GoldChecks` は預けた金貨を使えないこと、分割・合算、死後の回収を確認する。
- `CreationChecks` は設置、解体、材料消費、再製作と製作後の知識を確認する。
- `JournalChecks` は記録の上限、品の効能、製法、家具の継承を保存・再開を挟んで検査する。

- [ContentChecks](../Test/ContentChecks.cs) で語形、銘、パック順、XML の追加・変更・置換・削除を確認する。日本語と英語の画面検査は [翻訳](Localization.md) を参照。
- [ModManagerChecks](../Test/ModManagerChecks.cs) は一時フォルダで前提の順序・循環・版、競合、API、DLL の許可と取消、設定の保存・再試行を検査する。再起動の呼び出しを記録し、テスト中のゲームは閉じない。
- [ExtensionChecks](../Test/ExtensionChecks.cs) は入荷・作業道具、独立した乱数、XML の出所と戦闘演出を検査する。
- [FishingChecks](../Test/FishingChecks.cs) は水域、釣果、技能と保存を確認する。[TargetChecks](../Test/TargetChecks.cs) は軸外の敵への攻撃、遮蔽、NPC の射撃や魔法を確認する。
- [ModHookChecks](../Test/ModHookChecks.cs) は本体と [SunCharm](ModHooks.md) の動作、生成時の通知回数を検査する。
- [HistoryStoryChecks](../Test/HistoryStoryChecks.cs) は[年代記の語彙と史実](HistoryStories.md)を確認する。

リポジトリ直下で実行する。

```powershell
dotnet build src -c Release
dotnet run --project src -c Release -- --check --preview
Get-Content -Encoding utf8 artifacts/report.txt
```

`--check` は通常のセーブに触れず、一時ファイルを使う。成功時は終了コード 0、失敗時は 1。結果は [artifacts/report.txt](../artifacts/report.txt) に出力する。`--preview` は描画結果を同じディレクトリに PNG で書く。両方を指定すると、竜との戦闘と＊勝利＊の画面も出力される。

配布用の画面写真を撮り直すには、検証用の環境で `dotnet run --project src -c Release -- --screenshots` を実行する。タイトル、酒場で竜の噂を聞いた場面、装備を整えた後の持ち物、死亡時の墓碑の4枚を `artifacts/Screenshots/` に出力する。各画像は 1632×1056 の PNG。通常のセーブデータは使わない。

| 検査 | 内容 |
|---|---|
| [ControlChecks](../Test/ControlChecks.cs) | 新キーと廃止キー、移動の取消、検索と永続化、複数対象・視界外・ログの両端 |
| [WalkChecks](../Test/WalkChecks.cs) | 20歩の時間・乱数・敵の行動と停止条件 |
| [UseChecks](../Test/UseChecks.cs) | 看板、道具、商品と拾得、選択中の品への復帰 |
| [DangerChecks](../Test/DangerChecks.cs) | 掘削・取り壊し、射撃・薬・魔法と巻き込み、確認の取消 |
| [PauseChecks](../Test/PauseChecks.cs)・[ShortcutChecks](../Test/ShortcutChecks.cs) | 自動移動の停止、時間と乱数、ヘルプの復帰、3タブ、キー競合・解除・再読込、地形色の維持、通知、保存失敗と再開 |
| [ItemKnowledgeChecks](../Test/ItemKnowledgeChecks.cs) | 初使用、名称の共有と個別鑑定、不明な魔法の操作と初回発動、保存・世代継承 |
| [ReadingChecks](../Test/ReadingChecks.cs)・[SpellStockChecks](../Test/SpellStockChecks.cs) | 読書回数と失敗、混乱・暴走、成長、再読と残数 0 の操作、保存と復元 |
| CreatureGrowthChecks・NpcSpawnChecks | 生成補正・格闘の実戦成長・ボスの体力・衛兵と隊商・保存と再開 |
| MonsterArtsChecks・MonsterArtsWorldChecks | 固有技の範囲と属性、歴史上の魔法と武技の抽選・使用・成長 |
| BeastBirthChecks・BeastMigrationChecks・BeastRaidChecks | 幻獣の種族と生態、フラシアの発生と崩壊、旅・食事・睡眠・集落の襲撃と迎撃 |
| [BestiaryChecks](../Test/BestiaryChecks.cs) | 固定種 310 種と動物 120 種の生成、性別、速度と六大能力、技能・部位別攻撃の定義、危険度別の候補、食用判定 |
| [PassiveChecks](../Test/PassiveChecks.cs) | 能力の割り当て、抽選の境界、反射・治癒の反転、反撃、死亡時の発動、救命状態の保存 |
| [PerceptionChecks](../Test/PerceptionChecks.cs) | 姿・名前の秘匿、調査・図鑑・射撃・AI・装備と再開 |
| [ExtraEffectChecks](../Test/ExtraEffectChecks.cs) | 新規効能 60 種、時間経過、アイテムや栽培への作用 |
| [SharedEffectChecks](../Test/SharedEffectChecks.cs) | XML 全件と抽選率の境界、共通の発動経路、耐性、滞在と即時発動 |
| [BodyEffectChecks](../Test/BodyEffectChecks.cs)・[FieldEffectChecks](../Test/FieldEffectChecks.cs) | 即死と宣告、身体・装備、地形、誕生時の内容、連続・遅延発動 |
| [WeaponEffectChecks](../Test/WeaponEffectChecks.cs) | 矢と装備からの発動、効能の抽選と命中時の確率 |
| [ManaChecks](../Test/ManaChecks.cs) | MP 不足時の代償と気絶、移動と取消、巻物・杖との区別 |
| [AtlasChecks](../Test/AtlasChecks.cs) | 地図の初期範囲、未踏地の案内、旅人の交代と再開 |
| [CreatureLoreChecks](../Test/CreatureLoreChecks.cs) | 発見と個体別の知識、交戦による開示、調査の料金・上限、継承 |
| [TrapChecks](../Test/TrapChecks.cs) | 隠し扉、床と容器にある罠の生成・探知・解除・作動・保存 |
| [SearchControls](../Test/SearchControls.cs) | s、c、Shift+C、h、Shift+H、正確な 1 ターンの待機、開封時の警告と中断 |
| [HudChecks](../Test/HudChecks.cs) | 右欄の配置、全体HP・頭部HP・コア部位HP、視界と表示上限、画面端の調査、座標の非表示 |
| GlyphChecks | XML の記号と生成した物の検査、地図・階層図の描画セルに漢字が混じらないこと |
| BridgeChecks | 橋幅・材質、仲間との渡河、水中、橋上の建物と収納、橋の破壊と再建 |
| FaithChecks / FaithUiChecks | 四柱の加護、作成時の選択、NPCの知性、祈りと奉納、日付の境界、改宗・神罰と保存 |
| AltarChecks / PrayerHealingChecks | 教会、遺跡、ダンジョンの祭壇、状態異常と欠損部位の回復 |
| FaithStoryChecks | 信仰由来の来歴130話、神と品の整合性 |
| CompoundChecks | 複合効能の抽選、詠唱増幅、魔法書と巻物への継承 |
| FreshnessChecks / FreshSuccessionChecks | 鮮度、食中毒、保冷と世代交代 |
| RecallChecks | 未踏地点への転移防止、巻物と魔法の消費、地下からの帰還、5ターンの経過、近距離転移の範囲 |
| StoreyChecks | 穴をふさぐ床、上下からの階段施工、複数階の増築、階段と橋の解体、保存・帰還 |
| StabilityChecks | 斜めを含む 6 歩と 7 歩の境界、採掘・柱・階段・連鎖崩落と押し出し、材質別の被害 |
| FlowChecks | 開口部、階下の浸水、水と溶岩による移動、呼吸、薬液、流入途中の保存と再開 |
| HeritageChecks | 拡張した街区、家具の発祥と伝来、設置場所と通行の両立、現物から由来の照合、保存と再開 |
| TownFightChecks | 住民同士の短い喧嘩と決闘、出血死の扱い、衛兵の追跡、戦闘中の保存と再開 |
| FieldworkChecks | テンキーで八方向の移動と攻撃、方向指定・道具の選択、作業時間、負傷時の中断、再開後の建築の選択位置 |
| [DeathlessChecks](../Test/DeathlessChecks.cs) | 首の欠損による即死、不死の骸の生存条件、首と胴を失った後の戦闘・保存・再開、戦利品の重複防止 |
| [LayerChecks](../Test/LayerChecks.cs) | 直撃部位、内層に届く確率、耐性適用後の半減、二次損傷、臓器不全と再開 |
| [HandChecks](../Test/HandChecks.cs) | 武器・盾の落下、残った手での攻撃、弓、義手、防具立て、仲間の共有装備、装備画面、地下での再開 |
| [AnatomyChecks](../Test/AnatomyChecks.cs) | 部位欠損、失明、飛行、臓器不全と死亡、再生、保存と再開 |
| [AnatomyUiChecks](../Test/AnatomyUiChecks.cs) | 右欄の危険度順、部位別の体調、治療対象 |
| [ButcheryChecks](../Test/ButcheryChecks.cs) | 意識不明の判定、解体時の人肉・獣肉と内臓の取得、所持上限、売値と衛兵の反応 |
| [RestorationChecks](../Test/RestorationChecks.cs) | 義肢の仕入れ・装着、教会の治療、再開 |
| VitalityChecks | 致命部位の倍率、死亡と気絶の区別、半分での復帰、全体HPのない種と個体、別階と再開時の処理 |
| PersonalityChecks | 性格の強い 3 軸、相性、交友関係、XML への軸追加 |
| TacticsChecks | 賢さによる薬、巻物、魔法杖の選択、射線や範囲内の危険、施設の看板 |
| WandChecks | 軸材と触媒の抽選、照準と消費、呪文・巻物・魔術師による充填、残り回数の保存 |
| SharingChecks | 自作の収納、村民と仲間の権限、接近と受け取り、防具の交換、共有設定の保存 |
| ProgressionChecks | 能力経験の持ち越し、上限変化と傷、呪文ごとの熟練度・命中判定・威力、行動技能 |
| FloraChecks・FarmingChecks | 品種の再現性、調理、飛散物、種の購入、栽培、隣の株への侵食、世代交代 |
| AlchemyChecks・ArcanaChecks | 発見年と先行研究、製薬と製本、6 形態、遮蔽、滞在の中断、残留中の保存と再開、照準と研究画面 |
| DefinitionChecks | バイオーム追加と動物の継承、階別の生成命令、魔術師と宝物のレベル、不正な定義の検出 |
| ErrandChecks | 依頼人・条件・期限・報酬、対象個体の識別、好感度、掲示板から受注・報告 |
| TownLifeChecks・GossipChecks | 住民の持ち場、店内待機、衛兵の巡回、48時間の更新、4分野の知識、竜の証言の条件 |
| WorldSecretChecks | 情報屋から全50件の購入、既読管理、継承・再開、売り切れ後の支払い |
| InformantChecks | 酒場の配置、未鑑定商品の割合と会計、鑑定、証言、生活の知恵と保存 |
| JusticeChecks | 直接攻撃、出血、炎上、毒、罠や贈り物の責任、衛兵の戦闘不能、生存者の避難と証言、手配の広がり、取引拒否、討伐隊、世代交代 |
| MiningChecks | 道具、伐採、地質、竪穴、地下 100 階、精錬、坑道の保存 |
| ConstructionChecks | 製法・材料・設置、照明と遮蔽、治癒、防具交換、魔法家具と再利用、保存 |
| TheftChecks | 魔法・技能の切り替え、窃盗の対象・重量制限、装備・金貨・棚、目撃者と衛兵、保存と再開 |
| SkillChecks | XML の技能定義、種族による初期値と経験の差 |
| ItemLevelChecks | Lv 1 ～ 200、同種・同材質の性能差、住民と敵の装備、遺品の移動、リザナギア Lv 50 |
| StatEffectChecks | 装備と突然変異による全能力の正負補正、装備解除、基礎値との分離 |
| ContestChecks | 物理の対抗判定と技能経験、格闘・二刀・射撃・回避 |
| WorkshopChecks | 製法の伝授と魔法知識による解放、補充・支払い・設備・材料の判定、鍛冶の品質と装備解体、全製法、製本と保存 |
| CookingChecks | 世界ごとの毒性、死体の解体、生食、調理、郷土料理の伝授と栄養 |
| NutritionChecks | 食事と栄養、実際の摂取量、採食・贈り物・捕食、食事の予告とキャンセル |
| FamilyChecks | 血統、友好、婚姻、妊娠と成長、死別、王位継承、二年後の実子選択と保存・再開 |
| FieldChecks | 矢の選択と消費、薬の加工、看板、収容と反乱 |
| MarketChecks | 棚の商品、精算、返却、窃盗、補充 |
| GuildChecks | 武器修練の累積、注文と次回入荷、盗品、同行 |
| RoadChecks | 道標、行商と流通、襲撃、遺品の移動、根城の破壊 |
| Verification | キャラ登録、酒場への移動、会話、保存・再開、住民の死亡を契機とする襲撃、死亡、後継者の再開、遺品の保存 |
| WorldChecks | 100 シードで群れの洞窟・廃墟の種類別の生成数と各階の生物、欠損再生の薬・派生呪文、元年と500年経過後の集落数、[山の横穴](MountainSettlements.md)の入口と住人、古代の唯一品の数、廃墟の遺留品・入手経路・所有権、地表の保存タイル数、海峡、川底、橋、座標の上下限、拠点内の到達性、施設と住民、建設年、開拓、戦争、滅亡、領土の整合性 |
| LevelChecks | ダンジョンの深さが通常は 3 ～ 50 階、小型は 2 ～ 3 階であること、最深部の下に通路がないこと、新設分を含む全階の階段、着地先、床の接続を検査。別途、塔を登り、最上階で保存・再開し、吹き抜けと崖を落ちて渓谷から帰還する操作を確認 |
| SocietyChecks | 製法、伝説級の配置、商取引、未鑑定品、唯一品、証言者、雇用・救出・餌付け |
| CreatureChecks | 種族による能力差、部位名と HP の変更、翼の負傷、重複した急所の拒否 |
| MaterialChecks | 材質の断熱・燃焼・腐食・割れの条件、破損後の効果と再装備の制限 |
| TimeChecks | 速度による行動回数、空腹と時刻、過積載、睡眠、個体差 |
| TechnologyChecks | 薬と鎧の世代をまたぐ改良、発明国と普及年、地域限定の商品、旅立ち後の発展 |
| ArtifactChecks、EternalChecks、DailyChecks | 道具101種、古代限定30種、専用・汎用の来歴、壺の変換と取消、灯り・照準・無限使用と保存、日用品20種、ロープの設置・往復・焼失・複数生物の落下と保存再開。`--check-tools --preview` で個別実行 |
| InventoryChecks | 所持枠、材質と重量、収納、耐水性、唯一品の 393 通りの組み合わせ |
| FreshnessChecks、FreshSuccessionChecks | 生ものの鮮度、腐敗と食中毒、腐敗後の消滅、保冷の中断と再開、世代交代後の保管 |
| EquipmentChecks | 装備の競合、ペット、射線と熟練度、付与数、重複耐性、専用効果 |
| ElementChecks | 9 属性、煙と蒸気、通電、出血、個別治療と凍傷、変異 |
| ItemChecks | 原型から製法・在庫・現物への反映、材質名と性能、食料、持ち物と情報一覧から年代記への移動、博物館の登録・再読込・削除 |
| RelicChecks | 古代の武具と道具、製作年と保管場所、開戦・亡国・技術改良・建設の記録と来歴の一致、現物と証言、保存・再開 |
| SimChecks | 階をまたぐ追跡と帰還、別階での睡眠、採食と捕食、毒、固有種、耐性を無視する息、＊勝利＊後の時間進行 |
| WaterChecks | 入水・潜水・浮上・筏の乗降、息切れと溺死、水中での保存と再開 |
| RestChecks | 疲れと強制睡眠、昼夜と寝床、行動速度による差、保存と再開 |
| StrongholdChecks | 群れの記号、全階の階段と配置、年代記、保存と再開 |
| JourneyChecks | 種 1 のドワーフで、キャラ登録から地下 4 階での竜の撃破、報酬、年代記への記載までをキー入力処理で再現 |

世界生成の検証では、廃墟も含めた各拠点の外接矩形の面積合計を、拠点に属する保存タイル数の上限にする。渓谷・出入口など野外の保存は 5,000 マス未満、地表全体は 200,000 マス未満であることも検査する。この検査は生成直後が対象で、冒険中の建設面積を制限しない。

冒険の検証では初回、旅立ちから10日経過、同じ集落で依頼を3件報告した状態を用意し、住民との会話で竜の情報が一段階ずつ進むことを確認する。経過時間と依頼件数の境界は TownLifeChecks、実際の報告と継承は ErrandChecks で検証する。治癒の魔法書を買い、初期装備を売ってアンコモン装備に替える。地表では情報から住処を地図で確認し、未訪問の住処へ帰還できず、長距離の自動歩行も始まらないことを検査する。遠征区間は検証用に武器と回避の訓練各300回分、筋力・器用・耐久の経験と装備の強化各5回を反映して入口へ配置し、地下では通常の視界で明らかになった地形から次の一歩を決める。マップや戦闘用の乱数消費順を変更した場合は経路を再検証する。テスト用の座標や操作列は製品の自動移動には使わない。

### Windows x64 版の再作成

配布前に `./Tools/Get-Soundtrack.ps1` で [37 曲の MIDI](Bgm.md) を `Ref/Sound` に揃え、`dotnet run --project src -c Release -- --check-bgm` で検証する。実行ファイルには .NET を同梱する。配布時は `Play` 内の実行ファイル、`CoreData`（`XML`、`Language`、`Sound`）、`Mods`、`credits.txt`、`README.md`、`update.md` をまとめる。再発行時に既存の `Play/Mods/ModList.xml` は上書きしない。

```powershell
dotnet publish src -c Release -p:IncludeChecks=false -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true -p:DebugType=None -o Play
```

## 現在の設計範囲

- 上下階の空間は建造物、渓谷、海、川、[自分で掘る坑道](Mining.md)に作る。街や村の民家や商店は平屋。野外や開拓村の空き地、坑道に[壁や家具](Construction.md)を設置できる。
- [標準 XML](GeographyData.md) では恒久建造物 54 種と[フラシア専用の形](FlasiaStructures.md) 4 種に地勢 30 種を組み合わせる。[横穴](MountainSettlements.md)を含む通常のダンジョン 38 種、砦 5 種、塔 6 種は各 10～20 か所。竜の住処 1 か所、群れの洞窟、滅亡した集落の廃墟は別に数える。501 年以降も歴史に応じて建物を追加する。[種類別の設定と生成例](StructureCounts.md)を参照。
- 生成済みの全生物をターンごとに処理し、野生動物は初めて訪れる地域で追加する。戦争は年単位の領土と外交で扱う。
- [家族](Family.md)、[商店](Markets.md)、[ギルド](Guilds.md)、[街道](Roads.md)、[矢](Arrows.md)、[拘束](Detention.md) の設計書には、それぞれの操作と各実装へのリンクを掲載している。
- [体型](Creatures.md)ごとに内臓、感覚器、翼などの構成を持ち、固有種の前肢や後肢の種類、耐久、技、耐性を抽選する。薬品や装備の来歴は歴史と鑑定で読める。住民に製法を教わり、Shift+F で食材を調理したり、作業台と材料を使って武器・防具・薬・道具・魔法書・巻物を作ったりできる。

