# バイオームと構造物の XML

世界を作るときに [Biomes.xml](../XML/Biomes.xml) の地形候補を使い、500 年の歴史を進めながら [Structures.xml](../XML/Structures.xml) の設計に従って建造物や遺跡を配置する。設計の変更は新しい世界で確かめる。バイオームや設計の番号は定義の順序で変わるため、開発中のデータ変更後に以前のセーブを読み直す運用は想定しない。

## 現存する集落の数

[WorldTerrain.xml](../XML/WorldTerrain.xml) の `Land` に、元年の件数 `minTowns="50" maxTowns="70"` と 500 年後の目標 `minSurvivingTowns="120" maxSurvivingTowns="150"` を指定する。戦争で滅んだ集落や、放棄される開拓地は現存数から除外して補う。詳しくは[500年後の集落と山の横穴](MountainSettlements.md)を参照。

## 湿地を追加する

[Biomes.xml](../XML/Biomes.xml) の `<Biomes>` 内に次の定義を追加する。`Marsh` は新しい ID。C# の列挙型への追記は不要。

```xml
<Biome id="Marsh" name="湿地" zone="4" weight="30" glyph="%" color="71C398"
       temperature="21" daySwing="3" elevation="2" wet="true"
       plantMin="11" plantMax="39" wildlife="Forest"
       cover="Berry:10 Tree:20 Grass:85" />
```

この例では草原と同じ気候区に湿地のまとまりができる。草原の重みが 100 でほかの候補がなければ、各地域が湿地になる確率は 30 / 130。世界の中央付近は冒険の出発地点として草原を保つ。

| 属性 | 使い方 |
| --- | --- |
| `id`、`name` | 参照用 ID と表示名。ID は一意で大文字と小文字を区別し、数字で始めず、空白や単独の `*` を避ける。標準 10 種の ID は残す。 |
| `zone`、`weight` | 陸地は 0 ～ 8 の各気候区に最低 1 種。重みは 1 ～ 10000。`-1` は `Ocean` 専用。ルートの `patchSize` は分布のまとまりの目安で 32 ～ 5000 タイル。標準は 900。 |
| `glyph`、`color` | 地図の記号 1 文字と 6 桁の RGB 色。記号は空白を除く半角英数字・記号から選ぶ。漢字や複数文字は読み込み時にエラーになる。 |
| `temperature`、`daySwing` | 基準気温は −60 ～ 90 ℃、日内変動幅は 0 ～ 40 ℃で省略時は 5 ℃。午後 2 時に変動幅を加算し、午前 2 時に減算する。季節や標高でも変わる。 |
| `elevation`、`steep` | 標高の基準値は 0 ～ 90。`steep="true"` の地域では起伏が大きく、川に滝ができることがある。 |
| `plantMin`、`plantMax`、`wet` | その土地から生まれる植物の生育温度を決める。下限は −60 ～ 80 ℃、上限は下限より 10 ℃以上高く 90 ℃以下。`wet="true"` で水に種を流す植物が繁殖しやすくなる。 |
| `oasis`、`magma` | `oasis="true"` で泉の候補を配置する。`magma` は −25 ～ 0。地形の起伏が指定値の 1/10 未満の裸地を溶岩にする。0 に近いほど溶岩が増える。省略時はこの変化を起こさない。 |
| `cover` | 地形ごとの**累積百分率**を空白区切りで昇順に書く。上の例は木の実 10%、木 10%、草 65%、残りの 15% は裸地。海岸、川や街道は後から重なる。 |

陸地の `cover` には `Ground`、`Rock`、`Tree`、`Berry`、`Grass`、`Lava`、`Oasis` が使える。岩と溶岩だけでは通行できないため、歩ける土地を残す。気候区 0 ～ 8 の標準配置は雪山・雪原・森林、山岳・草原・ジャングル、火山地帯・溶岩地帯・砂漠の 3 行。世界の種で向きと境界が変わる。

### 動植物と資源

- `wildlife="Forest"` は森林と同じ動物を出す指定。独自に用意するときは [Creatures.xml](../XML/Creatures.xml) に `<Wildlife biome="Marsh" color="71C398">` を追加し、ほかの地域と同じ形式で `Animal` を 10 ～ 15 種書く。独自の `Wildlife` があればそちらを使う。
- 生成される植物には追加した地域も選ばれる。固定の植物を育てたい場合は [Plants.xml](../XML/Plants.xml) の `biomes` に `Marsh` を加える。鉱石や樹種の産地は [Geology.xml](../XML/Geology.xml) の `biomes` で指定できる。

## 湿地に生まれる迷宮を追加する

上の湿地を追加した後、[Structures.xml](../XML/Structures.xml) の `<Structures>` 内に次を追加する。`Generator` は各階の作り方、`Depth` は階数の抽選、`Family` は設計の共通条件、`Form` は個別の基礎形を表す。

```xml
<Generator id="reedGallery">
  <Floor code="Maze; Room -3 1 1 1; Join 4 -3" />
  <Floor code="Cavern" />
</Generator>
<Depth id="reedDepth" bands="3:3-5 1:6-8" />
<Family layout="Maze" kind="Dungeon" generator="reedGallery" depth="reedDepth"
        minLevel="18" maxLevel="32" biomes="Marsh">
  <Form id="reedMaze" name="葦の迷宮" motif="2" />
</Family>
```

この迷宮は湿地だけに出現する。地形が限られる場合は、下の例のように生成数も調整する。階数は 75% で 3 ～ 5 階、25% で 6 ～ 8 階。各範囲内でさらに一様抽選する。奇数階は小部屋と通路を足した迷路、偶数階は洞窟になる。水没や瓦礫など既存の地勢 30 種が組み合わさる。

- `layout` は地表の構造。`Keep` は `kind="Fort"`、`Tower` は `kind="Tower"` に対応する。`Hall`、`Cave`、`Maze`、`Mine`、`Court`、`Palace` には `kind="Dungeon"` を使う。
- `Form` の ID と名前はそれぞれ一意にする。`motif` は 0 ～ 4 の意匠番号で、危険度にも関わる。塔に `wizard="true"` を付けると最上階に魔術師が住む。地下施設に `memorial="true"` を付けると滅びた街を弔う施設の候補に入る。
- `minLevel` と `maxLevel` は 1 ～ 200 の範囲で、住人や敵、各階の宝物のレベルを制限する。`biomes` は陸地の ID を `Forest Marsh` のように空白で区切る。`*` は全陸地を許可する。`Ocean` は指定できない。これらの属性や `generator`、`depth` は `Form` 側で個別に上書きできる。
- `Depth` の `bands` は「重み:最小階数-最大階数」を並べる。地表を除き、地下は最大 50 階、塔は上へ最大 100 階。一般のダンジョンには最低 3 階を推奨する。`1:4-4` で 4 階に固定できる。

### 階を作る命令

`Floor` が複数ある場合は地表から離れる順に繰り返す。`code` はセミコロン区切りで、最初に基本形を一つ書く。使える命令は次の六つ。外部のプログラムや C# を実行する機能は持たない。

| 命令 | 処理 |
| --- | --- |
| `Tower` | 塔の階を作る |
| `Maze` | 通路と小部屋を組み合わせた迷路を掘る |
| `DenseMaze` | 細い通路が多い迷路を掘る |
| `Cavern` | 自然の洞窟を掘る |
| `Join x y` | 指定位置から近くの床まで通路をつなぐ |
| `Room x y rx ry` | 指定位置を既存の床につなぎ、左右 `rx`、上下 `ry` の半径で部屋を掘る |

`Join` と `Room` は基本形の後で使う。中心を (0, 0) とし、右と下が正。`x` は −5 ～ 5、`y` は −4 ～ 4、`rx` は 1 ～ 5、`ry` は 1 ～ 4。外壁を越える部屋は内側に収める。その後でエンジンが階段、踊り場、吹き抜け、地勢による障害を加える。

### 種類ごとの生成数

[Structures.xml](../XML/Structures.xml) のルート要素 `Structures` に `dungeonMin="10" dungeonMax="20"` と指定すると、新しい世界で通常の `Dungeon` の各 `Form` をそれぞれ 10～20 か所作る。たとえば、上の湿地の迷宮だけを 3～5 か所にするには `Form` を次のように書く。

```xml
<Form id="reedMaze" name="葦の迷宮" motif="2" minCount="3" maxCount="5" />
```

`minCount` と `maxCount` は必ず組で指定し、最小値以上の最大値を設定する。最大値はその基本形で使える地勢の数まで。`Landmark` で予約済みの地勢は除く。`pack` 付きの `Form` には指定できない。

標準の砦 `Fort` 5 種と塔 `Tower` 6 種には、それぞれの `Form` に `minCount="10" maxCount="20"` を指定する。通常の `Dungeon` 38 種（[山の横穴](MountainSettlements.md) 6 種を含む）と合わせて、計 49 種に同じ生成範囲が適用される。

`pack` が付いた[群れの洞窟](Strongholds.md)は別枠で、標準では 1 種類につき 20～30 か所。占拠された廃墟も別に 1 種類につき 10～15 か所作る。どちらも [Strongholds.xml](../XML/Strongholds.xml) で設定する。[各種類の生成数と実例](StructureCounts.md)も参照。

`quota`（標準 81）は 500 年間の歴史で扱う公共事業や軍事施設、慰霊施設などの建設枠。建設済みの同じ種類の施設を数えながら、[調査](../src/Content/Structures/Survey.cs)で不足分を補う。このため世界全体の建造物数は `quota` を超える。各 `Form` の調査で通し番号が 4 の倍数のときは、近隣の集落を基準にせず、全土から立地条件に合う候補を探す。

`Form` に `small="true"` を付けると、幅と奥行きが各 7 または 9 マスの小型の建物になる。標準では物見やぐら `watchtower`、小さな遺跡 `relicRuin`、丘の祠 `hillShrine` に使う。階数は別に `depth="small"` で指定し、`<Depth id="small" bands="1:2-3" />` を参照する。地表から塔は上に、遺跡と祠は下に各 2～3 層を作る。

### 地殻変動で生まれるフラシア

`Structures` の `flasiaRolls` と `flasiaChance` で抽選回数と当選率を指定する。`Form` に `flasia="Cave"`、`"Ruin"`、`"Tower"`、`"Fort"` のいずれかを付けると、15日周期の専用候補になる。[XML記述例と型ごとの条件](FlasiaStructures.md)を参照。

### 歴史に残る構造物と廃墟

`Aspect` の `names` には空白区切りの修飾語、`hint` には手がかり、`hazard` には `Rubble`、`Flood`、`Roots`、`Rift`、`Fire` のいずれかを指定する。修飾語は左から順に危険度が上がり、5 段階で頭打ちになる。基礎形と修飾語を合わせた題名の重複は避ける。

歴史上の特定の建物には `Landmark` で設計を予約する。`Tower` は魔術師の塔、`Observatory` は天文台、`Labyrinth` は王家の迷宮、`Refuge` は竜の住処。`aspect` はすべての修飾語を上から順に 0 から数えた番号。四つの指定を一つずつ残し、竜の住処のレベル範囲にはリザナギアの Lv 50 を含める。最初の 3 件は指定先の `Form` の生成数に含む。竜の住処は独立した 1 か所で、同じ設計の竜穴の数には含めない。

例えば湿地の魔術師の塔を地表から 3 層上まで伸ばすには次の `Depth` を追加し、既存の `project="Tower"` を次の `Landmark` に置き換える。地域が狭すぎると建設可能な土地が見つからないことがある。

```xml
<Depth id="marshTower" bands="1:3-3" />
<Landmark project="Tower" form="tower0" aspect="1" depth="marshTower"
          generator="gallery" minLevel="60" maxLevel="65" biomes="Marsh" />
```

包囲戦や災害などで集落が滅びると、`memorial="true"` の施設を近くに建てることがある。開拓村を放棄したときは慰霊施設を建てない。

滅亡した街の廃墟は `Ruin` でレベル範囲、危険度 `difficulty`、壁の残り方 `wallSurvival` を決める。壁一枚ごとに指定値の逆数の確率で残り、標準の 3 なら約 3 分の 1。扉は取り除かれる。`minRemnants` と `maxRemnants` で[遺留品](Markets.md)の点数を指定できる。範囲は 0～32、標準は 1～3。両方を 0 にすると通常商品は残らない。

### 原始人の村

[PrimitiveVillage.xml](../XML/PrimitiveVillage.xml) では、村ごとの抽選率を `chance` に 0～100 の整数で指定する。`0` で無効になり、`100` で対象の村がすべて[原始人の村](World.md#原始人の村)になる。対象はプレイヤーが建設した村を除く `Village`。`glyph` には木製の柵を表す英字か記号を 1 文字指定する。世界地図上の村の記号は `p`。

```xml
<PrimitiveVillage chance="5" glyph="|" />
```

## 確認方法

リポジトリ直下で `dotnet run --project src -c Release -- --validate-data` を実行すると XML の参照と命令を検査できる。標準設定の一括検証は `dotnet run --project src -c Release -- --check --preview`。[DefinitionChecks.cs](../Test/DefinitionChecks.cs) はメモリ上で湿地と専用の塔を追加し、自然地形、気温、動植物、階段、魔術師、宝物の生成と不正な命令の拒否を確認する。
