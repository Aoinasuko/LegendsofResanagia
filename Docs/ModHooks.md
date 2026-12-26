# DLL で処理を追加する

[拡張手順](ModExtensions.md)では独自の XML 表、行動、入荷、NPC による使用、年次の処理を説明する。

[日だまりのお守り](../SampleMods/SunCharm) は外部 DLL と XML を一緒に使う小さな MOD。新たに旅立つ主人公が木彫りのお守りを受け取る。**A → 日だまりのお守り → 使う** でお守りを消費し、独自効能で MP が 4 回復して灯りが 8 ターン以上残る。さらに昼間の地表で MP を補う先天能力を得る。MP が減っているときは Tab から「日光浴」も選べる。旅立ちの贈り物は主人公ごとに 1 回で、荷物がいっぱいなら配らない。

## ビルドと導入

[MOD 読み込みの基本](Modding.md)　｜　[サンプルの C#](../SampleMods/SunCharm/SunCharm.cs)　｜　[公開 API](../src/Engine/Modding/ModApi.cs)　｜　[本体が同じ仕組みを使う例](../src/Engine/Modding/CoreBehaviors.cs)

**DLL はゲームと同じ権限で動作する。** コードの出所と内容を確認し、信頼できる MOD だけを個別に許可する。配布された MOD に同梱された設定で自動的に許可されることはない。

1. リポジトリの直下で次の 2 行を実行する。Windows と .NET 10 SDK を使う。
   ```powershell
   dotnet build src/LegendsOfResanagia.csproj -c Release
   dotnet build SampleMods/SunCharm/SunCharm.csproj -c Release
   ```
2. `SampleMods/SunCharm/bin/Release/net10.0-windows/` の **Mod.xml、Assemblies、XML、Language** を、新規フォルダ `Mods/SunCharm/` の直下にコピーする。`dotnet run --project src` ではリポジトリの Mods、配布版では実行ファイルと同じ階層の Mods を使用する。
3. [MOD一覧](Modding.md) で SunCharm を選び、Enter → Y で許可して R → Y で再起動する。手動で設定する場合は `Mods/ModList.xml` の `<Mods>` 内に次の 1 行を追加する。既に同じ ID があればその行を編集する。
   ```xml
   <Mod id="SunCharm" enabled="true" code="true" />
   ```
4. `dotnet run --project src -c Release -- --check-mods --validate-data` で定義と動作を検証する。結果は `artifacts/report.txt` に残る。新しい世界で試し、外すときは一覧で無効にして再起動する。セーブ再開時は保存時のパック、バージョン、順序をそろえる。

サンプルの [プロジェクト](../SampleMods/SunCharm/SunCharm.csproj) は本体の Release ビルドを参照する。別の場所の参照 DLL を使う場合はビルド時に `-p:GameDll=絶対パス` を付ける。配布時には本体と同じ版の参照 DLL を使い、パックに本体 DLL は同梱しない。

## データとクラス

[サンプルの処理](../SampleMods/SunCharm/SunCharm.cs) は名前空間 `SunCharm` に 5 クラスを定義する。すべて public な具象クラスで、引数のない public コンストラクターが必要。名前空間を含む型名はほかのパックと重複できない。型名は大文字・小文字を区別する。

| 拡張点 | 定義・発火時点 |
|---|---|
| `GameMod` | 有効かつコード許可済みパックの Assemblies 直下のマネージド DLL から自動検出。クラスごとに 1 インスタンス |
| `Item_Behavior` | 品物、武器、防具の `class` 属性。定義からの作成後に `OnCreated`。装備変更が確定したら外した品すべてに `OnUnequipped`、次いで着けた品に `OnEquipped`。初期装備、防具立て、共有収納、欠損、武装解除、死亡による変更も対象。失敗や取消では通知しない |
| `Item_Usable` | [道具の例](../SampleMods/SunCharm/XML/Items.xml)。Tool、Torch、Food、Potion、Scroll に指定。所有・支払い・使用条件の確認後、既定の使用動作を置き換える。戻り値 `UseResult` は `Cancel`（不成立）、`Keep`（再利用）、`Consume`（1 点消費）。消費は本体が処理する |
| `Action_Behavior` | [行動の例](../SampleMods/SunCharm/XML/Actions.xml)。探索中の行動一覧で `Unavailable` を確認し、`Execute` が成功すると 1 行動分進む |
| `Stock_Behavior` | 商品の `Quantity` を入荷前に調整。[店舗・道具の例](ModExtensions.md) |
| `Fishing_Behavior` | [釣り](Fishing.md)の魚種別重みと釣り上げた後の処理 |
| `Passive_Behavior` | [先天能力の例](../SampleMods/SunCharm/XML/Passives.xml)。`type="Special"` と `class` を指定。`OnTick` は所有者の代謝時。`OnTrigger` は命中・反撃・撃破・死亡・危機・定期判定の各タイミング。発動中の能力の付与と解除には `ModApi.GrantPassive` と `ModApi.RemovePassive` を使う |
| `Effect_Behavior` | [効能の例](../SampleMods/SunCharm/XML/Effects.xml)。`class` を指定した独自 ID を共通の効能候補に追加。`Apply` は対象・威力・発動者・魔法判定・生成シードを受け取る。反射と無効化、有害な効能の耐性判定を本体で処理する |

`OnCreated` は定義から品物を作って個体 ID を付けるときに 1 回呼ばれる。店で製本した魔法書や巻物、店で調合した薬、作業台で完成した品も対象となる。レシピのプレビュー、材料不足などによる製作失敗、セーブの読み込みでは呼ばれない。既存のひな型を複製する場合は、元の `ModData` を個体ごとに独立した辞書として引き継ぎ、新規 ID を付けた品には `OnCopied` を呼ぶ。

`class` ごとの挙動は XML の定義 1 件につき 1 インスタンス。読込時に `Id` が設定され、`Configure(XElement)` にその定義の複製が渡る。XML の検査は既存の表ごとに適用される。Core の松明、高速自然回復、魔力循環、欠損再生も[同じ仕組み](../src/Engine/Modding/CoreBehaviors.cs)を通る。効能 ID は ASCII 英字を含む空白なしの文字列。独自効能の内部番号は文字列から安定して決まり、衝突したら読み込みで拒否する。XML の `effect` と生物の技能 `効能・SunCharm.Sunlight` では文字列 ID を使う。

## 開発版 22 の追加処理

[32 項目の対応表](ModExpansion22.md)に各 XML の `class` で指定できる基底クラスをまとめた。全体に通知を受けるには、`GameMod` の以下のメソッドをオーバーライドする。

| 設計と定義 | 通知 |
|---|---|
| [物語と旅支度](../src/Content/Scenarios/Scenarios.cs) | `OnJourneyStarted`、`OnScenarioCompleted` |
| [攻撃](../src/Content/CombatRules/CombatExtensions.cs)・[矢](ModCombat.md) | `OnStrikeResolved`、`OnArrowCoated`、`OnArrowHit` |
| [取引と依頼、司法、家族、王統](../src/Engine/Modding/SocietyExtensions.cs) | `OnTrade`、`OnErrandChanged`、`OnJustice`、`OnBondChanged`、`OnMarriage`、`OnBirth`、`OnAccession` |

画面表示・候補評価・条件判定は同じターンに何度も呼ばれる。品物の消費や経験の加算、文章の記録は行動が確定するメソッドで行う。

## ゲーム全体のイベント

登録順はパックの読込順、DLL のファイル名順、完全修飾クラス名順。各コールバックの引数と型は [ModApi.cs](../src/Engine/Modding/ModApi.cs) にある。

| タイミング | GameMod のメソッド |
|---|---|
| XML 一覧の作成前 | `RegisterDefinitions` で独自の XML 表を登録する。[使い方](ModExtensions.md) |
| 年次処理の前後 | `OnYearStarted`、`OnYearEnded`。生成中の各年は initial が true、プレイ中と世代交代は false |
| 開店・入荷時 | `OnDelivery`。店主の一時的な商品袋から棚に並べる直前に発火 |
| Shift+D の作業完了時・釣りで餌を消費した時 | `OnToolUsed`。task は loggingAxe / shovel / pickaxe / fishing。実際に選ばれた品物は tool |
| 定義をすべて検査した後 | `OnDefinitionsLoaded` |
| 世界の生成後、主人公の決定後 | `OnWorldCreated`、`OnHeroStarted` |
| 保存直前、再開直後 | `OnSaving`、`OnLoaded` |
| ターン番号更新後、日付変化時、ターン終了時 | `OnTurnStarted`、`OnDayStarted`、`OnTurnEnded` |
| 外傷の耐性処理後、死亡処理時 | `OnDamage`、`OnDeath`。ダメージは `ref int` で変更可能。内傷への伝播では再発火しない |
| 主人公の通常使用・NPC の戦術行動で品物の使用が成功した時、共通効能の無効化判定後 | `OnItemUsed`、`OnEffect`。効能の威力を 0 にするとそこで中止 |

`ModApi` は品目・能力・効能の一覧と名前、`CreateItem`、`GrantPassive`、`ApplyEffect`、`Damage` を公開する。イベント中に発生した追加ダメージでは `OnDamage` を再入させない。発動の連鎖は既存の効能・先天能力の深さ制限にも従う。読込時の型不一致は起動時に報告される。実行中に例外を投げた処理はそのインスタンスを停止し、ログに記録する。例外前の変更は自動では戻らない。

## セーブと翻訳

`Game.ModData`、`Actor.ModData`、`Item.ModData` は文字列の辞書。初回に `??= []` で用意し、キーを MOD ID で始める。個体別の状態はこれらに保存する。共有インスタンス上のフィールドはセーブに含まれない。追加クラスはゲーム本体の型を利用し、セーブには文字列の識別子と値を保存する。

[日本語キー](../SampleMods/SunCharm/Language/Japanese/Keys/SunCharm.xml)と[英語キー](../SampleMods/SunCharm/Language/English/Keys/SunCharm.xml)は `Loc.T` で参照する。品名は [XML の日本語名](../SampleMods/SunCharm/XML/Items.xml) と [英語の対応表](../SampleMods/SunCharm/Language/English/XML/Items.xml) に分ける。画面用の品名は `item.Label`、判定には `item.BaseId` を使う。
