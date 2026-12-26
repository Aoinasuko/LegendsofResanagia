# MOD で広げる街と歴史

[拡張候補一覧](ModExpansionAudit.md) の 01、07、08、25〜29 に対応する。実例は [川開きの祭り](../SampleMods/RiverFair/) にある。DLL は不要。フォルダごと `Mods/RiverFair` にコピーし、タイトルで有効にして新しい世界を作る。導入した状態で `dotnet run --project src -c Release -- --check-mods` を実行すると、支部・情報屋・入荷・会計・依頼・唯一品を検証する。

1. 最初の街でギルド一覧から漁師組合を開く。4 G で釣り糸の結び方を習える。
2. 通常都市では酒場に釣り餌が入荷し、行商人も仕入れを優先する。掲示板には期限 7 日の餌の納品依頼が出る。
3. 酒場の情報屋から祭りの話を買う。年表の 500 年に記された街に奉納剣が置かれる。直接持ち歩くか装備して鑑定すると、24 ターンごとに魔力が回復する。

## 定義の置き方

`Mods/<MOD名>/XML` に以下と同名の XML を置く。Core の同名ファイルに重ねて読み込まれる。新規の行は MOD 固有の `id` で追加し、既存の行は `op="merge"` と既存の `id` で変更する。ルートの属性は指定したものだけを上書きできる。数値の `chance` は 0〜100 の百分率。集落種別 `town` には `Town`、`Village`、`Slum`、`Tribe` がある。`polity` は [政体語彙](../XML/Language/Japanese/Strings/Vocabulary.xml) の `WorldHistory.Polities` の Word ID で、王国は `001`。

日本語は定義に直接書く。英訳は `Language/English/XML/同名.xml` の `<Language><Def id="..." .../></Language>` に置く。対象は Guild の name、Service の name・info・note、Request の goal・brief、Event の story。[英訳例](../SampleMods/RiverFair/Language/English/XML/) も参照。文を翻訳しても判定に使う ID は同じにする。

DLL の `class` には以下の `Resanagia` 名前空間の公開クラスを継承した型の完全名を記述する。インスタンスは定義ごとに共有される。可否や重みを返す処理はメニュー表示や再検査でも呼ばれるので、ここで所持品や状態を変えない。保存する値はゲーム側に置く。例外になったインスタンスは停止する。DLL が変更した値は自動では巻き戻らない。

## 01　店と行商

[ShopStocks.xml](../XML/ShopStocks.xml) の `Stock` は従来の `shops`、`item`、`material`、`count`、`chance` に加えて、`town`、`polity`、`minYear`、`minLevel`（店主）を指定できる。`tech="Potion"`（薬）か `tech="Armor"`（防具）と `stage="2"` を併記すると、その街で第 2 段階以上の製法が普及した場合に限り入荷する。設定した条件すべてを満たした店が対象になる。独自の技術条件は `Stock_Behavior.Quantity` で店主の所属先を参照し、条件外なら 0 を返す。

[Trade.xml](../XML/Trade.xml) では隊数下限 `minCaravans`、隊数上限 `caravans`、一度の訪問での仕入れ候補数 `purchases`、一店舗あたりの候補数 `perShop`、売り込み点数 `sales`、発明品の加点 `discoveryBonus` を調整する。

隊数の指定範囲は `0 ≤ minCaravans ≤ caravans ≤ 100`。標準は 20～30 組で、新しい世界ごとに目標数を抽選する。固定数にしたい場合は両方に同じ値を指定する。`minCaravans` を省略した場合は `caravans` と同じ値になる。減少した隊商は[日付変更時に補充](Roads.md)される。

```xml
<Trade>
  <Demand id="Port.Bait" item="fishingBait" town="Town" shop="Tavern" priority="6"/>
</Trade>
```

`Demand` は `item`、`kind`、`town`、`polity` で絞り込む。該当するすべての `priority` と `Demand_Behavior.Adjust` を順に適用し、同じ店では高得点から仕入れる。納入先は一致する最後の `shop` を優先し、該当店がなければ雑貨屋などへ回す。売買が成立すると品物ごとに `GameMod.OnTrade` が届く。客から見た購入・売却が `Purchase`・`Sale`、行商人が客のときは `CaravanPurchase`・`CaravanSale` になる。

## 07　掲示板と依頼

[Requests.xml](../XML/Requests.xml) の `period` は 1〜120 日、`slots` は 1〜50。標準の `Type` は金額帯、好感度、掲示率、追加報酬の分母 `bonusOneIn`（0 は無し）を変更できる。物資の報酬は商品代に金額帯を足す。鮮魚依頼の個別設定は [Fishing.xml](../XML/Fishing.xml) の Delivery にある。

```xml
<Requests>
  <Request id="Port.Bait" town="Town" role="Merchant" goal="釣り餌" brief="三包み届けてください。"
           item="fishingBait" count="3" days="7" gold="11" goodwill="4" reward="rations"/>
  <Request id="Port.Test" goal="組合の試験" brief="釣りを Lv 3 にして報告してください。"
           skill="fishing" level="3" chance="30" gold="20" goodwill="5"/>
</Requests>
```

各 `Request` は標準枠より先に、定義順で一集落一件まで判定する。住民一人につき同時に一件で、`role`（Resident、Merchant、Guard）と `facility` で依頼人を絞れる。期限は `days` と次の一斉更新の早い方。金額は依頼人の性格で変動する。

- `item` はベース品 ID。容器と不老不死の血は指定できない。鑑定済みの通常品が対象で、未払い品・盗品・唯一品は渡せない。`reward` は材質候補が一つで、武具・魔法杖・血以外の品。
- `skill` は行動技能 ID。`item` と `skill` と DLL 条件を併記した場合はすべて必要。納品物がない場合は `ErrandKind.Assignment` となる。必要な技能や独自条件は依頼文にも書く。
- `Request_Behavior.CanPost` で依頼主を絞り、`Ready` で独自条件を判定する。`Changed` と全体向けの `GameMod.OnErrandChanged` は `Posted`、`Accepted`、`Completed`、`Withdrawn`、`Expired` を通知する。報告と報酬は本体が一度だけ確定する。

```csharp
using Resanagia;

namespace Port;

public sealed class Visit : Request_Behavior
{
    public override bool Ready(Game game, Errand request) =>
        game.Sites.Exists(s => s.Discovered && s.IsTown && s.Id != request.TownId);
}
```

`<Request id="Port.Visit" class="Port.Visit" goal="他の街を知る" brief="別の集落を一つ発見してください。" gold="30" goodwill="7"/>` と組み合わせる。この例では受注前に訪れた集落も数える。

### 運送と調査の追加

[フラシア攻略](../src/Content/Requests/FlasiaRequests.cs)の `Resanagia.Request_Flasia` は地殻変動に連動する。通常の `slots` に加えて各集落 1 件まで、期限は次の地殻変動まで。掲示率は `chance`、報酬額は `gold`、好感度は `goodwill` で設定する。通常の `Request_Expedition` はフラシアを調査先から除く。独自の依頼が `request.Destination(site, z)` でフラシアを指定した場合も、崩壊すると期限切れになる。

標準の [運送と調査](../src/Content/Requests/TravelRequests.cs) も同じ `Request_Behavior` を使う。クラスを再利用すれば XML だけでも追加できる。以下を MOD 側の `XML/Requests.xml` に置く。

```xml
<Requests>
  <Request id="Port.Bandages" class="Resanagia.Request_Courier" goal="包帯の運送"
           brief="次の集落へ包帯を運んでください。" gold="70" goodwill="9">
    <ModSettings items="bandage"/>
  </Request>
  <Request id="Port.Tower" class="Resanagia.Request_Expedition" goal="塔の調査"
           brief="塔の最上階に登ってから戻ってください。" gold="140" goodwill="15">
    <ModSettings kind="Tower"/>
  </Request>
</Requests>
```

運送の `items` は空白区切りの品目候補。単一素材で、金貨・血・容器・杖・武具以外の品を指定する。調査の `kind` は `Dungeon`、`Fort`、`Tower` から選ぶ。運送と調査は独自の達成条件を持つため、これらのクラスには通常の納品用 `item` と `count` を指定しない。

`<Requests period="15" slots="7" distances="500 1000 3000 5000" step="2000">` が標準の設定。探索半径 `distances` は正の整数を小さい順に並べる。最後の半径を超えると `step` ずつ広げる。`ModApi.NearbyRequestTargets(origin, candidates)` は依頼元を除き、最初に候補が見つかった距離帯の地点だけを配列で返す。距離は X・Y の差の大きい方。受取人がいる街など、対象として適切な候補に絞ってから渡す。

### DLL で独自の進行条件を持たせる

[サンプル MOD「巡礼者の便り」](../SampleMods/Pilgrims/Visit.cs) は指定された集落に受注後に入ると報告可能になる。リポジトリのルートで `dotnet build src -c Release` を実行し、続いて `dotnet build SampleMods/Pilgrims -c Release`。出力先の `Mod.xml`、`XML`、`Language`、`Assemblies` を `Mods/Pilgrims/` にコピーし、信頼する DLL だけを有効化する。コードは [RequestRules.cs](../src/Content/Requests/RequestRules.cs) のフックを使う。

| メソッド | 呼び出し時点と役割 |
|---|---|
| `Configure(definition)` | 読み込み時に `ModSettings` を検査する。インスタンスは定義ごとに一つ |
| `Prepare(game, town, client, request, random)` | 掲示前の下書きに目標を設定する。候補がなければ `false` で枠を空ける。乱数は引数のものを使う |
| `Valid(game, request)` | 受取人や目的地が有効か調べる。表示中にも呼ぶため状態は変更しない |
| `Begin(game, request)` | 受注直前の荷渡しなど。`false` で受注を取りやめる。持てるかを先に確認する |
| `Arrived(game, request, site, z)` | 受注後にプレイヤーが移動するたびに呼ぶ。野外は `site == null`。目的地への初到着を `request.Progress` に記録できる |
| `Ready(game, request)` | 条件が揃ったら `true`。一覧の表示中にも呼ぶため報酬はここで渡さない |

`request.Destination(site, z)` は記録と地図案内に使う地点と階層を設定する。`DestinationId`、`X`、`Y`、`TargetZ`、`ReportToId`（報告先の人物 ID、0 なら依頼人）、`CargoId`、`Progress` は依頼ごとに保存される。受注後の進行状況は共有インスタンスのフィールドには置かない。

## 08・29　施設、ギルド、会話、情報屋

[Services.xml](../XML/Services.xml) の `Lot` は既存区画の配置率を小集落 `compact`、スラム `slum`、一般都市 `town` に分けて持つ。`Facility_Behavior.PlacementChance` で補正できる。最初の街には各施設が揃い、宿舎・民家・雑貨屋は全村に置かれる。他の街で区画候補が揃いすぎたときは従来通り一部を間引く。新サービスには既存の施設や下記の支部を利用する。

```xml
<Guilds>
  <Guild id="Port.Anglers" name="漁師組合" service="Custom" chance="60" fee="4"/>
</Guilds>
```

```xml
<Services>
  <Service id="Port.Knot" guild="Port.Anglers" name="結び方を習う" info="釣りの練習をする。" skill="fishing"/>
  <Service id="Port.Night" broker="true" start="19" end="4" fee="2" once="true"
           name="夜釣りの話" info="釣りの助言を手帳に記録する。" note="小さな水たまりに魚はいない。"/>
</Services>
```

- 上は [Guilds.xml](../XML/Guilds.xml)、下は Services.xml。Custom 支部には対応する Service が一つ以上必要。料金は支部の `fee` が初期値。
- `guild` を外すと会話に追加される。`role`、`facility`、情報屋限定の `broker`、必要好感度 `required`、好感度変化 `affinity` は会話専用。会話可能な距離、睡眠、敵対、指名手配も確認する。
- 営業時間は `start` 時から `end` 時の直前まで。夜をまたげる。`once` は主人公ごとに一回。`note` は手帳、`skill` は行動技能の練習、`effect` と `power` は利用者への共通効能。`Service_Behavior.Available` は表示条件、`Execute` が成功した場合だけ本体が代金を徴収して標準効果を実行する。会話なら speaker、支部なら branch だけが渡される。
- 情報屋の金額はルートの `hearsay`、`investigation`、`lesson`、`appraisal`、生物情報はレベルあたり `perLevel` G、情報屋のレベルに `extraLevels` を足したところまで。既に発見した対象を調べられる。`certainty` は高額調査が確実になる率。明確な情報を調査すれば確実になる。購入後の `GameMod.OnInformationBought` は話題と金額を渡す。

## 25・26　年ごとの事件と唯一品

[HistoryEvents.xml](../XML/HistoryEvents.xml) を初期史 1〜500 年、通常の年越し、死亡後の経過年で共用する。年次処理の終わりに事件 ID と年から独立して抽選する。

```xml
<HistoryEvents>
  <Event id="Port.Oath" site="Town" first="500" chance="100" item="sword"
         story="{year}年、{site}の漁師たちが{item}を奉納した。" blessEvery="24" effect="Mana" power="2"/>
  <Event id="Port.Race" site="Village" chance="20" first="380" last="650" interval="8" limit="5"
         story="{nation}の漕ぎ手が{site}の舟競べに集まった。"/>
</HistoryEvents>
```

`site` を省くと現存する集落から選ぶ。Dungeon などの SiteKind、`polity`、`HistoryEvent_Behavior.Eligible` で候補地を制限できる。対象がなければ記録しない。`interval` は再発までの年数、`limit` は世界での上限で標準は 1。事件が起きたら `Occurred` に実際の史実と品物を渡す。初期史の処理中は後から生成される住民・王統が未確定なので `initial` を確認する。

`item` は武器・防具の ID、`wonder` は生成済みの奇跡定義 ID の一方だけを指定する。唯一品付きの事件は一回限りで、配置できる場所がない場合や同じ奇跡が既に作られた場合は発生しない。品物は対象地の最終階に置かれ、年表と由来、住民の噂、通常の博物館登録がつながる。

`blessEvery` の倍数ターンに本人が身に着けた品と直接所持する品を検査する。未鑑定、未払い、停止中、容器の中にある間は発動しない。`CanBless` で条件を足し、`effect` と `power` の適用後に `Bless` を呼ぶ。DLL だけで恩恵を作ることもできる。起きた年、発生数、品物の出自と最終発動ターンは保存される。

時間経過を表す `blessOn="Tick"` が初期値。奇跡の旅鞄は `wonder="Satchel/Mana/Food" blessOn="Store"` のように収納成功時、尽きぬ霊薬は `wonder="Flask/Heal/火炎" blessOn="Drink"` のように服用成功時にも設定できる。この二つでは `blessEvery` が次回までの待ちターン数になる。省略時は 1。元の奇跡の働きに上乗せされる。

## 27　証言と討伐隊

[Justice.xml](../XML/Justice.xml) は `Law id="default"` を必須とし、`town` と `polity` に最後に一致した追加法令を優先する。

```xml
<Justice>
  <Law id="Port.Watch" polity="001" alert="45" initialDelay="8" distancePerTurn="800"
       expedition="5" broadcast="true" dispatch="true" contraband="sword dagger" penalty="4"/>
</Justice>
```

`alert` は衛兵の警戒、伝令の所要ターンは発送元の `initialDelay` に距離を `distancePerTurn` で割って切り上げた値を足す。`Justice_Behavior.Delay` で変更できる。王都側の `dispatch` と `Justice_Behavior.Dispatch` が許可すると討伐隊が出る。`expedition` は人数上限、`broadcast` は国内への布告。派遣しなくても現地での証言と拒否反応は残る。

`contraband` は外部からの買取を禁じるベース品 ID を空白区切りで指定する。判定は `Justice_Behavior.Contraband` で補正できる。一般の店と街にいる行商人は該当品を買い取らず、行商人から店への納入も拒否する。地元での生産・店頭販売と盗賊ギルドは別扱い。鑑定済みなら売却画面に警告を出し、実際に売ろうとした時だけ店主の好感度を `penalty` だけ下げる。未鑑定の場合は買取を拒否するが、好感度は下げない。

`GameMod.OnJustice` が襲撃 Raid、逃走 WitnessFled、証言到着 Testified、伝令到着 Reported、討伐令 Warrant、世代交代時の解除 Pardon、禁制品の売り込み Contraband を通知する。以前の主人公を識別するため、引数の heroId を使う。

## 28　家族と王位

[Races.xml](../XML/Races.xml) の `gestation` は母親の妊娠期間、`infancy` と `youth` は子の出生から各段階が終わるまでの日数。種族別に上書きできる。1 年で 13 歳の規則は共通。

```xml
<Races>
  <Race name="エルフ" op="merge" gestation="60" infancy="18" youth="75"/>
  <Dynasty id="default" op="merge" heirAge="16" heirChance="90" birthOneIn="8"/>
</Races>
```

`Dynasty` は一件で、`maxResidents` と `maxChildren` が住民同士の子作りを判定する人数・子ども数の上限、`birthOneIn` は抽選の分母。`heirAge` と `heirChance`、`Dynasty_Behavior.CanInherit` は存命の王位継承候補に適用し、継承できなければ新王を選ぶ。`Friendship` は集落内で性格を反映した友好度を補正する。相互の友好度が変わると `GameMod.OnBondChanged` に変更前後の値を渡す。婚姻・出生・即位は `GameMod.OnMarriage`、`OnBirth`、`OnAccession` で受け取れる。生成時の過去年は引数の year または current.Accession を参照する。

