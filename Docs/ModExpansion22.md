# 開発版 22 の MOD 拡張対応表

[開発版 20 の調査](ModExpansionAudit.md)の 32 項目について、[開発版 21 の拡張](ModExtensions.md)に続いて本体から利用できるようにした範囲をまとめた。項目名のリンクは設定例と制約、XML のリンクは本体の既定値を開く。DLL は右欄のクラスを継承し、対応する XML 要素の `class` 属性に完全修飾名を書く。本体の設定だけを変更する場合は DLL は不要。

[導入と XML の差分](Modding.md)　｜　[DLL の作り方](ModHooks.md)　｜　[全 56 ファイル](Data.md)

## 作例を選ぶ

| 作例 | 構成 | ゲームで試せること |
|---|---|---|
| [山守の道具](../Examples/RangerTools) | XML | 鍛冶屋で木材向けの斧を購入し、D で伐採する |
| [川開きの祭り](../Examples/RiverFair) | XML | 漁師組合、会話、納品依頼、行商、祭りに由来する奉納剣が加わる |
| [日だまりのお守り](../Examples/SunCharm) | XML と DLL | 旅立ちの贈り物と独自の行動、NPC が使える品を追加する |
| [潮読みの旅](ModJourney.md) | XML と DLL | 物語を選び、専用の支度で出発する。住民に学び、釣りを Lv 6 にして結末を見る |
| [石の森の祭壇](ModWorld.md) | XML と DLL | 樹霊の祭壇、素材による製薬補正、離島や迷宮の生成などを変更する |

作例は本体と分けて配布する。使うフォルダを `Mods` に入れ、タイトルの **D** で構成を確認する。DLL は内容を信頼できる場合に許可し、**R → Y** で再起動する。開発版 22 の保存先は `world-22.lor`。旧版のファイルはそのまま残る。

## 32 項目と拡張範囲

| 項目と解説 | XML | 変更できること | 主な DLL クラス |
|---|---|---|---|
| [01 店・行商](ModSociety.md) | [ShopStocks](../Core/XML/ShopStocks.xml)、[Trade](../Core/XML/Trade.xml) | 入荷条件、行商の仕入れ優先度、納入先、取引の通知 | `Stock_Behavior`、`Demand_Behavior` |
| [02 戦利品](ModJourney.md) | [Loot](../Core/XML/Loot.xml) | 床・箱・敵別の抽選、空振り、階層・危険度・種族、生成後の処理 | `Loot_Behavior` |
| [03 旅立ち](ModJourney.md) | [StartingKits](../Core/XML/StartingKits.xml) | 物語・経歴・種族に応じた所持品、技能、装備と出発地 | `Kit_Behavior` |
| [04 伐採・採掘](ModJourney.md) | [ToolUses](../Core/XML/ToolUses.xml) | 用途・対象材質・効率・消耗、自動選択の補正と完了処理 | `Tool_Behavior` |
| [05 罠・隠し扉](ModCombat.md) | [Traps](../Core/XML/Traps.xml) | 設置場所、重み、発見・解除難度、作動時の効果、隠し扉 | `Trap_Behavior` |
| [06 敵の出現](ModCombat.md) | [Spawns](../Core/XML/Spawns.xml) | 階層・バイオーム・生成時刻の条件、群れ、上限、配置後の処理 | `Spawn_Behavior` |
| [07 住民の依頼](ModSociety.md) | [Requests](../Core/XML/Requests.xml) | 依頼条件と期限、報酬、達成判定、受注・報告・失効通知 | `Request_Behavior` |
| [08 施設・ギルド](ModSociety.md) | [Services](../Core/XML/Services.xml)、[Guilds](../Core/XML/Guilds.xml) | 区画の生成率、独自支部、有料サービス、営業時間と利用条件 | `Facility_Behavior`、`Service_Behavior` |
| [09 行動検索・キー](ModJourney.md) | [Actions](../Core/XML/Actions.xml) | 検索、周辺行動、対象選択、確認、既定キー、時間と技能経験 | `Action_Behavior` |
| [10 独立した技能](ModJourney.md) | [Skills](../Core/XML/Skills.xml) | 初期値・種族適性、成長曲線、習得条件、成功率補正、昇級時の処理 | `Skill_Behavior` |
| [11 NPC の判断](ModCombat.md) | [NpcActions](../Core/XML/NpcActions.xml) | 戦闘時・通常時の候補、性格、対象選び、優先度と独自行動 | `NpcAction_Behavior` |
| [12 敵の技](ModCombat.md) | [EnemySkills](../Core/XML/EnemySkills.xml) | 射程、消費、準備、中断、再使用、発動時の処理 | `EnemySkill_Behavior` |
| [13 命中・装備・先天能力](ModCombat.md) | [CombatRules](../Core/XML/CombatRules.xml)、[Passives](../Core/XML/Passives.xml) | 命中や威力、耐性の補正、攻撃結果の通知 | `Combat_Behavior`、`Passive_Behavior` |
| [14 固定薬・書物・矢](ModCombat.md) | [Items](../Core/XML/Items.xml)、[FixedFormulas](../Core/XML/FixedFormulas.xml)、[Arrows](../Core/XML/Arrows.xml) | 共通効能から作る薬、複合処方、魔法書と巻物、矢への塗布・命中通知 | `Formula_Behavior` |
| [15 呪文の形と発動条件](ModCombat.md) | [SpellShapes](../Core/XML/SpellShapes.xml)、[FixedFormulas](../Core/XML/FixedFormulas.xml) | 射程、半径、範囲内のマス、処方ごとの発動条件 | `Shape_Behavior` |
| [16 新しい属性](ModCombat.md) | [Elements](../Core/XML/Elements.xml) | 属性の追加、耐性、命中後の処理 | `Element_Behavior` |
| [17 材質・採取資源](ModWorld.md) | [Materials](../Core/XML/Materials.xml)、[Geology](../Core/XML/Geology.xml) | 系統・タグ、産出量と記号、採取・精錬・鍛造後の処理 | `Material_Behavior` |
| [18 製作・調理](ModWorld.md) | [Workshop](../Core/XML/Workshop.xml)、[Cooking](../Core/XML/Cooking.xml) | 製法 ID、代替材料、個数、技能要件、完成後の処理 | `Recipe_Behavior` |
| [19 植物の生態](ModWorld.md) | [Plants](../Core/XML/Plants.xml) | 季節・地面・周囲の地形、生育適性と定着 | `Plant_Behavior` |
| [20 身体・装備枠](ModWorld.md) | [Bodies](../Core/XML/Bodies.xml)、[Anatomy](../Core/XML/Anatomy.xml) | 部位の命中配分、致命性、採取、防護範囲、欠損・再生の通知 | `Body_Behavior` |
| [21 家具・建築](ModWorld.md) | [Furniture](../Core/XML/Furniture.xml) | 支え、照明、発動家具、利用条件、建築・入室・撤去の処理 | `Furniture_Behavior` |
| [22 島・川・バイオーム](ModWorld.md) | [WorldTerrain](../Core/XML/WorldTerrain.xml)、[Biomes](../Core/XML/Biomes.xml) | 離島や河川の生成条件、標高・地表の決定 | `Terrain_Behavior` |
| [23 ダンジョンの生成命令](ModWorld.md) | [Structures](../Core/XML/Structures.xml) | 複合命令、引数の検査、生成階内での連結・部屋作成 | `Carving_Behavior` |
| [24 流体](ModWorld.md) | [Flow](../Core/XML/Flow.xml) | 流下、押し流し判定、流入・異なる液体の接触時の処理 | `Liquid_Behavior` |
| [25 新しい歴史事件](ModSociety.md) | [HistoryEvents](../Core/XML/HistoryEvents.xml) | 対象地、年・頻度・再発制限、史実の記録と発生後の処理 | `HistoryEvent_Behavior` |
| [26 唯一品の誕生・恩恵](ModSociety.md) | [HistoryEvents](../Core/XML/HistoryEvents.xml)、[Wonders](../Core/XML/Wonders.xml) | 事件由来の唯一品と来歴、時間経過・服用・収納時の恩恵 | `HistoryEvent_Behavior` |
| [27 司法・国ごとの反応](ModSociety.md) | [Justice](../Core/XML/Justice.xml) | 買取禁制品、証言の伝達、討伐隊と布告 | `Justice_Behavior` |
| [28 性格・家族・王位](ModSociety.md) | [Races](../Core/XML/Races.xml)、[Personality](../Core/XML/Personality.xml) | 妊娠・成長日数、友好度補正、婚姻・出生・即位、継承候補 | `Dynasty_Behavior` |
| [29 会話・噂・情報屋](ModSociety.md) | [Services](../Core/XML/Services.xml) | 会話の選択肢、好感度や料金、情報の確度、調査できるレベル差 | `Service_Behavior` |
| [30 冒険の目標・結末](ModJourney.md) | [Scenarios](../Core/XML/Scenarios.xml) | 物語の選択、討伐・発見・技能などの達成判定、報酬、年表と結末 | `Scenario_Behavior` |
| [31 記号・配色・画面](ModJourney.md) | [Display](../Core/XML/Display.xml) | 施設・品種の記号、配色、付近の生物数、右欄・調査欄、設定の保存 | `Panel_Behavior` |
| [32 難易度と時間](ModJourney.md) | [Difficulty](../Core/XML/Difficulty.xml) | 所持枠、重量と減速、技能・能力の経験倍率、行動時間 | `Difficulty_Behavior` |

## 本体で管理する範囲

- 戦闘では既存の手順で命中・部位ダメージ・死亡を確定する。追加した技や属性でも同じ処理を使う。敵の出現条件は階の生成時に適用する。
- 建物は既存の区画を使用する。新しい支部や会話サービスをそこに配置できる。歴史事件は初期 500 年、通常の年越し、死亡後の 2 年間に共通の追加処理を呼ぶ。国の興亡を含む初期史の進行そのものは本体が管理する。
- 身体部位と装備枠の ID、料理の材料数（食材 2 点と調味料）、流体の種別（水系と溶岩）は固定。地図の海岸、道路、階段、崩落の連鎖処理も本体が担う。地形の DLL は探索順で結果が変わらないよう、座標と世界の種から同じ結果を返す。
- 画面は所定の表示欄とオン・オフの設定を拡張できる。暦は 1 ターン 5 分、1 年 120 日で固定。時間倍率は行動コストに適用する。

## 検証

```powershell
dotnet run -c Release -- --validate-data
dotnet run -c Release -- --check-mods --language English
dotnet run -c Release -- --check-mods --language Japanese
```

標準設定での総合検証は作例を無効にして `dotnet run -c Release -- --check --preview` を実行する。[冒険](../Checks/JourneyExtensionChecks.cs)、[戦闘](../Checks/CombatExtensionChecks.cs)、[世界](../Checks/WorldExtensionChecks.cs)、[社会](../Checks/SocietyExtensionChecks.cs)の個別検査に加え、100 世界の生成、保存・再開、死後の世代交代、リザナギア討伐が対象。
