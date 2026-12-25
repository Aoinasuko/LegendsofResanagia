# 表示言語と翻訳

[MOD の基本](Modding.md)　｜　[年代記の組み立て](HistoryStories.md)　｜　[品物の銘](ItemNames.md)　｜　[表示処理](../src/Engine/Localization/Loc.cs)

タイトルまたは Esc メニューで **オプション → グラフィック → 言語 / Language** を選ぶ。Enter で選択し、ゲームを再起動する。設定は世界と別に保存する。日本語が既定。英語は主要画面と一部の本文を翻訳した段階で、未訳の部分には日本語が表示される。既に生成した人名、品物の銘、年代記やログは発生時の文章を保持する。

```text
CoreData/                                 配布版。ソースの翻訳は XML/Language
  XML/                                    本体のラベルは日本語
  Language/
    English/
      Language.xml                        表示名
      XML/                                定義の表示用翻訳
      Keys/                               画面・説明・通知・ログ
      Strings/                            ランダム文章と単語
    Japanese/
      Language.xml
      Keys/
      Strings/
```

追加言語は MOD の `Language/<言語ID>/Language.xml` に `<Language name="Français" />` のように書く。同じ言語の部分訳を追加するだけなら、このファイルは省略できる。日本語の本体 → 日本語の MOD → 選択言語の本体 → 選択言語の MOD の順に重ねる。言語が見つからないときは日本語で起動する。

![英語で種族・得意技能・初期能力を確認する](Images/EnglishCreate.png)

## 画面やメッセージを訳す

[日本語のキー](../XML/Language/Japanese/Keys) を検索し、変えたいものだけを `Language/English/Keys/MyUI.xml` などに書く。ファイル名は任意。文を途中で分割せず、値の場所に番号を付ける。

```xml
<Language>
  <Text key="UI.Title.NewWorld">Create a world</Text>
  <Text key="Items.Unique">★{0} “{1}”</Text>
</Language>
```

- C# と外部 DLL では `Loc.T("Items.Unique", basis, title)` と呼ぶ。名前や入力文字列は引数としてそのまま渡る。ゲームの判定や ID に表示結果を使用しない。
- 同じパック、同じ言語内でキーを重複させない。空欄や不正な書式は読み込み時にエラーになる。置換の番号は 0 始まり。語順は変更できる。数字の書式を維持し、改行には `&#10;`、文字としての中括弧には `{{` と `}}` を使う。
- どの言語にも定義がないキーや引数に適用できない書式は `[キー名]` として表示される。新しいキーは日本語を含めて定義し、公開後は C# のメソッド名を変えてもキーを維持する。

## 定義の表示名を訳す

[Items.xml](../XML/Items.xml) の松明なら `Language/English/XML/Items.xml` に次の行を書く。テーブル名は拡張子を除く元のファイル名と同じにする。

```xml
<Language>
  <Def id="torch" name="Torch" />
</Language>
```

`Loc.Xml("Items", "torch", "name", original)` は該当する属性の訳、その訳がなければ original を返す。元の定義に `id` がないときは `name`、次いで `slot` を使う。例は [生物の名前と種族の特徴](../XML/Language/English/XML/Creatures.xml)、[部位名](../XML/Language/English/XML/Bodies.xml)、[技能名](../XML/Language/English/XML/Skills.xml) を参照。表示処理で `Loc.Label(value)` を使うと、読み込んだラベルと完全一致する場合に翻訳できる。複数の意味がある場合はテーブル、ID、属性を明示する。数値・判定・識別子は変更されない。記号を訳すことはできない。

## ランダム生成

- [Vocabulary.xml](../XML/Language/Japanese/Strings/Vocabulary.xml) は人名、地名、住民の特徴、落書き、薬・植物・装備の語句など 30 組、計 432 語句。翻訳は同じグループと ID で上書きする。別 ID なら末尾に追加する。元の候補数を下回るような重複は受理しない。
- [History.xml](../XML/Language/Japanese/Strings/History.xml) は年代記、[ItemNames.xml](../XML/Language/Japanese/Strings/ItemNames.xml) は品物の銘を定義する。これらはそれぞれ専用の書式とファイル名を使う。

例えば、道端の落書きを追加するには MOD の `Language/Japanese/Strings/Vocabulary.xml` に次の内容を書く。

```xml
<Vocabulary>
  <List key="TradeRoutes.Inscriptions">
    <Word id="TrailFood.road" text="峠の宿まであと少し。焼き菓子は残しておいてくれ。" />
  </List>
</Vocabulary>
```

## 検査

`dotnet run --project src -c Release -- --check-language --language English --preview` は英語でタイトル、設定、キャラクター作成、冒険開始、保存と再開を検査する。画面の画像と実行記録は `artifacts` に残る。検査は一時セーブと一時設定で行う。独自の翻訳パックで読込だけを確認する場合は `--validate-data --language 言語ID` を使う。
