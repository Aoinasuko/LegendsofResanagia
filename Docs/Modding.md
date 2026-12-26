# MOD を導入する・作る

開発版 22 の導入手順。[32 項目の対応表と作例](ModExpansion22.md)から分野別に探せる。道具の追加と入荷、独自 XML、行動、DLL 通知は [拡張手順](ModExtensions.md) にまとめた。開発版 20 の調査と拡張候補は [MOD 拡張調査](ModExpansionAudit.md) を参照。

[データ定義一覧](Data.md)　｜　[翻訳](Localization.md)　｜　[DLL の作り方とイベント一覧](ModHooks.md)　｜　[年代記](HistoryStories.md)　｜　[品物の命名](ItemNames.md)

## 導入先

配布版は [Play/Mods](../Play/Mods)、ソースからの `dotnet run --project src` は [Mods](../Mods) を使う。ゲームを閉じ、MOD ごとにサブフォルダを作って展開する。再起動時にすべての定義を検査する。

```text
CoreData/
  XML/                         本体のデータ定義
  Sound/                       本体の MIDI
  Language/                    日本語と翻訳・生成用の語彙
Mods/
  ModList.xml                  利用者の設定
  TrailFood/
    Mod.xml                    必須
    XML/Items.xml              追加・変更する定義だけを記述
    XML/Bgm.xml                楽曲の登録と再生条件
    Sound/                     この MOD の MIDI
    Language/English/XML/Items.xml
  SunCharm/
    Mod.xml
    Assemblies/SunCharm.dll    処理を追加する場合
    XML/
    Language/
```

[BGM を追加する例と DLL での条件指定](Bgm.md)

## タイトルから構成を変更する

タイトルの **MOD一覧** または **D** で開く。左は再起動後の構成で、`[+]` が有効、`*` が未保存の変更、右端の数字が実際の読込順。右には選んだ MOD の現在の読込状態、前提、競合を表示する。Core は常に有効。

![MOD一覧の操作例。テスト用の構成で葦原の釣り場を選択](Images/Mods.png)

| キー | 操作 |
|---|---|
| ↑↓、テンキー 8 / 2 | 選択 |
| A～K、M～O | この頁の MOD の有効・無効を切り替える。L は再読込専用。DLL の許可は別途確認 |
| Page Up / Down、Home / End | 14 件ずつ頁送り、先頭・末尾へ移動 |
| Enter または Space | 有効・無効を切り替える。DLL を有効にするときは許可の確認が入る |
| R → Y | 前提や競合を検査し、設定を保存して再起動。冒険のセーブは変更しない |
| L | フォルダと設定を再読込。未保存の変更があれば破棄の確認が入る |
| Esc | タイトルへ戻る。復旧モードではゲームを終了する |
| Y / N または Esc | 確認に対して承認・取り消し |

**DLL はゲームと同じ権限で動く。** 未許可の DLL は一覧で無効になっている。出所と処理を確認し、信頼できるものだけ有効にする。許可は利用者の `ModList.xml` に MOD ID ごとに記録し、一覧で無効にして保存すれば取り消せる。同じ ID の更新時も必ず出所を確認すること。MOD 自身の `Mod.xml` では許可を指定できない。

### 起動に失敗したら

MOD の読込に失敗すると、Core だけで一覧を開く。画面下のエラーを確認し、問題の MOD を無効にして **R → Y** で再起動する。DLL の実行を避けて最初からこの画面を開く場合は `LegendsOfResanagia.exe --manage-mods` または `dotnet run --project src -c Release -- --manage-mods` を使う。

`Mod.xml` や `ModList.xml` 自体が壊れていて一覧を作れない場合は、ファイルを修正して **L** を押す。既存の設定を一覧から変更したときは、保存直前の内容が `Mods/ModList.xml.bak` に残る。再起動に失敗した場合は画面を閉じずに **R** で再試行できる。

## XML だけの例

`Mods/TrailFood/Mod.xml` を作る。ID には半角英数字と `.`、`-`、`_` を使える。大文字小文字だけが違う ID も重複になる。

```xml
<Mod id="TrailFood" name="旅の保存食" version="1" order="10">
  <Requires id="Core" />
</Mod>
```

`Mods/TrailFood/XML/Items.xml` に、食料の追加と松明の価格変更を書く。新しい食料は食料抽選に加わる。

```xml
<Items>
  <Food id="trailCake" name="旅人の焼き菓子" appearance="丸い焼き菓子"
        material="raw" price="4" power="18" weight="120" nutrition="耐久:2" />
  <Torch id="torch" op="merge" price="5" />
</Items>
```

[XML](../XML) と同じファイル名、ルート要素、属性名を使う。サブフォルダにも分割できる。独自のファイル名を追加するには、許可された DLL で [RegisterDefinitions](../src/Engine/Modding/ModExtensions.cs) から登録する。記号は `XmlData.Glyph` の検査に従う。新しい処理が必要なら [SunCharm のソース](../SampleMods/SunCharm) を参照する。

| 操作 | 結果 |
|---|---|
| `op="add"` または省略 | 末尾に要素を追加する |
| `op="merge"` | 指定した属性を上書きする。子要素も同じ規則で処理するため、既存の子を変える場合は子にも merge を指定する |
| `op="replace"` | 元の順番のまま要素全体を置換する |
| `op="remove"` | 指定した要素を削除する。必須定義や参照先を消すと検査で失敗する |

変更先は同じ要素名の中で `id`、`name`、`role`、`biome`、`slot`、`material`、`kind`、`base`、`type` の順に、最初に記述のある属性で照合する。明示するなら `match="id=torch"` のように 1 条件を書く。変更先が 0 件または複数ならエラーになる。ルート属性を指定すると元の値を上書きする。

## 前提と競合

品物を旅人に付与する DLL では、容量と支払いを確認してから `g.Player.ReceiveItem(item)` を呼ぶと、旅人の入手順も記録される。`Bag.Add` で直接追加した未記録の品は入手順の末尾に並ぶ。`ReceiveItem` を使う場合は `<Requires id="Core" minVersion="34" />` を指定する。

[信仰と加護](Faiths.md#modで神を追加する)を含む v0.07 以降の本体を前提とする場合は、内部のデータ形式番号を使い、`<Requires id="Core" minVersion="31" />` と書く。v0.08 の[生態](Ecology.md)や[有精卵](Eggs.md)を使う場合は `<Requires id="Core" minVersion="41" />` と書く。配布版の表示名と MOD API の番号はそれぞれ別に管理する。

`Mod.xml` に、前提の数だけ `Requires`、競合の数だけ `Conflicts` を書く。下の例は「葦原の釣り場」を使うために本体 22 以上と Harbor 1.2 以上を必要とし、Ice と併用できない。

```xml
<Mod id="Reeds" name="葦原の釣り場" version="2.1" apiVersion="1" order="10">
  <Requires id="Core" minVersion="22" />
  <Requires id="Harbor" minVersion="1.2" />
  <Conflicts id="Ice" />
</Mod>
```

- `minVersion` は省略可。指定する場合は双方の版を 1～4 個の整数で表し、各要素の数値を順に比べる。例えば 1.10 は 1.2 より新しい。足りない桁は 0 として扱う。
- `apiVersion` は省略可。指定する場合は一覧右上の [ModApi.Version](../src/Engine/Modding/ModApi.cs) と一致する整数を使う。本体の開発版や MOD 自身の版とは別に扱う。
- 前提は利用者が有効にする。前提不足、古い版、循環、競合、API の不一致があると画面下に理由を表示し、保存を止める。競合は片方の宣言だけで有効。

## 順序と記録

[ModList.xml](../Mods/ModList.xml) は利用者の設定で、同じ ID の有効状態と順序を優先する。XML だけなら登録は任意。DLL を含む例の設定は次の通り。

```xml
<Mods>
  <Mod id="TrailFood" enabled="true" order="10" />
  <Mod id="SunCharm" enabled="true" order="50" code="true" />
</Mods>
```

1. 本体を先頭に置き、前提をすべて読んだ MOD から `order` が最小のものを順に読み込む。同値なら ID の序数順。上の例では Harbor の `order` が 50 でも Reeds より先になる。
2. 既定は有効、順序 0、バージョン 1。同一 MOD 内の同名 XML はパスの序数順で読む。すべての変更を適用した後に本体と同じ検査を行う。
3. XML 定義または DLL 許可のある MOD の ID、バージョン、順序、コード許可状態を世界と一緒に記録する。再開できない場合は表示された保存時の構成に戻す。内容に互換性のない変更を入れた作者は `version` を更新する。DLL を使わず `XML` の定義が `Bgm.xml` だけの MOD は後から着脱できる。翻訳だけの MOD は `XML` を作らず `Language` 以下に配置すれば冒険の構成に含まれない。

## 検査

プロジェクト直下で `dotnet run --project src -c Release -- --validate-data` を実行すると、現在の構成で読込を確認できる。英語の定義も検査する場合は `--language English` を追加する。結果は `artifacts/report.txt` に残る。複数の MOD が同じ属性に異なる値を上書きすると `WARN XML merge` に変更元を記録する。この警告だけでは起動を止めない。DLL を許可した環境では検査時にもコードが動く。標準の全項目テストは MOD を無効にした日本語の本体で実行する。
