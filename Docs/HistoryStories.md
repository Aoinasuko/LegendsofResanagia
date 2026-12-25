# 年代記の物語と翻訳

**同じ出来事でも、目撃者の言葉、残された品、記録の出所が変わる。** 年代記で年を選ぶと、場所がある出来事でも詳細欄で本文を読める。滅びた集落の噂は、同じ集落と年の滅亡記録を参照する。訳文の語順を変えても影響しない。

例えば、世界の種 4579 で建国の記録に次の一節が現れる。

> シアテノア王国の歩みは都となったフテレア市から始まる。盟主の従者が建国詩の写しを式の列に加えたとき、紙をめくる音がした。

国と都はシミュレーションが決めた史実。従者、詩の写し、動作、紙の音は情景の描写で、別の NPC や品物をマップに生成することはない。情景の抽選には世界の種、出来事の年、記録時点の年代記の件数を使う。ゲームの乱数は消費しない。

## 編集するファイル

- [日本語の History.xml](../XML/Language/Japanese/Strings/History.xml) に **2,000 種の異なる文章パーツ**がある。内訳は構文 56、史実の言い回し 84、16 テーマの語句 1,281、共通語句 579。情景と史実の配置、引用を使うかどうかも抽選する。
- [英語の History.xml](../XML/Language/English/Strings/History.xml) は、27 種の史実と各テーマの短い描写に対応する簡易版。人名、地名、事件名、既存の技術説明、建設理由など、別の処理から渡される語句や他の年表記事には日本語も残る。
- MOD の場合は `Mods/<フォルダ名>/Language/Japanese/Strings/History.xml` に増やしたい部分だけを書く。日本語の Core、同言語の有効 MOD、選択言語の Core、同言語の有効 MOD の順で読み込む。
- 記録は発生時の言語で保存する。言語や MOD を変えても既存の年表や噂を再抽選しない。

## 文章を増やす

次の例では戦争の記事で使う発言と、料理の記事の目撃者を一つずつ追加する。

```xml
<Stories>
  <Group id="War.voice">
    <Part id="Lanterns.Border" text="国境の灯が今朝はひとつ少ない" />
  </Group>
  <Group id="Kitchen.actor">
    <Part id="Lanterns.Baker" text="祭りのパンを焼く職人" />
  </Group>
</Stories>
```

グループ内で既存の `Part` と同じ `id` を指定すると、その候補だけを差し替える。`Group` に `replace="true"` を付けると、そのグループの候補を入れ替える。1 ファイル内で同じグループや同じグループ内の ID は重複できない。

`layout` が文の構造を決める。必ず `{fact}` を 1 回使う。ほかの枠にはテーマ固有のグループを優先し、なければ同名の共通グループを使う。例えば戦争の `{actor}` は `War.actor`、`{when}` は共通の `when` から選ぶ。

| グループ | 文中での役割 |
|---|---|
| `event.War` など | 史実の言い回し。引数の番号をすべて 1 回ずつ使う |
| `actor`、`place`、`what`、`act` | 人、場所、品物、動作。テーマ別で助詞を含めず、動作は過去形 |
| `voice`、`aside` | 引用する言葉、目撃された情景。かぎ括弧と末尾の句点は構文側で付ける |
| `when`、`weather`、`sound` | 時、空模様、周囲の音 |
| `trait`、`how`、`say` | 人にかかる修飾、動きの様子、話し方 |
| `source`、`feature`、`note` | 資料、その特徴、伝聞の前置き |
| `listener`、`reaction`、`trace` | 伝える相手や機会、周囲の反応、後世に伝わった形 |

他の文章パーツを参照できるのは構文だけ。名前に波括弧が入っていても、そのまま文字として扱う。1 パーツの上限は 512 文字。

## 史実の種類

表の引数は左から `{0}`、`{1}` の順。史実のグループ ID は `event.` と表の識別子をつなげる。

| 識別子 | 引数の順 | テーマ |
|---|---|---|
| Capital | 都、国 | Realm |
| Found | 旅人、村、国 | Realm |
| Village | 国、新集落 | Village |
| Mayor | 初代村長、村 | Village |
| Refuge | 旧集落、避難先 | Village |
| Pact | 集落、交換品 | Pact |
| Abandon | 砦、国 | Ruins |
| Fall | 滅亡した国 | Ruins |
| Ruin | 集落、原因 | Ruins |
| War | 発端、国、相手国 | War |
| Treaty | 勝者、敗者、割譲地 | Treaty |
| Revolt | 旧国、独立した集落、新国 | Revolt |
| Building、Dragon、Memorial | 建造物名、起源 | Build、Dragon、Memory |
| Road | 街道名、歩数 | Road |
| Learn | 伝わった先、発祥地、品名 | Craft |
| Discover | 国、集落、品名、改善点 | Craft |
| Recipe、Improve | 発祥地、料理名、食材、栄養補正 | Kitchen |
| Founder、Council | 国、新君主 | Crown |
| Crown | 国、先代、子 | Crown |
| Wedding | 国、君主、配偶者 | Wedding |
| Loss | 国、亡くなった後継者 | Memory |
| Heir、Birth | 国または集落、親 1、親 2、子 | Birth |

[文章の組み立て](../src/Content/History/HistoryStories.cs)　｜　[歴史の進行](../src/Content/History/WorldHistory.cs)　｜　[検証](../Test/HistoryStoryChecks.cs)
