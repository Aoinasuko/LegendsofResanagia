# 生活・身体・地形を拡張する MOD

[拡張調査](ModExpansionAudit.md) の 17〜24 に対応する。各例は `Mods/<MOD名>/XML` の同名ファイルに記述する。既存の行は `op="merge"` と ID または `match` で選択し、追加行は `op` を省略する。表示名は日本語、地図記号は色付きの英字か記号 1 文字を使う。

## 作例を試す

[StoneGrove の XML](../SampleMods/StoneGrove/XML) と [DLL のコード](../SampleMods/StoneGrove/Grove.cs) には、下記 8 系統の実装がある。製薬で花を使えば森の秘薬の効力が増し、魔術店で習える樹霊の祭壇を使うと MP が回復する。離島は草地が多く、迷宮の一部には階ごとに左右が入れ替わる小部屋が付く。

リポジトリのルートで次を実行すると、ソース版の MOD フォルダへ組み立てられる。

```powershell
dotnet build src -c Release
dotnet build SampleMods/StoneGrove -c Release -o Mods/StoneGrove
```

[MOD 一覧](Modding.md) から内容を確認して有効化し、DLL を許可して再起動する。ゲーム本体の DLL は MOD に同梱しない。`dotnet run --project src -c Release -- --check-mods` は StoneGrove の有効時に外部 DLL の 8 系統を検証する。Core 単体の境界値や失敗時の挙動は [WorldExtensionChecks](../Test/WorldExtensionChecks.cs) で検証する。

DLL のクラスは `Resanagia` の各基底クラスを継承し、公開された引数なしコンストラクターを持たせる。対象の行に `class="名前空間.クラス名"` と `id` を指定する。インスタンスは定義ごとに 1 つで、`Configure(XElement)` で `ModSettings` を読み取れる。実行中の例外は対象のハンドラーを停止する。外部コードによる世界の変更は自動で取り消せないため、条件判定や候補生成には副作用を持たせない。

## 17　材質と鉱床

[Materials.xml](../XML/Materials.xml) の `tags` は空白区切りで重複不可。`#ferrous` は本体の鉄と鋼に一致する。装備の材質候補、工房の材料、建築の材質系統に使える。`ModApi.MaterialIds` で材質を列挙し、`ModApi.MaterialMatches("iron", "#ferrous")` で ID・系統・タグとの一致を調べられる。材質の基本 7 系統は従来どおり。

```xml
<Materials>
  <Material op="merge" id="iron" tags="ferrous magnetic" collapseDamage="18"/>
</Materials>
```

[Geology.xml](../XML/Geology.xml) の `Ore`、`Gem`、`Rock`、`Tree` では `yield` が道具と技能から求めた個数に掛ける百分率（1〜1000、標準 100）になる。端数切り捨て後は 1〜999 個。表示対象の鉱床には `glyph` も指定できる。

```xml
<Geology>
  <Ore op="merge" match="material=iron" yield="150" glyph="%"/>
</Geology>
```

`Material_Behavior` を材質に指定すると、採取完了時に `OnGathered` が 1 回、精錬時に `OnRefined`、武器・防具の鍛造時に `OnForged` が呼ばれる。プレビューでの呼び出しはない。

## 18　工房と料理

[Workshop.xml](../XML/Workshop.xml) の `Recipe.id` は製法の識別子で、出力品の `item` と分離できる。省略時は品目 ID と同じ。既存製法の変更には例として `match="item=healing"` が使えるが、同じ品を作る別製法の追加後は一意な ID で指定する。

```xml
<Workshop>
  <Recipe id="GroveTonic" item="healing" name="森の秘薬" bench="lab" teachers="Magic"
          spell="治癒" parts="flower|herb:2 water:1" count="2" minLevel="5"/>
</Workshop>
```

- `flower|herb:2` は合計 2 個。各 1 個でもよい。`#ferrous:2` は該当材質の工房素材から選ぶ。同じ素材を複数の候補や必要枠に指定すると読込時にエラーになる。各枠には店で調達できる候補が必要。
- `count` は工房 1〜50、料理 1〜10。`minLevel` は対応技能の必要 Lv 1〜99。両方とも標準値は 1。成功時に訓練は 1 回、成果物は個別 ID で生成する。工房は既存の薬・道具類が対象で、鍛造と製本には専用の経路がある。
- [Cooking.xml](../XML/Cooking.xml) の `Recipe` でも同じ属性を指定できる。例は `<Recipe op="merge" id="broth" count="2" minLevel="3"/>`。料理の組合せは食材 2 点と調味料 1 点。
- `Recipe_Behavior.OnProduced` は材料・所持枠の検査と交換を終えてから、実際に消費した材料と完成品をまとめて受け取る。プレビューや失敗時には呼ばれない。

## 19　植物の生育と定着

[Plants.xml](../XML/Plants.xml) の固定種に次の任意条件を指定する。

```xml
<Plants>
  <Plant op="merge" id="healleaf" seasons="Spring Summer" soil="Grass" host="Tree" lifetime="20" offspring="2"/>
</Plants>
```

`seasons` は Spring、Summer、Autumn、Winter を空白区切りで指定。`soil` は Ground または Grass。`host` は周囲 8 マスのいずれかに必要な Terrain 値。これらと `Plant_Behavior.Suitable` は野生種選択、播種、成長予測、繁殖元・繁殖先で使う。成長予測は播種・水やり時点の周囲を基準にする。`offspring` は繁殖 1 回の定着上限（1〜8）、`lifetime` は拡散株の成熟後の寿命（1〜120 日、標準 12 日）。定着が確定すると `OnRooted` が呼ばれる。既存の繁殖方式、候補地数、区画上限は維持する。

## 20　部位と装備の防護範囲

[Anatomy.xml](../XML/Anatomy.xml) と [Bodies.xml](../XML/Bodies.xml) を組み合わせる。命中部位の基本配分は `head`・`core` の百分率と残りの四肢。`additional` の確率で、健在な追加の外層部位から `weight`（0〜1000）に比例して抽選する。候補がない場合は基本配分を使う。内層への伝播は体型ごとの親部位と確率を使う。

```xml
<Anatomy additional="30">
  <Part op="merge" id="LeftWing" weight="3" region="2"/>
  <Part op="merge" id="Heart" lethal="true" harvest="true"/>
  <Cover op="merge" id="Body" regions="1 2 3"/>
</Anatomy>
```

`region` と `regions` は 0 頭、1 胴、2 左腕、3 右腕、4 左脚、5 右脚。内層の防護は対応する外層で判定し、首飾りの首保護と両手武器の左腕保護は追加で適用する。`harvest` は解体の対象。`lethal` で致命部位を追加できるが、頭・胴・脳・首は外せない。頭部破壊のみで死亡する特殊能力は優先される。

`Body_Behavior.OnChanged` は欠損、再生、義肢装着時に対象の配列位置と `PartChange` を通知する。身体・装備の枠 ID と先頭 6 部位は固定。防護範囲を変更しても義肢の取付先は変わらない。

## 21　建築と家具

[Furniture.xml](../XML/Furniture.xml) の `kind="Shrine"` では `effect` に登録済み共通効能、`power` に 1〜35、`interval` に再使用までのターン数 1〜34560 を指定する。工法を習い、建築メニューから作成できる。

```xml
<Furniture supportRadius="8">
  <Plan id="GroveShrine" name="樹霊の祭壇" kind="Shrine" glyph="*" color="5CF3A6"
        groups="#ferrous" units="2" teachers="Magic" supports="true" light="4"
        effect="Mana" power="6" interval="40"/>
</Furniture>
```

`light` は半径 0〜24。壁灯は既定で前方 5、それ以外は全方位で既定 0。`supports` は荷重を支えるかを示す。柱は既定で有効。壁・扉・壁灯は支持設定を持てず、床・階段・橋は家具用の属性とクラスを持てない。`supportRadius` は 7〜16 で標準 7。材質の `collapseDamage`（1〜200）に重量分 1〜10 を加えて崩落ダメージを求める。

`Furniture_Behavior` は建築確定の `OnBuilt`、到着時の `OnEntered`、発動家具の条件 `CanUse` と完了 `OnUsed`、撤去・破壊の `OnRemoved` を提供する。利用拒否時は再使用待ちを消費しない。

## 22　離島・河川・地表

[WorldTerrain.xml](../XML/WorldTerrain.xml) の `Land id="world"` を変更する。

```xml
<WorldTerrain>
  <Land op="merge" id="world" islands="8" riverPairs="2" outerWidth="15" depth="8"/>
</WorldTerrain>
```

| 属性 | 範囲と意味 |
|---|---|
| islands | 離島 2〜20 個。最初の 2 島には初期の町ができる |
| minRadius / maxRadius | 最小半径 1000〜2400、最大半径は最小以上 5000 以下。本島・外海との間隔で制限される |
| riverPairs / spacing | 中央河川の左右に各 0〜4 本、中心の間隔 6500〜9000 |
| centralWidth / outerWidth | 中央・左右の半幅 4〜30。蛇行に沿って変化する |
| depth / fallPeriod | 最大深度 1〜25、急峻な地帯の滝の間隔 5〜5000 |
| seaSlope | 沖で水深が 1 増すごとの距離 1〜100 |
| minTowns / maxTowns | 元年に置く街・村の総数の下限と上限。8 ≦ minTowns ≦ maxTowns ≦ 120。標準は 50～70。開拓や滅亡で 501 年には変わる |

`Terrain_Behavior.Sample` は座標・シード・バイオーム ID・島番号から標高 0〜100 と地表を返す。地表は Ground、Grass、Tree、Berry、Rock、Lava、Oasis。海岸・池・オアシス・河川・道路を本体が後から適用する。縮図・探索・再開で評価順が変わるため、同じ入力には常に同じ結果を返し、時刻や乱数の状態に依存させない。

## 23　ダンジョンの命令

建造物の数や階数の指定は[地形と建造物の XML](GeographyData.md)、初期配置の例は[建造物ごとの生成数](StructureCounts.md)を参照。

[Structures.xml](../XML/Structures.xml) の `Command` は繰り返し使える部品。`code` には Join と Room だけを並べる。再帰参照はできない。各階は Tower、Maze、DenseMaze、Cavern のいずれかから開始し、展開後は 64 命令まで。

```xml
<Structures>
  <Command id="Twin" code="Join 0 2; Room -3 2 1 1; Room 3 2 1 1"/>
  <Generator op="replace" id="gallery">
    <Floor code="Maze; Twin"/>
    <Floor code="Cavern; GalleryWing"/>
  </Generator>
</Structures>
```

`code` の代わりに `class` を指定した命令は、整数の引数を 0〜8 個（各 −1000〜1000）受け取る。`Carving_Behavior.Validate` は読込時、`Generate` は各階の生成時に呼ばれる。`FloorBrush.Join(x,y)` と `Room(x,y,rx,ry)` で当該階の中央から x=−5〜5、y=−4〜4 を指定する。部屋の半径は横 1〜5、縦 1〜4 で外周は切り詰める。1 回の呼び出しにつき 64 編集まで。例外時にはその命令の編集を破棄し、階段の接続・吹き抜け・柱の処理を本体が続ける。

## 24　流体

[Flow.xml](../XML/Flow.xml) で地形の水系と溶岩を設定する。海・池・滝も Water に含む。薬液の残留時間・効能は別の仕組みを使う。

```xml
<Flow>
  <Liquid op="merge" id="Water" interval="2" sweep="65" temperature="-3"
          contact="Antidote" power="1" mix="Ward" mixPower="2"/>
</Flow>
```

`interval` は流下を処理する世界ターンの周期 1〜120。`sweep` は押し流しの確率 0〜100％。`temperature` は気温への加算 −100〜100。流入先の生物に `contact`、異なる液体が上下でなく隣接するたびに接する両マスの生物に `mix` を適用する。`power` と `mixPower` はそれぞれ対応する効能と対で 1〜100 を指定する。安定した水面で反応を繰り返すことはない。

`Liquid_Behavior.CanCarry` は押し流しを拒否できる。`OnAdvanced` は流入後、`OnMixed` は新たに接した上下を除く 4 方向の異種液体ごとに 1 回。流入方向・橋・更新対象・流れの持ち主の管理は本体が行う。
