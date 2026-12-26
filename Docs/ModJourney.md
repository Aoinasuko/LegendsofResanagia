# 物語、旅支度、戦利品、行動を追加する

[開発版 22 の対応表](ModExpansion22.md)　｜　[差分 XML と導入方法](Modding.md)　｜　[DLL の作成](ModHooks.md)

## 「潮読みの旅」を試す

[作例の XML](../SampleMods/Tidewatch/XML) と [C#](../SampleMods/Tidewatch/Tidewatch.cs) は一つの物語を追加する。本体の釣りはこの MOD がなくても **Shift+G** で遊べる。

1. 配布の作例から `Tidewatch` を `Mods` に入れ、タイトルで **D** を押す。DLL を許可し **R → Y** で再起動する。
2. 新しい世界を選び、登録画面の「物語」で左右を押して「潮読みの旅」を選ぶ。**Shift+Enter** で出発すると釣り竿、餌 20 個、糧食 4 個、武具、24 G と種族の初期資金を持っている。
3. 起きている住民の近くで **Shift+V**、または **Tab** から「水辺の話を聞く」を選ぶ。相手を選んで承諾すると 2 行動分の時間が進み「潮読み」が育つ。ログに確認が出たら **y** で承諾、**n** か **Esc** で取り消す。
4. [釣り](Fishing.md)を Lv 6 まで鍛えれば＊勝利＊。一人前の漁師として認められ、師匠の鞄を得る。**A** または **Enter** で冒険を続けられる。右下の進捗は **Esc → オプション → MOD** で切り替えられる。

![登録画面で物語を選ぶ](Images/Journey.png)
![右下に釣りと潮読みのレベルを表示](Images/JourneyField.png)
![進捗の表示を切り替える](Images/JourneyOptions.png)
![物語ごとの結末](Images/JourneyEnding.png)

## 30　物語と＊勝利＊の条件

[Scenarios.xml](../XML/Scenarios.xml) に `Scenario` を追加する。ルートの `default` が先頭の物語。候補が 1 つのときと世代交代時は選択欄を出さない。選択中の物語、討伐数、＊勝利＊の有無を世界に保存する。途中で物語を外すと再開できない。

```xml
<Scenarios>
  <Scenario id="Tidewatch" name="潮読みの旅" glyph="~" goal="Skill" target="fishing" count="6" reward="bag"
    background="Tide.Born" welcome="Tide.Welcome" title="Tide.Title" speech="Tide.Speech"
    ending="Tide.End" log="Tide.Reward" history="Tide.History" event="Tide.Event" class="Tidewatch.Trial"/>
</Scenarios>
```

`name` は日本語の既定名、`glyph` は物語の記号 1 文字。本文には [翻訳キー](../SampleMods/Tidewatch/Language/Japanese/Keys) を指定する。`background` は編集前の経歴、`welcome` は任意の導入文、`log` は＊勝利＊の際のログ、`history`、`event` は年表の本文と事件名。`{0}` は `welcome` では出発地、`history` では主人公の名前。

新しい旅人の開始時には、どの物語でも「あなたは〈世界名〉の〈街名〉にたどり着いた。」と表示する。世界名は生成された世界、街名は初期装備の設定から決まった出発地を使う。`welcome` があればその後に表示する。

結末の画面では王冠の文字絵の下に「＊勝利＊」が現れ、その下に物語ごとの見出し（`title`）、台詞（`speech`）、結びの文（`ending`）が続く。最後に冒険を続けるか、セーブしてタイトルに戻るかを選べる。

| goal | ＊勝利＊の条件 |
|---|---|
| Boss | リザナギアの死亡。標準報酬は `immortal` |
| Hunt | 主人公か仲間が `target` の種族を `count` 体討伐 |
| Item | 主人公の直接所持品に `target` の品目が `count` 個以上。未精算品を除く |
| Towns / Gold | 発見済みの現存する集落数、または所持金が `count` 以上 |
| Skill | `target` の行動技能が `count` Lv 以上 |
| Custom | DLL の `Scenario_Behavior.Achieved` で判定。class 必須 |

死亡処理と行動成立後に判定。DLL はどの目標でも判定結果を補正できる。＊勝利＊の際に `reward` が指定されていれば 1 点支給し、入りきらなければ足元に置く。`OnCompleted` と `GameMod.OnScenarioCompleted` を一度だけ呼ぶ。

## 03　旅支度

[StartingKits.xml](../XML/StartingKits.xml) の `Kit` は `scenario`、`species`、経歴の部分一致 `background`、`Kit_Behavior.Eligible` で絞る。`priority` が高い順に調べ、同点なら定義順。合わなければ条件なしの `default` を使用する。`home` で Village などを優先し、敵のいない開始地候補から `HomeScore` で選べる。

- `gold` は種族ボーナス加算前の所持金。`Skill id="tideWatch" points="2"` は初期経験点を指定する。
- `Equip slot="MainHand"` と `Equip slot="Body"` は装備可能な初期品を抽選する。品目を固定するには `item` を指定する。手の競合などで装備できなければ所持品に回す。
- `Supply` は `item` か工房の `kind` を指定し、後者は `effect` で限定できる。`count` は 1～99。入りきらない品は足元に置く。
- 支給後に `OnGranted`、開始時に `GameMod.OnJourneyStarted` を呼ぶ。子を引き継ぐ場合は再支給せず、後者に `kitId=null` と `inherited=true` を渡す。

## 02　戦利品

[Loot.xml](../XML/Loot.xml) の例。床・宝箱・死亡時の追加品から抽選する。敵の所持品や歴史上の唯一品には別の規則がある。

```xml
<Loot>
  <Drop id="Camp.Bait" source="Floor" item="fishingBait" weight="2" count="3" maxDepth="3"/>
  <Drop id="Camp.Blade" source="Chest" kind="Weapon" weight="1" minDanger="4" rarity="Rare"/>
  <Drop id="Camp.Empty" source="Enemy" weight="2" none="true"/>
</Loot>
```

- `source` は Floor、Chest、Enemy、全対象の Both（既定）。`minDepth/maxDepth` は地表からの階数の絶対値、`minDanger/maxDanger` は危険度。`site` は SiteKind、`role` と `species` は敵の役割と種族。
- `item`、`kind`（Weapon / Armor / Potion / Book / Scroll）、`none="true"` のいずれか一つ。`count` は 1～32。`rarity` は Common～Legendary。Unique と不老不死の血は通常の戦利品にできない。
- `Loot_Behavior.Weight` で各行の重みを補正。合計が 0 なら生成しない。`OnGenerated` には生成した各品と、出現元、場所、階、危険度、レベル、敵、倒した者を含む `LootContext` が渡る。
- ルートの `chestEvery`、`tradeEvery`、`enemyTradeEvery`、`monsterEvery`、`knownEvery` は各抽選の分母。0 で停止。`thresholds` は工房品の 4 つの境界値。0～99 の乱数に危険度（上限 `maxDanger`）× `dangerBonus` を加算して比較する。

## 04　道具の自動選択

[ToolUses.xml](../XML/ToolUses.xml) の `uses` に Fell、Dig、Mine を空白区切りで指定。`targets` には材質 ID、系統、[材質タグ](ModWorld.md)を混ぜて指定できる。いずれかに一致すれば候補になる。省略すると採取物のない地面でも使える。[山守の斧](../SampleMods/RangerTools/XML/ToolUses.xml)は木材用。`Tool_Behavior.Score` が 0 なら選ばれない。`efficiency` は作業効率、`wear` は完了時の耐久消費。`OnUsed` は作業対象の位置を受け取る。

## 09・10　行動と技能

[Skills.xml](../XML/Skills.xml) で独立した行動技能を作り、[Actions.xml](../XML/Actions.xml) の `Action` に結び付ける。[潮読みの行動例](../SampleMods/Tidewatch/XML/Actions.xml)では以下を指定している。

- `group` は Explore、Items、Society、Craft、Records。`nearby` で周辺行動にも掲載できる。`key` は本体が予約していない数字か Shift と英字の組み合わせ。`Shift+Z` は指定可能。`Shift+Q` は引退に使う。重複は読込エラー。個人のキー割り当てと重なれば個人設定を優先する。キーを省いても検索・お気に入りから呼べる。
- `target` は Self（既定）、Visible、Enemy、Friendly。Self 以外は視認できる生物を `range`（1～20）内で選ぶ。`Action_Behavior.Unavailable` は実行できない理由、`Candidate` は対象条件。実行直前に再確認する。
- `confirm="true"` でログに操作確認を出す。`Execute` が true を返したときだけ `cost`（0～24 行動、既定 1）を消費し、`skill` を `training` 倍練習する。`level` は最低 Lv。取り消しや失敗時に経験は入らない。
- 技能は初回 `points` 点、以後 1 Lv ごとに必要量が `step` 点ずつ増す。Lv が上がると `stat` に `reward` ずつ能力経験を付与。`Skill_Behavior` で `CanLearn`、`Training`（100 が 1 点）、`Chance`、`OnLevel` を実装できる。`Chance` は `ModApi.ActionChance` を通す判定に適用される。釣りが本体での使用例。

## 31　画面と MOD 設定

[Display.xml](../XML/Display.xml) で施設の文字・色、品種の文字、希少度の色、付近の生物数 `nearby`（1～5）を変更する。色は RGB 6 桁、記号は `XmlData.Glyph` で検査する。施設の記号は重複できない。

`Option` に ID、日本語の `name` と `info`、初期値 `default` を指定すると「MOD」タブが現れる。真偽値は `settings.json` に保存し、`ModApi.Option(id)` で参照できる。[Panel](../SampleMods/Tidewatch/XML/Display.xml) の `option` で表示条件にできる。`Panel_Behavior.Status` は右下、`Inspect` は視認中で知識が確信的な相手の調査欄に追記する。描画時に乱数やゲーム状態を変えないこと。

## 32　難易度と時間

[Difficulty.xml](../XML/Difficulty.xml) は読み込み時に `active` の設定を適用する。次の差分は 32 種・40 kg まで持ち運べるようにし、過積載時の減速と行動時間を軽くする。

```xml
<Difficulty active="hike">
  <Preset id="hike" slots="32" freeGrams="40000" penalty="100"
          skillRate="125" statRate="125" actionTime="90"/>
</Difficulty>
```

標準は 27 種・30 kg、超過重量の係数 `penalty` は 200%。`skillRate` は技能、`statRate` は六大能力の経験倍率。主人公の獲得経験に適用し、端数は別々に繰り越す。速度 100 なら行動 1 回の経過時間は `actionTime` ÷ 100 ターンで、端数は次回に持ち越す。`Difficulty_Behavior.Experience` と `TimePercent` で条件付き補正ができる。1 ターンは 2 分、1 年は 120 日。DLL では [Game](../src/Engine/Model.cs) の `MinutesPerTurn`（2）、`TurnsPerHour`（30）、`TurnsPerDay`（720）、`TurnsPerYear`（86,400）で換算できる。
