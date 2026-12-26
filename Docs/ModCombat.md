# 戦闘・出現・魔法を変更する MOD

[拡張候補の調査](ModExpansionAudit.md) の 05・06・11〜16 を扱う。各例は `Mods/<MOD 名>/XML/` に置く。ファイル名はルート要素名に `.xml` を付ける。標準定義は [XML](../XML) にある。既存行の一部変更には `op="merge"`、同じファイルへの新規行の追加には重複しない ID を使う。XML だけの例に DLL は要らない。

## 05　箱の罠と隠し扉

```xml
<Traps doorChance="35" firstFloor="false" doorDifficulty="8">
  <Trap id="moonMark" name="月印" info="開くと魔力が戻る。"
        placement="Box" minZ="-20" maxZ="-2" weight="2"
        search="4" disarm="8" bonus="1" effect="Mana"/>
  <Trap op="merge" id="Stone" weight="0"/>
</Traps>
```

`floorChance`・`boxChance`・`doorChance` は生成候補に対する百分率。`firstFloor` は地下 1 階の床罠・隠し扉を優先して試す。適切な床や間仕切りが必要。`radius` は探知半径、`doorDifficulty` は隠し扉の難度。探索は `s`、解除は `c` の後に方角を選ぶ。

`placement` は `Floor` / `Box` / `Both`。深さと設置場所で絞ってから `weight` で選ぶ。[標準 15 種](Traps.md)のいずれかを除外するときは重みを 0 にする。`search` と `disarm` はそれぞれ発見率・解除率から引く値、`bonus` は威力加算。`kind`（専用の仕掛け）、`attack`（属性攻撃名）、`effect`（共通効能 ID）から一つを指定する。`magic="true"` で属性攻撃・共通効能を魔法扱いにする。`message` は対象名を `{0}` に取れる翻訳キー。追加した `name`・`info` は `Language/English/XML/Traps.xml` でも指定できる。

`kind` は `Cut`（切傷）、`Impact`（打撲）、`Acid`（腐食薬）、`Pit`（落とし穴）、`EquipmentCurse`（装備の呪縛）、`SpellBurst`（術式爆発）。`Pit` は地下の床限定で、階下の足場と通路の接続を確認する。`SpellBurst` は接触で害を及ぼし、滞在を条件とする効能を含まない既存の呪文を設置時に `Trap.Spell` に記録する。適した床や呪文がない場合は、その種類を除いて抽選し直す。

[Trap_Behavior](../src/Content/Traps/TrapDefinitions.cs) を `class` に指定すると `Trigger`、`Disarmed` を受け取れる。DLL 独自の作動だけなら上記の効果指定は省略できる。追加罠の参照には `Trap.Id` を使う。

## 06　通常敵の群れ

```xml
<Spawns>
  <Spawn id="nightSlime" monster="スライム" site="Dungeon" biome="Grass"
         minZ="-18" maxZ="-1" start="20" end="6" minTier="1" maxTier="3"
         weight="80" pack="3" limit="6"/>
</Spawns>
```

`monster` は `Creatures.xml` の通常敵の名前。登場場所は `Dungeon` / `Tower` / `Ruin` / `Fort`、`biome` は建造物の地表のバイオーム ID。`start` 以上 `end` 未満を**階の生成時刻**で判定する。深夜をまたぐ範囲も使える。時間経過による再出現は行わない。危険度は 1〜5 で `floorsPerTier` 階ごとに上がる。

指定した種は標準抽選から外れ、該当する `Spawn` のみから出現する。各行の重みと標準抽選の `defaultWeight` が競合する。候補に当たらない場合は残った標準種を使う。`pack` は 1〜12 体。安全に置ける周囲の空きマスと同種の生存個体数の上限 `limit` を優先する。同じ種の複数の行には同じ上限を指定する。`caveGuardians` は巨人・悪魔の洞窟枠で、リザナギアの専用枠は独立する。

実際に 2 体以上が同時に出現するときは先頭の 1 体が群れの長になる。固有名が付き、施設のレベル区間内で通常の抽選結果に +5 される。部位と全体の最大 HP には [ボス](Creatures.md#種名固有名歴史に残るボス)と同じ補正がかかる。空きマスや `limit` の都合で 1 体しか出現できなければ通常個体になる。

[Spawn_Behavior](../src/Content/Spawns/SpawnRules.cs) の `Weight` に `SpawnContext` が渡る。0 を返すと候補から外れる。`Placed` では配置後の集団を受け取れる。長は `Actor.IsPackLeader` で判別できる。

## 11・12・16　音波属性と、準備してから放つ技

次の例は別々のファイルに置く。属性名を先に登録するため、追加属性を共通効能、先天能力、種族の `affinity`、装備耐性から参照できる。九つの標準属性は残す。各属性に同じ名前の `Attack` を一つ置き、必要なら派生攻撃も追加する。

```xml
<Elements>
  <Element name="音波" wound="振動傷">
    <Attack name="音波"><Touch op="Stun" chance="30" amount="2"/></Attack>
  </Element>
</Elements>
```

```xml
<EnemySkills>
  <Skill id="月の声" range="6" cost="2" cooldownMin="2" cooldownMax="5"
         windup="1" score="60" power="6" attack="音波" magic="true"/>
</EnemySkills>
```

```xml
<Creatures>
  <Monster op="merge" name="スライム" skill="月の声" wits="高い"
           affinity="毒:12 氷結:-6 音波:6"/>
</Creatures>
```

```xml
<NpcActions>
  <Choice id="singFirst" role="Monster" species="スライム" mind="人間並み"
          combat="true" minTargetLevel="1" maxTargetLevel="20" action="Skill" score="50" range="6"/>
</NpcActions>
```

- [吐息](SharedEffects.md#魂消耗と生滅のブレス)は `<Skill id="生滅のブレス" breath="true" effect="SoulBurn" power="7" powerMax="11" range="6" cost="0" cooldownMin="4" cooldownMax="4"/>` のように指定する。射線上の各対象に共通効能を適用する。強度の上限 `powerMax` を省くと `power` 固定。吐息は `self`、`attack`、`class` と併用できない。
- `attack` は属性攻撃、`effect` は共通効能。両方指定すると命中後に追加効能を判定する。`self` は自身が対象、`hurt` は負傷時だけ発動する条件。準備 `windup` は術者の行動機会単位。対象の死亡・別階への移動・遮蔽・沈黙などを再判定し、発動時に MP を消費する。標準技の射程・消費・再使用時間も `Skill` で指定できる。高い賢さでは `score` が大きい技を優先する。
- 扇形のブレスや着弾時に広がる火の玉、複数の固有技と歴史上の術や武技を覚えさせる例は [NPC とモンスターの技](EnemySkills.md) を参照。
- `Choice` は個別の行動機会に評価する。`combat="true"` は交戦相手が決まった時、既定値の `false` は通常行動の前。`mind` は最低の賢さ。`trait="order" traitMin="40"`、`hurt="true"`、`maxHunger="35"` などで絞る。正の最高点の行を採用し、実行できなければ通常判断へ戻る。同点では先の行が優先される。
- `Use` は道具や習得した術の判断、`Wait` は待機、`Custom` は DLL の独自行動。`Melee`・`Shoot`・`Skill` は交戦時専用。`Skill` の場合は使用できる技の中から選ぶ。

[Element_Behavior](../src/Content/Elements/ElementData.cs) の `OnImpact` は軽減後の威力が正で対象が生き残った時に呼ばれる。属性に `class` を付ける際は `id` と `name` の両方を同じ値にする。既存属性を変更する場合は `match="name=火炎"` などで指定する。素材との反応は標準の `Touch` 命令や DLL で組む。

[EnemySkill_Behavior](../src/Content/EnemySkills/EnemySkills.cs) は `CanCast`・`Score`・`Cast`・`Interrupted` に対応する。`class` 指定時は独自技になる。`attack` または `effect` も指定するとその効果の後に `Cast` を呼ぶ。[NpcAction_Behavior](../src/Content/NpcActions/NpcActions.cs) の `Target` で交戦相手を変更できる。本体は生存・視線・距離・所属を確認する。`Custom` は味方も指定可能。`Score` で候補を評価し、`Custom` の `Act` は行動を消費したら `true` を返す。

## 13　命中判定と耐性の補正

```xml
<CombatRules>
  <Rule id="carefulAim" stat="Aim" ranged="true" chance="25" add="5" percent="110" max="150"/>
  <Rule id="softSound" stat="Resistance" element="音波" add="3"/>
</CombatRules>
```

`Aim`・`Attack` は攻撃側、`Dodge`・`Armor`・`Resistance` は防御側を `species`・`passive`・`item` で絞れる。`item` は耐久の残る装備のベース ID。武器の命中判定前に `Aim` と `Dodge`、部位決定後に `Attack` と `Armor`、物理・属性の軽減前に `Resistance` を適用する。条件一致した行を記載順に加算、百分率乗算、DLL 補正、上下限処理の順で重ねる。耐性の最終値は −20〜20。

[Combat_Behavior](../src/Content/CombatRules/CombatExtensions.cs) の `Modify` と `GameMod.OnStrikeResolved` は `StrikeContext` から武器・矢・部位・属性などを参照できる。物理攻撃では `MethodId` で[選ばれた技](AttackMethods.md)が分かる。部位決定前の `Part` は −1。解決通知には成否と命中部位の減少 HP が渡る。反撃による戦闘通知の再帰は抑止される。

## 14・15　単一効能の薬と複合処方の魔法書

```xml
<Items>
  <Potion id="testElixir" name="傷薬" effect="Heal" power="8" price="12" material="water" weight="250"/>
  <Potion id="testMoonVial" name="月の雫" effect="月の雫" power="6" price="14" weight="250" material="water"/>
  <Book id="testMoonBook" name="月の十字の魔法書" effect="月の十字" power="1" price="25" weight="450" material="paper"/>
</Items>
```

傷薬だけなら上の `testElixir` 一行で足りる。`Potion` の `effect` に共通効能 ID を指定すると飲用・武器や矢への塗布・工房での流通に対応する。複数の効能や発動条件を決めたいときは、次のように固定処方を `effect` から参照する。

```xml
<FixedFormulas>
  <Formula id="月の雫" shape="塗布" workshop="true">
    <Dose effect="Mana" power="6" method="薬液" trigger="接触"/>
    <Dose effect="Heal" power="3" chance="40"/>
  </Formula>
  <Formula id="月の十字" spell="true" shape="十字" cost="3" range="6" radius="1" workshop="true">
    <Dose effect="Poison" power="4"/>
  </Formula>
</FixedFormulas>
```

```xml
<SpellShapes>
  <Shape id="十字" form="発射物" minRadius="1" maxRadius="2" minRange="4" maxRange="7"
         area="Cross" minDuration="4" maxDuration="8" delay="3"/>
</SpellShapes>
```

- `spell="true"` は魔法書・巻物用。`offensive` を省くと有害な効能の有無から攻撃か支援か決める。`workshop` の既定値は `false`。工房の製造数は流通対象の品種数が 40 を超えても拡張される。固定処方は登録した媒体だけが魔術店に並ぶ。
- `Dose` の `power` は 1〜35。薬では品物の威力と先頭の `Dose` の差が全効能に加わる。`trigger="滞在"` を使う場合は `duration` を `delay` 以上にする。`delay` は領域に入ってから発動するまでのターン数。滞在中の発動は一度。
- 形態は標準の `form` を土台に定義する。半径は両端を含む一様分布。`radiusOdds="3"` なら 1/3 で最大値、残りで最小値になる。`area` は `Square`、`Cross`、`Diamond`、`Circle`。歴史で生まれる術の候補にも含める場合は `Alchemy.xml` の `spells` または `potions` に ID を加える。既存候補も含めたリストで上書きする。
- `Shape` の `school` に既存呪文名を指定すると、その術の技能成長を参照する。歴史生成では `liquid="water"` で触媒を絞り、`offensive="true"` で攻撃用に限定し、`weight="3"` で抽選の重みを変えられる。すべての液体で支援と攻撃の両方に使える候補を残す。

[Formula_Behavior](../src/Content/FixedFormulas/FixedFormulas.cs) の `Applied` は直接の適用後に呼ばれる。残留領域で起こる効能は共通の `OnEffect` で扱う。

### 武器や矢に薬を塗ったときの通知

- 近接武器への塗布が成功すると `GameMod.OnWeaponCoated(Game game, Actor actor, Item weapon, Item vial)` が呼ばれる。武器には `Coating`（技名または処方名）、`CoatPower`（強度）、`CoatFormula`（複合処方など）、`CoatHits`（残り命中回数）が保存される。武器自体の `Formula` は保持する。
- `OnStrikeResolved` では、`hit` が真で `strike.Arrow` が空のときに `strike.Weapon` を調べる。残り回数の消費と薬の発動は通知の後。空振りでは消費せず、左右の武器は個別に判定する。最後の一撃で効能が適用されると塗布情報が消える。
- 矢の塗布と命中は従来の `OnArrowCoated` と `OnArrowHit` で受け取る。矢では処方は `Formula`、残数は `ArrowCount` を使う。[塗布方法・回数と XML の対応表](Arrows.md)も参照。

[Shape_Behavior](../src/Content/SpellShapes/SpellShapes.cs) は着弾点からの相対座標を受け取る。中心を必ず含め、壁・半径・見通しを本体側で検査する。照準計算・実際の範囲・AI 評価で繰り返し呼ぶため、乱数や状態変更を避ける。次の DLL クラスを `Shape` の `class="Moon.Cross"` に指定すると十字になる。

```csharp
using Resanagia;
namespace Moon;

public sealed class Cross : Shape_Behavior
{
    public override bool Contains(int dx, int dy, int radius) => dx == 0 || dy == 0;
}
```

## 検証

`dotnet run --project src -c Release -- --check-mods` で MOD の統合、参照先、DLL の型、定義の読み込みを確認できる。標準の `--check` では [CombatExtensionChecks](../Test/CombatExtensionChecks.cs) が一時的な定義を使い、追加属性の攻防、技の準備、箱罠、群れの制限、薬、矢、魔法書の範囲を検証する。
