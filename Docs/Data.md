# XML でデータを編集する

ゲームは起動時に本体の定義フォルダから **62 個の XML** を読み、[有効な MOD の差分](Modding.md)を順に反映する。名前や説明の既定値は日本語。[別言語の表示名](Localization.md)や[年代記](HistoryStories.md)、[品物の銘](ItemNames.md)の語彙はソースの `XML/Language`、配布版の `CoreData/Language` にある。[BGM の再生条件](Bgm.md)は `Bgm.xml` にある。ファイルは UTF-8 で保存し、変更後はゲームを再起動する。

- **ソースから開発する場合**はリポジトリ直下の [XML](../XML) を編集する。`dotnet run --project src -c Release` はリポジトリ直下の XML と Mods を読む。
- **Windows 版を直接遊ぶ場合**は [Play/CoreData/XML](../Play/CoreData/XML) を編集する。再ビルドは不要。再配布するときは実行ファイルと一緒にフォルダごと渡す。再発行時に上書きされる場合があるため、継続的な編集はソース側で行う。

## オブジェクトの表示記号

地図・階層図・一覧でゲーム内の物を表す記号には漢字を使わない。生物、家具、バイオームの `glyph` は空白を除く半角英数字・記号 1 文字（ASCII の `!` ～ `~`）を指定する。例えば `name="椅子" glyph="h"` のように名前と記号を分ける。`&` を表示したい場合、XML では `&amp;` と書く。日本語の名称や説明はそのまま使える。

起動時に [XmlData.Glyph](../src/Engine/XmlData.cs) が記号を検査する。コードで定義する記号には、矢印や宝石のように画面で識別できる記号も使える。新しい記号を追加するときは [GlyphChecks](../Test/GlyphChecks.cs) と **F1 → 07 記号の読み方** も確認する。

## ファイル一覧

`Items.xml`、`Weapons.xml`、`Armor.xml` に登録する原型は **計 145 種**。内訳は一般の品物と道具の原型 103 種、武器 16 種、防具・装飾品 26 種。調理用の食材や道具、製作資材と作業台、世界ごとに生まれる工房の製法、各地の改良品、唯一品の効能の組み合わせは別に数える。

| 定義ファイル | 初期データ | 変更できる主な項目 |
| --- | --- | --- |
| [Creatures.xml](../XML/Creatures.xml) | 旅人 6 種族、住民 5 職種、[通常敵 310 種](Bestiary.md)、固有種 3 種、リザナギア、野生動物 120 種 | 記号、色、[基礎レベル・技能・部位別攻撃・歴史からの習得](CreatureRoster.md)、能力、耐性、体型、特技、食性、適温、生息域、[全体HPの有無](Vitality.md)、[賢さ](Tactics.md) |
| [Races.xml](../XML/Races.xml) | 人型 6 種族 | [六大能力の初期値](Progression.md)、生成年齢、寿命、遺伝する特徴、婚姻条件。[家族と血統](Family.md) |
| [Biomes.xml](../XML/Biomes.xml) | 海を含む 10 種 | 気候帯、出現比率、標高、気温、植生、地図の色と文字、動物相。[追加例](GeographyData.md) |
| [Strongholds.xml](../XML/Strongholds.xml) | 17 系統の群れと 10 種の拠点 | [洞窟・廃墟](Strongholds.md)の種類別生成数、記号、群れの規模、来歴 |
| [Structures.xml](../XML/Structures.xml) | [山の横穴](MountainSettlements.md)を含む恒久建造物 54 種、[フラシア](FlasiaStructures.md) 4 種、修飾 30 種、滅亡都市の廃墟 | [種類別の生成数](StructureCounts.md)、バイオーム、レベル、階数、[階ごとの命令](GeographyData.md)、歴史上の役割 |
| [PrimitiveVillage.xml](../XML/PrimitiveVillage.xml) | [原始人の村](World.md#原始人の村) | 村が成立したときの抽選率と木製の柵の記号 |
| [Geology.xml](../XML/Geology.xml) | 鉱石 8 種、宝石 10 種、石材 10 種、樹木 10 種 | 生成高度、分布、材質と表示。[採掘・伐採](Mining.md) |
| [Furniture.xml](../XML/Furniture.xml) | 壁、ドア、支柱、橋、床、階段、家具 6 種 | 材質、必要量、追加材料、教師、文字と色、効能。`Floor` と `Stairs` は初期習得。[建築と家具](Construction.md)・[床と階段](Storeys.md)・[橋](Bridges.md) |
| [Actions.xml](../XML/Actions.xml) | 追加用の空の表 | [キー、対象、確認、行動時間、必要技能](ModJourney.md)。検索、使用条件、お気に入り |
| [ToolUses.xml](../XML/ToolUses.xml) | 斧、ショベル、つるはし | 用途、効率、耐久消費。[山守の斧](../SampleMods/RangerTools/XML) |
| [ShopStocks.xml](../XML/ShopStocks.xml) | 33 行 | 店ごとの追加商品、数量、レアリティ、確率、全店の入荷間隔と未鑑定率 |
| [Fishing.xml](../XML/Fishing.xml) | 海、川、池 | [釣り](Fishing.md)の道具、魚種別の重み、成功率、必要水面積、池の生成条件と納品依頼 |
| [CombatVisuals.xml](../XML/CombatVisuals.xml) | 飛翔、光線、範囲 | [攻撃演出](Targeting.md)の色、種類、1 コマの時間 |
| [Skills.xml](../XML/Skills.xml) | 行動 21 種、武器 16 種、術 26 種と派生技能、6 種族の適性 | 技能ごとの初期 Lv、必要経験、獲得倍率、種族差。[技能の定義](Skills.md) |
| [Cooking.xml](../XML/Cooking.xml) | 基本食材の分類、内臓を含む追加食材・道具 7 種、魚と木の実の候補、料理 12 種 | 生食、[解体](Butchery.md)の対象、世界ごとの毒、食材の組み合わせと栄養補正。[料理](Cooking.md) |
| [Plants.xml](../XML/Plants.xml) | 固定 50 種と生成数 200 | 温度、成熟日数、収量、食用時の効能、繁殖方法と競争力。[植物の定義](Flora.md) |
| [Reactions.xml](../XML/Reactions.xml) | 放出経路 9 種と固定種の例外 | 手段ごとの発動条件、植物の飛散率、魔法や薬液の滞在条件。[条件の意味](Alchemy.md) |
| [Alchemy.xml](../XML/Alchemy.xml) | 液体 8 種、研究の間隔 | 採取地、世界ごとに選ぶ性質と濃さ。[薬と呪文の生成](Alchemy.md) |
| [Workshop.xml](../XML/Workshop.xml) | 作業台 5 種、素材 6 系統、薬・道具の製法 19 種、魔法書と巻物の製本 | 店と作業台の対応、在庫、材料の個数、製法を教える職種と対応する術。[鍛冶と製作](Workshop.md) |
| [Guilds.xml](../XML/Guilds.xml) | 3 ギルド、25 種類の術 | 支部の出現率、料金、修練時間、在庫、注文可能な術。[支部の編集](Guilds.md) |
| [Arrows.xml](../XML/Arrows.xml) | 材質 7 種、塗布 9 通り | 矢の束の本数、材質候補、近接武器と矢に塗る薬の威力換算率。[矢と薬の編集](Arrows.md) |
| [Bodies.xml](../XML/Bodies.xml) | 33 体型、固有種の前肢・後肢各 5 種 | 体型別の部位構成、名称と HP 配分、翼の有無、通常敵の武装。[生物の編集例](Creatures.md) |
| [Speeds.xml](../XML/Speeds.xml) | 12 の役割と種族別の指定 370 件 | 個体ごとの基準速度の範囲。[行動と経過時間](Simulation.md) |
| [Personality.xml](../XML/Personality.xml) | 10 軸 | 両端の名称、性格と行動・相性の関係。[性格を増やす](Personality.md) |
| [Wands.xml](../XML/Wands.xml) | 触媒 10 種 | 基本回数、触媒ごとの回数と威力の補正。[魔法杖](Wands.md) |
| [Items.xml](../XML/Items.xml) | 薬 8、魔法書 7、巻物 8、金貨、旅の手帳、魔法杖、矢、看板、檻、道具 56、食料 7、容器 5、交換品 4、松明、竜の血 | 名称、効能、基礎値、価格、材質、重量、容量、耐水性、保冷、鮮度。[所持品と容器](Inventory.md) |
| [Weapons.xml](../XML/Weapons.xml) | 剣・短剣・メイス・杖・弓など 16 種 | 攻撃力、表記、材質、重量、価格、必要な手の数、攻撃方法、射程 |
| [Armor.xml](../XML/Armor.xml) | 盾・兜・鎧・指輪・首輪・獣鎧など 26 種 | 防御力、表記、材質、重量、価格、装備枠。[着脱と部位の対応](Equipment.md) |
| [Materials.xml](../XML/Materials.xml) | 6 系統 × 10 種、その他 8 種、計 68 種 | 攻防補正、重量倍率、断熱、燃焼・腐食・破損・通電・水損の性質。[全材質と損傷条件](Materials.md) |
| [Enchantments.xml](../XML/Enchantments.xml) | 希少度 6 段階、通常効果 51 候補、専用効果 42 候補 | 付与数、抽選の重み、能力補正、局所・全身耐性、種族特効、命中時の追撃。[装備の付与効果](Equipment.md) |
| [Effects.xml](../XML/Effects.xml) | 従来の効能 43 種、地形・移動などの効能 51 種 | ID、名称、属性、有害性、危険度、抽選に入る確率、説明。[抽選率の指定](SharedEffects.md)・[全効能の抽選先と `sources` の設定](EffectFilters.md) |
| [Passives.xml](../XML/Passives.xml) | 先天能力 201 種 | 固定・ランダム付与の可否、付与率、発動する場面・効能・威力・間隔。[先天能力の設定](Passives.md) |
| [ExtraEffects.xml](../XML/ExtraEffects.xml) | 追加の共通効能 64 種 | [欠損再生](Anatomy.md)、[透明・赤外線・テレパシー](Perception.md)、時間、戦闘、道具、栽培など。[効能と使い方](ExtraEffects.md) |
| [BodyEffects.xml](../XML/BodyEffects.xml) | 身体・持ち物の効能 51 種 | 同じ表に読み込む。即死・種族消滅・死の宣告・装備破壊は初期値 30％。[対象と対処](BodyEffects.md) |
| [Elements.xml](../XML/Elements.xml) | 9 属性、標準攻撃と派生技を合わせて 25 種 | 傷名、魔法の指定、接触・吸入の効能、煙・蒸気の広がり方、[属性の追加](ModCombat.md) |
| [Mutations.xml](../XML/Mutations.xml) | 112 種 | 説明、補正先、増減量、部位、属性。[傷と属性、突然変異](Elements.md) |
| [Relics.xml](../XML/Relics.xml) | 7 種類の事業に装備の来歴 14 通り、薬・巻物・鞄の来歴各 1 通り | 歴史上の製作理由、装備の原型、ゲーム開始後の発生率。[来歴の読み方と編集](Relics.md) |
| [UniqueTools.xml](../XML/UniqueTools.xml) | 通常 71、古代限定 30 | [道具の種類、ベース ID、能力の参照先と再使用間隔](UniqueTools.md) |
| [AncientToolOrigins.xml](../XML/AncientToolOrigins.xml) | 30 種 × 10 話 | 古代限定の道具ごとの来歴 |
| [ToolOrigins.xml](../XML/ToolOrigins.xml) | 100 話 | どの道具にも使える来歴と抽選率 |
| [FaithOrigins.xml](../XML/FaithOrigins.xml) | 共通 50 話、神別 20 話 × 4 | [品物や装備に伝わる信仰の逸話](Relics.md#神々にまつわる逸話)と抽選率 |
| [Altars.xml](../XML/Altars.xml) | 1 設定 | [祭壇](Altars.md)の記号とダンジョン・遺跡・廃墟での生成率 |
| [AncientWonders.xml](../XML/AncientWonders.xml) | 4 系列 × 25 話 | 霊薬・巻物・鞄・手帳の来歴と道具の抽選率 |
| [Wonders.xml](../XML/Wonders.xml) | 霊薬 99、巻物 204、鞄 88、手帳 1、計 392 通り | [頁の尽きない手帳](Journals.md)、祝福、攻撃属性、発動条件、生成物、軽くする荷物の種類。[装備以外の唯一品](Inventory.md) |
| [Trade.xml](../XML/Trade.xml) | 店・行商（20～30 組） | [行商人の組数、入荷条件、仕入れ優先度、納入先、取引の通知](ModSociety.md) |
| [Loot.xml](../XML/Loot.xml) | 通常の戦利品（5分類） | [床・箱・敵別の抽選、空振り、階層・危険度・種族、生成後の処理](ModJourney.md) |
| [StartingKits.xml](../XML/StartingKits.xml) | 旅人の支度（1組） | [物語・経歴・種族に応じた所持品、技能、装備と出発地](ModJourney.md) |
| [Traps.xml](../XML/Traps.xml) | 罠15種・隠し扉 | [設置場所、重み、発見・解除難度、作動時の効果、隠し扉](ModCombat.md) |
| [Spawns.xml](../XML/Spawns.xml) | 通常敵（4階ごとに危険度上昇） | [階層・バイオーム・生成時刻の条件、群れ、上限、配置後の処理](ModCombat.md) |
| [Requests.xml](../XML/Requests.xml) | 依頼（15日更新） | [依頼条件と期限、報酬、達成判定、受注・報告・失効通知](ModSociety.md) |
| [Services.xml](../XML/Services.xml) | 施設と話題（追加サービス・情報屋） | [区画の生成率、独自支部、有料サービス、営業時間と利用条件](ModSociety.md) |
| [NpcActions.xml](../XML/NpcActions.xml) | NPCの意思決定（追加用の表） | [戦闘時・通常時の候補、性格、対象選び、優先度と独自行動](ModCombat.md) |
| [EnemySkills.xml](../XML/EnemySkills.xml) | 敵の技（射程と消費・再使用） | [射程、消費、準備、中断、再使用、発動時の処理](ModCombat.md) |
| [CombatRules.xml](../XML/CombatRules.xml) | 攻撃の補正（追加用の表） | [命中や威力、耐性の補正、攻撃結果の通知](ModCombat.md) |
| [FixedFormulas.xml](../XML/FixedFormulas.xml) | 固定処方（追加用の表） | [共通効能から作る薬、複合処方、魔法書と巻物、武器と矢への塗布・命中通知](ModCombat.md) |
| [SpellShapes.xml](../XML/SpellShapes.xml) | 術と薬の形（9種） | [射程、半径、範囲内のマス、処方ごとの発動条件](ModCombat.md) |
| [Anatomy.xml](../XML/Anatomy.xml) | 部位と防護範囲（基本と追加の部位） | [部位の命中配分、致命性、採取、防護範囲、欠損・再生の通知](ModWorld.md) |
| [WorldTerrain.xml](../XML/WorldTerrain.xml) | 島と川（離島12個） | [離島や河川の生成条件、標高・地表の決定](ModWorld.md) |
| [Flow.xml](../XML/Flow.xml) | 流体（水系と溶岩） | [流下、押し流し判定、流入・異なる液体の接触時の処理](ModWorld.md) |
| [HistoryEvents.xml](../XML/HistoryEvents.xml) | 歴史事件（追加用の表） | [対象地、年・頻度・再発制限、史実の記録と発生後の処理](ModSociety.md) |
| [Justice.xml](../XML/Justice.xml) | 法令（既定の法） | [買取禁制品、証言の伝達、討伐隊と布告](ModSociety.md) |
| [Scenarios.xml](../XML/Scenarios.xml) | 物語（リザナギアの伝説） | [物語の選択、＊勝利＊の条件（討伐・発見・技能など）、報酬、年表と結末](ModJourney.md) |
| [Display.xml](../XML/Display.xml) | 表示設定（施設・品種・希少度） | [施設・品種の記号、配色、付近の生物数、右欄・調査欄、設定の保存](ModJourney.md) |
| [Difficulty.xml](../XML/Difficulty.xml) | 難易度（標準） | [所持枠、重量と減速、技能・能力の経験倍率、行動時間](ModJourney.md) |

## 品物に必要な属性

`Items.xml`、`Weapons.xml`、`Armor.xml` の各原型に `id`、`name`、`power`、`price`、`weight` を指定する。

- `id` は 3 ファイル全体で一意にする。品物の原型を識別する文字列で、世界で作られる現物には別に通し番号が付く。`name` は表示名。
- `power` は 1 ～ 9999。品目に応じて攻撃力、防御力、効能の基礎値、収納個数などに使う。`price` は基本価格で 1 ～ 9999 G。血だけは 0 G も指定できる。
- `weight` は 1 ～ 1,000,000 g の基準重量。製作時に材質の `weightPercent`（1 ～ 1000）を掛けて 100 で割り、端数を切り捨てて最低 1 g とする。付与効果の抽選や住民の出現率にも `weight` という属性があり、そちらは抽選の相対的な重みを表す。

| 品目 | 追加の必須属性 | 指定方法 |
| --- | --- | --- |
| 食料・松明・交換品・血・看板・檻 | `material` | 材質 ID を一つ指定する。任意で `appearance` に外見を書ける。 |
| 矢 | `materials` | 矢に使える系統や材質を指定する。[Arrows.xml](../XML/Arrows.xml) が実際の品揃えを決める。 |
| 容器 | `material` | `power` に収納個数を指定する。水損から中身を守る場合は `waterproof="true"` を加える。 |
| 魔法杖 | `materials` | 軸の候補。触媒を Wands.xml から選び、世界で発見済みの呪文を封じる。 |
| 薬・魔法書・巻物 | `material`、`effect` | 効能は下記の対応表から選ぶ。 |
| 武器 | `materials`、`kana`、`hands`、`style` | `hands` は 1 または 2。`style` は `Blade`（刃物）、`Blunt`（打撃）、`Bow`（弓）。弓だけは `hands="2"` と `range`（2 ～ 20）が必要。 |
| 防具・装飾品 | `materials`、`kana`、`slot` | `Shield`、`Head`、`Body`、`Arms`、`Legs`、`Feet`、`Ring`、`Neck`、`Pet` から選ぶ。 |

## 食料を追加する

`Items.xml` の `</Items>` の直前に次の行を入れる。新しい世界の市場と酒場に「竜の実」が基本価格 3 G で並び、食べると満腹度が 20 回復する。生ものの重量倍率は 100% なので 1 個 150 g になる。

```xml
<Food id="fruit" name="竜の実" power="20" price="3" weight="150" material="raw" nutrition="魔力:10 魅力:5" />
```

- `nutrition` で [能力ごとの栄養](Nutrition.md) を指定できる。ここでは魔力 10 点、魅力 5 点。満腹度の空きが少ないと獲得する経験値も減る。
- `rations` は旅立ちの糧食、`meat` は獣肉、`torch` は松明、`immortal` は勝利報酬。これらの ID はゲームから参照する。市場と酒場では料理用の獣肉も入荷する。肉の取れる生物は死体を落とし、Shift＋F から解体できる。松明の `power` は点灯ターン数。
- [鮮度](Inventory.md#食べ物の鮮度と保冷)の進行は `Cooking.xml` の `corpseHours`（死体）、`fleshHours`（肉・魚）、`harvestHours`（野菜・木の実）、`materialHours`（生の調味料や資材）、`decayHours`（腐敗後に消えるまで）をゲーム内の時間単位で指定する。ゲーム内の詳細画面には段階だけを表示する。
- `Items.xml` の `Food` と `Tool` は `freshHours` で個別指定できる。0なら通常の鮮度低下を無効化する。容器の `preserve="true"` で中身の鮮度が止まる。
- 雑貨屋の道具に `butcherKnife`（[と殺用ナイフ](Butchery.md)）、`prosthetic-arm` と `prosthetic-leg`（[義手・義足](Restoration.md)）がある。解体したときに得る内臓の種類は相手の体に残っていた部位で決まる。価格・重量・栄養は `Cooking.xml` の `organ` で指定する。
- 竜の実を鍋で調理できるようにする場合、`Cooking.xml` の `<Cooking>` の内側に `<Food base="fruit" type="木の実" />` を加える。生食に注意が必要な食材には `raw="true"` を指定する。
- 容器の `bag`、`dryBag`、`box`、`chest` も必須。品物の ID を変更するときは、`Wonders.xml`・`Relics.xml`・`Cooking.xml` の `base` や `Workshop.xml` の `item` など、その ID を参照する定義も確認する。
- `Material` は物々交換に使う品物。部族の要求品、市場の在庫、戦利品、薬の副材料に使う。取引時は名前で区別するため、交換品同士で同じ名前は使えない。

## 武器や防具を追加する

`Weapons.xml` の `<Weapons>` に、片手の曲刀と両手の長弓を加える例。

```xml
<Weapon id="sabre" name="曲刀" kana="サーベル" power="2" price="14"
        weight="980" materials="metal dragonScale" hands="1" style="Blade" />
<Weapon id="longbow" name="長弓" kana="ロングボウ" power="3" price="21"
        weight="1400" materials="wood" hands="2" style="Bow" range="14" />
```

新しい武器も個別の技能を持つ。得意・不得意を設定する場合は `Skills.xml` に `<Weapon id="sabre" />` を追加し、対象の `Race` に `<Aptitude skill="Weapon:sabre" start="3" rate="125" />` と書く。初期 Lv 3、経験の獲得量 125% になる。

`Armor.xml` の `<Armors>` に、腕を守る防具を加える例。

```xml
<Armor id="armguards" name="腕当て" kana="アームガード" power="2" price="13"
       weight="720" materials="hide metal" slot="Arms" />
```

`materials` は空白区切りで材質系統と個別 ID を混ぜられる。上記の曲刀では全金属と竜鱗が候補になる。同じ材質を重複して指定しても抽選確率は変わらない。竜鱗を使った場合は「竜鱗の曲刀」「竜鱗製の曲刀」「ドラゴンスケイルサーベル」のいずれかに世界固有の銘が付く。鑑定後は別表記と材質補正も読める。

工房は基本 40 か所。流通対象の魔法書・巻物・薬の中で最も多い分類が 40 件を超えた場合、その件数まで増やす。それぞれ武器・防具・魔法書・巻物・薬の製法を一つずつ残す。武器と防具はそれぞれの候補を一巡するまで同じ原型を引かない。武器・防具のどちらかに工房数を超える原型を登録すると、その世界では一部だけが製法に残る。初期装備の候補に使うため、弓以外の武器と胴防具を残しておく。

### 性能と品質

工房で作られる普及品では、コモンを 0、レジェンダリーを 4 とする段階値を使う。装備の基礎性能は **原型の power ＋ 品質 ＋ 材質補正** で計算し、最低値は 1。現物には [アイテムレベル](ItemLevels.md) に応じた攻防と六大能力の補正が加わる。実際の攻撃には武器の熟練度が加わり、防御には装備枠による補正がかかる。付与効果は別に抽選する。

| 種類 | 品質または効能の上乗せ |
| --- | --- |
| 普及品の武器 | 段階値 × 2 に 0 ～ 1 を加える |
| 普及品の防具 | 段階値に 0 ～ 1 を加える |
| ユニーク装備 | 武器は −3 ～ 13、防具は −3 ～ 8 を独立に抽選 |
| 薬 | 段階値 × 4 に 0 ～ 4 を加える |
| 魔法書・巻物 | 段階値 × 2 に 0 ～ 1 を加える |

### 薬と魔法の効能

| 品目 | 標準の `effect` |
| --- | --- |
| 薬 | 治癒、魔力、解毒、変異、火油、雷油、神経毒 |
| 魔法書・巻物 | 火矢、治癒、灯明、鑑定、守護、魔力充填 |

既存の各効能に対応する品は一つ以上残す。薬の `effect` には共通効能 ID も指定できる。複数の効能を持つ薬や独自の術は [固定処方の例](ModCombat.md) に沿って `FixedFormulas.xml` に登録し、品目の `effect` から参照する。武器と矢への塗布、使用方法、工房での流通も設定できる。工房は流通対象の薬・魔法書・巻物を XML 順で選ぶ。通常品の同じ原型の 2 作目からは、その時代に発見済みの処方や呪文を使うことがある。

[ギルド](Guilds.md) と魔法店は、通常の魔法書・巻物を原型に術を指定した品も扱う。基本の薬を武器や矢に塗ったときは [薬の換算表](Arrows.md) から追加攻撃を決める。

歴史が進むと、治癒・魔力・解毒の薬や胴防具をもとに、その土地の職人が改良品を作る。製法が伝わった街の店に改良品が並ぶ。発明の条件と流通範囲は [各地の技術発展](Technology.md) を参照。

## 生物・速度・効能を連携させる

- `Creatures.xml` の `sex` に `ランダム`、`男性`、`女性`、`不明` のいずれかを指定する。性別を持たない種類もここで `sex="不明"` に固定する。旅人の `ランダム` はキャラクター作成での選択が優先される。
- `passives="Regenerate Reflect"` のように能力 ID を空白で区切る。固定指定は必ず付く。追加抽選に出したくない能力は [Passives.xml](../XML/Passives.xml) で `random="false"` にする。
- `Creatures.xml` の `body` は `Bodies.xml` の体型 ID を参照する。頭、胴、左右の前肢と後肢を基本とし、目や脳、内臓、翼などは体型ごとに指定する。各部位に独立した HP があり、内層には外側の部位を示す `inside` と損傷確率 `chance` を指定する。`slot` で[欠損時の影響](Anatomy.md)と防具の対応が決まる。`armed="true"` を指定した体型の通常敵は自分のレベルに合う武器と胴防具を装備する。
- 薬や魔法に使う「欠損再生」の ID は `Regrow`。[ExtraEffects.xml](../XML/ExtraEffects.xml) の `pool` は抽選候補に載る確率を示し、標準は 30％。通常の治癒や念動義肢では失った部位は戻らない。
- `Speeds.xml` は全役割に `Role` を一つずつ置き、`role`、`min`、`max` を指定する。標準の旅人は速度 100。旅人以外は `Species` の `name` が種族名に一致すると種族別の `min` ～ `max` を優先する。どちらの範囲も 1 ～ 300 の整数で指定する。
- `Elements.xml` の各属性には同名の標準 `Attack` が必要。派生技を追加して敵に使わせるには、`Creatures.xml` の `skill` に技名を指定する。装備の `Resist` や変異の `stat="Resist"` は属性名を使う。[装備の追撃](Equipment.md)の `Burst` には属性名、[武器と矢への塗布](Arrows.md)の `Coat` には攻撃名を使えるほか、どちらにも「効能・ID」で共通効能を指定できる。
- `Creatures.xml` の `Mutation` は固有個体の生成時に使う。生まれた後に変異薬や混沌の影響で獲得する変異は `Mutations.xml` に定義する。

## 検査とセーブ

ソース版ではプロジェクト直下から次を実行する。定義の検査だけを行い、冒険やセーブを開始しない。

```powershell
dotnet run --project src -c Release -- --validate-data
Get-Content -Encoding utf8 artifacts/report.txt
```

配布版には検証コードを含めない。通常起動のエラーはダイアログでも表示される。未知の属性、数値の範囲外、ID の重複、材質・体型・装備の参照ミスなどはファイル名と行番号を手掛かりに直せる。`--check` は標準データでの冒険を含む回帰テストなので、意図的に数値や名称を変更した場合は期待値も見直す。

標準データで検査に成功すると `PASS XML definitions, 94 item bases, 68 materials` と記録される。定義変更後に自動テストと画面の確認をまとめて行う場合は `dotnet run --project src -c Release -- --check --preview` を実行する。

生物の HP・基準速度・レベル・技能経験、生成済みの品のレベル・性能・重量・付与効果、製法、製作年、来歴は世界に保存される。材質の弱点・断熱、武器の持ち方、装備の別表記や発動する効能には起動時の定義を使う。編集結果を生成済みの歴史全体に反映するには新しい世界を作る。開発中に保存形式を変更した場合は [src/Program.cs](../src/Program.cs) の `Store.Version` を更新し、旧セーブは削除せずに残す。
