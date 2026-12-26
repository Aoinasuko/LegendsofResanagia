# 生物と部位の XML 定義

開発中は [Creatures.xml](../XML/Creatures.xml) と [Bodies.xml](../XML/Bodies.xml) を編集し、ビルドして起動する。配布版では実行ファイルの下の `CoreData/XML` フォルダのファイルを編集し、ゲームを再起動する。いずれも UTF-8 で保存する。

設定は個体を作るときに読み取る。すでに存在する個体の種族、能力、負傷、体型はセーブに記録される。編集した設定で全種を生成し直すには新しい世界を作る。

生物ごとの `wits` は[賢さと道具の使い方](Tactics.md)、`vitality` は[全体HPと気絶の有無](Vitality.md)を指定する。例えばスライムは `wits="無し" vitality="false"` で、リザナギアは `wits="高い" vitality="false"`。幻獣・悪魔・巨人の全体HPの抽選率は `Mutation` に設定する。

## グラスウルフの体を変更する例

`Creatures.xml` の `Wildlife biome="Grass"` にグラスウルフがいる。

```xml
<Animal wits="無し" name="グラスウルフ" lineage="オオカミ" spawnHalf="イヌ:0.1"
        cycle="Nocturnal" glyph="d" body="quadruped"
        hp="9" attack="5" defense="1" diet="Carnivore" affinity="精神:1" sex="ランダム"
        passives="Pack" baseLevel="3" statOffsets="-1 0 0 0 0 0"
        proficiencies="格闘:4 回避:2" historySpells="0" historyArts="0">
  <Attack method="bite" part="Head" power="6" weight="54" />
  <Attack method="claw" part="Front" power="5" weight="28" />
  <Attack method="rend" part="Head" power="6" weight="18" />
</Animal>
```

グラスウルフの胴だけを頑丈にするには、`Bodies.xml` の `<Body id="quadruped" optionalWings="true">` から対応する `</Body>` までを丸ごと複製する。複製した体型の `id` を `wolf` に変え、胴の行だけを次のように書き換える。目、内臓、尾などはそのまま残す。

```xml
<Part slot="Core" name="胴" percent="200" />
```

最後に `Creatures.xml` でグラスウルフの `body` を `wolf` に変える。各部位の基礎 HP は `hp × percent ÷ 100` の小数点以下を切り捨て、最低 1 とする。グラスウルフの胴は 13 HP から 18 HP になり、頭と四肢は各 9 HP のまま。ほかの四足獣の HP は変わらない。

## 体型を定義する

[不死の骸](Passives.md)を付けると、頭を失ったときだけ死亡する。スケルトンの弓兵・騎士・歩哨・戦僧には、武装できて内臓を持たない `armedUndead` を使っている。

標準の 33 体型は、感覚器や内臓も含めて構成が異なる。たとえば人間は 25 部位、フェアリーは左右の翼を含む 27 部位を持つ。`Part` ごとに機能を表す `slot`、表示する `name`、基礎 HP の割合 `percent`（1～500）を指定する。同じ体型で `slot` を重複させることはできない。記述順は自由。

まず頭、胴、左右の前肢と後肢を一つずつ定義する。この六つは防具の範囲と通常攻撃の命中箇所を決める基準になる。鳥や竜のように翼が前肢に当たる場合は、左右の腕の代わりに `LeftWing` と `RightWing` を使える。

| 機能枠 | 役割 |
| --- | --- |
| `Head`、`Core` | 通常はどちらかを失うと即死。この 2 部位の最大 HP の合計が全体 HP の基準になる |
| `LeftArm`、`RightArm` | 攻撃の命中率。前脚や触腕などにも使う |
| `LeftLeg`、`RightLeg` | 回避率。後脚、尾、鰭、根などに使う |

次に、その種族が持つ部位を追加する。各部位が独立した HP を持ち、HP が 0 になると欠損する。定義のない器官は、その器官を失った場合の悪影響を受けない。

| 追加する `slot` の例 | 欠損したとき |
| --- | --- |
| `Neck` | 首。外層に置く。通常は欠損で即死し、全体 HP への損失は部位の実損の 2 倍 |
| `Brain` | 通常は欠損で即死 |
| `LeftEye`、`RightEye`、`LeftSensor`、`RightSensor` | 視界が狭まる。視覚を担う部位をすべて失うと周囲 1 マスだけが見える |
| `Heart`、`Liver`、`Pump`、`Filter` | 一つでも失うと[臓器不全](Vitality.md)が始まる |
| `LeftLung`、`RightLung`、`LeftKidney`、`RightKidney` | 肺は速度、腎臓は毒耐性に影響。肺か腎臓のどちらかが一つも残らないと臓器不全になる |
| `LeftHand`、`RightHand`、`LeftFoot`、`RightFoot` | 命中や回避に影響。腕や脚を失うと、その先の手や足も失う |
| `LeftWing`、`RightWing` | 片翼を失うと飛べなくなる。飛行中に必要な翼は左右一組で指定する |

腕と翼を別々に持つ種族は、両腕と両翼をそれぞれ定義する。同じ体型を飛行種と地上種で共有する場合は `Body` に `optionalWings="true"` を付ける。`Creatures.xml` の `flies="true"` の個体だけに左右の翼が加わる。省略時は定義した翼を全個体が持つ。

### 外層と内層を指定する

次は人間の体型からの抜粋。頭、首、左目は外層にあり、脳は頭の内側にある。

```xml
<Part slot="Head" name="頭" percent="100" />
<Part slot="Neck" name="首" percent="72" />
<Part slot="LeftEye" name="左目" percent="24" />
<Part slot="Brain" name="脳" percent="58" inside="Head" chance="12" />
```

- 外層の部位には `inside` と `chance` を付けない。頭、胴、左右の前肢と後肢の基本 6 部位は必ず外層に置く。
- 内層には同じ体型にある外層の `slot` と、1〜100 の整数の確率を両方指定する。内層を別の内層の親にはできない。飛行種にだけ追加する翼も親にはできない。
- この例では頭に攻撃を受けると 12% の確率で脳に損傷が届く。左目を攻撃されても脳に損傷は伝わらない。`percent` は部位の最大 HP の計算に使い、内傷の量は[外傷の 50%](Anatomy.md)で共通。

全部位の ID は [BodySlot](../src/Content/Creatures/CreatureDefinitions.cs)、欠損の影響・対処は[身体の仕組み](Anatomy.md)、画面での確認方法は[負傷と欠損の見方](AnatomyUI.md)を参照。

## 生物の種類と出現条件

| 要素 | 初期数 | 使用する場面 |
| --- | ---: | --- |
| `People` | 6 | 住民、仲間の候補。旅人が選べる種族と順序は [Races.xml](../XML/Races.xml) の `playable` と記載順で決まる |
| `Job` | 5 | 住民、商人、衛兵、酒場の仲間、捕虜の攻防と表示色 |
| `Wildlife` 内の `Animal` | 120 | 10 のバイオームに各 12 種。地表の初期配置と未訪問地域の生成 |
| `Monster` | 310 | ダンジョンなどの[通常敵](Bestiary.md)。`tier` で出現する危険度 1～5 を指定する |
| `Unique` | 3 | `Demon`、`Giant`、`Beast`。悪魔と巨人は洞窟の最深部、[幻獣](BeastSpecies.md)は各生息域とフラシアに現れる |
| `Boss` | 1 | リザナギア。生物名はドラゴン、種族は不死竜、`title` は個体名 |

### 共通項目

- [生物目録](Bestiary.md)で記号、速度、六大能力、生得能力を確認できる。`passives` に [Passives.xml](../XML/Passives.xml) の能力 ID を空白区切りで指定できる。`coldBlooded="true"` の冷血種は通常時、赤外線では看破できない。
- `sex` は「ランダム」「男性」「女性」「不明」から選ぶ。固定指定は、新しく生成される住民や子にも適用される。
- `lineage` は [Races.xml](../XML/Races.xml) の種族名。`statOffsets` は種族の筋力・耐久・器用・知力・魔力・魅力に足す差分。グラスウルフの筋力はオオカミの 11 から 1 を引いて 10 になる。住民はさらに `Job` の `stats` を 10 基準の職業補正として加える。
- `spawnHalf` は生成時のハーフ候補と確率（%）。上の例では 0.1% でイヌとのハーフになる。交配時の確率は `halfChance`、ハーフを禁止する場合は `pureOnly="true"`。詳しくは[種族一覧と血統の設定](RaceCatalog.md)を参照。
- `baseLevel`、`proficiencies`、`historySpells`、`historyArts` と、子要素 `Attack`、`Ability` は [基礎レベル・技能・攻撃の設定](CreatureRoster.md) を参照。

- `name` は生物名、`body` は体型 ID、`glyph` は画面上の半角英数記号 1 文字。悪魔の `&` は XML 内で `&amp;` と書く。表示色は `75E5FF` のように赤・緑・青の順で 6 桁の 16 進数にする。
- `hp` は部位 HP の基準値。`attack` と `defense` は装備を除いた攻撃力と防御力。`mp` は能力補正前の MP で、省略時は 20。
- `minTemp` と `maxTemp` は適温の下限と上限。省略時は −100℃ と 150℃。`maxTemp` が 100 以上の生物は外気温による負傷を受けない。[溶岩](Lava.md)による火傷には火炎耐性が働く。
- `flies="true"` の生物は飛行中に水面を渡れ、段差や吹き抜けで落下ダメージを受けない。翼で飛ぶ種族は両翼が必要。翼の部位がない精霊などは翼の欠損による制限を受けない。
- `affinity` は生まれつきの属性耐性。例として骸骨の `affinity="毒:20 神聖:-12"` は毒を無効化し、神聖の被害を 60% 増やす。同じ属性の重複は不可。通常敵とボスの `resist` は指定した属性に +13 段階を与える。「氷雪」は氷結を指す。
- 通常敵とボスの `skill` は [Elements.xml](../XML/Elements.xml) にある `Attack` の名前、[共通の効能](SharedEffects.md)を表す `効能・ID`、[EnemySkills.xml](../XML/EnemySkills.xml) に定義した「生滅のブレス」などの技、または「吸血」「治癒の歌」「地響き」のいずれかを指定する。

### 種名、固有名、歴史に残るボス

通常の野生動物とモンスターには種名を表示する。同じ名前でも体力や知識、討伐判定は個体ごとに管理する。人間の住民や盗賊などには引き続き個人名がある。仲間にしたペットには [Shift＋I → 方向](Interaction.md) で名前を付けられる。

[Creatures.xml](../XML/Creatures.xml) では、次の属性を指定できる。

| 対象 | 属性 | 使い方 |
|---|---|---|
| `Animal`・`Monster`・`Unique` | `title` | 通常個体の固定名。省略すると種名のまま |
| `Unique` | `named="true"` | 個体ごとに名を生成する。標準では悪魔、巨人、幻獣が対象。`title` との同時指定は不可 |
| `Animal`・`Monster` | `boss="true"` | その種の通常個体に加えて、歴史に固有のボスが 1 体生まれる。省略時は無効 |
| `Animal`・`Monster` | `bossName` | ボスだけに使う固定名。省略すると世界ごとに命名する |

例えばダイアウルフの定義に `boss="true" bossName="月喰らい"` を指定すると、野生のダイアウルフとは別に、月喰らいが現れる。標準では動物 2 種、モンスター 7 種にボスがいる。ダイアウルフとゴブリンの王には固定名がある。

世界の歴史が進む間に、すでに建った砦・塔・ダンジョンから棲みかを選ぶ。年代記には名前と出現年、棲みかが残り、人々の噂にもなる。原則として最奥の階に現れる。リザナギアの住処、群れが占拠した構造物、魔術師が暮らす塔は候補から外す。

歴史に残るボス、[群れの長](Strongholds.md)、悪魔、巨人、幻獣、リザナギアは、ダイアウルフ『月喰らい』のように種名の後に固有名を添える。各部位の最大 HP は耐久などの補正後に 1.5 倍して端数を切り上げる。全体 HP を持つ生物は補正後の頭と胴の最大 HP を足して全体 HP を求める。

歴史に残るボスは通常の攻撃・防御に約 50% を加え、[生成レベル](ItemLevels.md)を 8 上げてから棲みかのレベル区間に収める。[討伐依頼](Errands.md) は名指しされた 1 体が対象。討伐後は[死体や遺骸](Butchery.md#ボスの死体と遺骸)を売却できる。討伐依頼のボスを倒しても、リザナギアから不老不死の血を得るという目的は変わらない。

### 旅人と住民

`People` の `gift` がキャラクター作成画面の説明、`longEars` が長耳の表示、`goldBonus` が旅人の初期資金への加算。能力を編集したら説明も合わせる。プレイヤーはどの種族でも `@` で、住民は種族の `glyph` を使う。

住民は `weight` の比率で種族を抽選し、年齢は [Races.xml](../XML/Races.xml) の `minAge` ～ `maxAge` 歳になる。体型、基礎 MP、食性、飛行、適温は種族に従う。[六大能力](Progression.md) を基に、部位 HP と MP の上限や攻防を補正する。攻撃力は職業の `attack` ～ `maxAttack`、防御力は `defense`。色は `colors` に半角スペースで並べた候補から選ぶ。寿命・性別・血統と世代交代は [種族と家族](Family.md) を参照。

### 野生動物と固有個体

- 野生動物は生息域の `color` を使う。`diet` が `Herbivore` なら草食、`Carnivore` なら肉食。`territorial` で縄張りを守る。海に配置される生物は水中で呼吸できる。
- 固有個体は `hp` ～ `maxHp` を抽選してから体型を適用する。さらに `Mutation` の `minPercent` ～ `maxPercent` の割合を部位ごとに抽選して掛ける。体型の前肢と後肢の表示名は `Bodies.xml` の `Front` と `Rear` から左右一組ずつ抽選する。
- `Front` の `attack` は攻撃力の抽選値に加算し、`Rear` の `defense` は防御力に加算する。`wings="true"` の前肢は左右とも 1 HP 以上あるときに飛行できる。
- `Mutation` の `forms` と `hides` から外見を、`wards` から耐性（+4 ～ +14 段階）を選び、別の属性から弱点（−2 ～ −10 段階）も選ぶ。`skills` から `minSkills` ～ `maxSkills` 個の技を重複なしで抽選する。候補は半角スペース区切り。幻獣は[種族ごとに生態](BeastSpecies.md)、食性、縄張り意識を抽選する。
- [活動リズムと疲れ](Rest.md)は `cycle` に `Diurnal`（昼行性）、`Nocturnal`（夜行性）、`Tireless`（疲れない）のいずれかを指定する。省略時は幻獣は種族ごと、巨人は個体ごとに3種類から等確率で抽選し、悪魔は `Tireless` 固定。ほかの生物で省略すると `Diurnal` になる。

[戦闘・生存と生態](Simulation.md) に被弾、回復、行動の仕組みをまとめている。生まれた後に変異薬や混沌によって生じる変異は [傷と属性、突然変異](Elements.md) を参照。
