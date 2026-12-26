# フラシアの地形と生成設定

[フラシアの探し方と崩壊の仕組み](Flasias.md)　｜　[攻略依頼](Errands.md#フラシア攻略)

世界の冒険開始時と、以降15日ごとの地殻変動でフラシアが現れる。名前は「フラシア『地名の建物名』」の形式。南側の入口から入り、地上中央の階段をたどる。塔は上へ、それ以外は地下へ進む。最奥にはその場所の守り手が1体いる。

| 型 | 建物名 | 地上の目印 | 階段の先 | 各階の構造 |
|---|---|---|---|---|
| 洞窟 | 裂け目の洞窟 | 岩に囲まれた坑口 | 地下3～9階 | 細長い割れ目、斜めに並ぶ岩室、両側の細道を結ぶ横穴 |
| 遺跡 | 祈りの遺跡 | 壁がところどころ欠けた柱廊 | 地下3～9階 | 礼拝堂、中庭を囲む迷宮、コの字の回廊 |
| 塔 | 螺旋の塔 | 外壁と南門 | 地上から3～10階分上る | 対角線上の広間を交互に配置し、3層ごとに十字の通路 |
| 砦 | 四隅の砦 | 門の左右の通路 | 地下3～9階 | 並行する回廊、四隅の詰所、中央の大広間 |

各階の部屋、階段、吹き抜け、柱、罠、地勢は生成のたびに変わる。各フラシアのレベルは1～200の範囲で抽選する。敵や戦利品に同じレベルを適用し、40レベルごとに基礎となる敵の強さを1段階上げる。通常の洞窟に現れる固有の巨人・悪魔や、囚われの住人は配置しない。

## 生成される場所

1. [Structures.xml](../XML/Structures.xml) の `Structures` で `flasiaRolls` 回抽選する。既定は100回、上限も100回。`flasiaChance` は各抽選の当選確率で、既定は60%。空き地が十分なら平均約60か所になる。
2. 当選するたびに専用の `Form` を等確率で選ぶ。最初の1か所は最初の現存集落の近くを探す。その後は75%で無作為な現存集落の周辺、25%で離島も含む世界全体を候補にする。集落周辺では縦横の距離の大きい方が120～900マスの範囲を探す。
3. 1か所につき20地点まで探す。中心のバイオームが適合し、地上13×11マスの敷地と周囲1マスに海・川・池・溶岩・街道・建造物・地下の掘削跡・生物・落ちている品などがない土地を選ぶ。街、村、廃墟、他の建造物、盗賊の拠点、地表の家具や自作の建物からは敷地の外縁を基準に64マスを超える間隔を確保する。適地がなければその回は出現しない。

これらは地殻変動の専用枠で、通常の歴史生成や建築数の設定とは独立している。`flasiaRolls` または `flasiaChance` を0にすると新たなフラシアは生成されない。

## MODで追加する

[構造物定義](../XML/Structures.xml) の `Family` の下に `Form` を追加し、`flasia` に専用の型を指定する。例は氷雪地帯だけに現れる氷窟。階段の先は既存のフラシア用の深さと生成命令を使う。

```xml
<Family layout="Cave" kind="Dungeon" generator="flasiaFissure"
        depth="flasiaBelow" minLevel="15" maxLevel="65" biomes="Alpine Snow">
  <Form id="glacierGrotto" name="氷鏡の洞窟" motif="2" flasia="Cave" />
</Family>
```

| `Form.flasia` | `Family.kind` | `Family.layout` | 本編の `generator` |
|---|---|---|---|
| `Cave` | `Dungeon` | `Cave` | `flasiaFissure` |
| `Ruin` | `Dungeon` | `Hall`, `Maze`, `Mine`, `Court`, `Palace` | `flasiaOratory` |
| `Tower` | `Tower` | `Tower` | `flasiaSpire` |
| `Fort` | `Fort` | `Keep` | `flasiaRedoubt` |

`flasia` を省略するか `None` にすると従来の建築物になる。フラシアには個別の `minCount`・`maxCount`、群れ、山腹の横穴、小型施設、魔術師の塔、慰霊碑、歴史上の特別な建物を兼ねる設定は使えない。各 `Form` は `generator`、`depth`、`minLevel`、`maxLevel`、`biomes` を個別に指定できる。

外部DLLからは `Site.IsFlasia`、`Site.FlasiaType`、`Site.FlasiaGuardianId`、`Site.EndZ` を参照できる。生成時に決まったレベルは `Site.MinLevel` と `Site.MaxLevel` の両方に入る。個別の攻略記録には毎回異なる `Site.Id` を使う。
