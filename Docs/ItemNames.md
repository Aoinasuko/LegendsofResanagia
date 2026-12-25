# 品物の銘

工房が作る武具・薬・魔法書・巻物、鍛冶で作った武具、地方の改良品、魔法杖、装備以外の唯一品に銘を付ける。旅の糧食や道具など、銘を持たない日用品は基本名で区別する。未鑑定の品がいつ銘を明かすかは[品名の知識](ItemKnowledge.md)を参照。

| 種類 | 表記例 |
|---|---|
| 通常の武器 | 忘却の狩人・竜鱗の剣 |
| 改良された防具 | 素晴らしき明日・鋼の鎧〈2型〉 |
| ユニーク装備 | ★ミスリルソード『ブシフレイム』 |
| 装備以外の唯一品 | ★鞄『今日はきっと略奪者』 |

ユニーク装備は[材質](../Core/XML/Materials.xml)の `kana` と[武器](../Core/XML/Weapons.xml)または[防具](../Core/XML/Armor.xml)の `kana` を順につなぐ。★は品名の一部で、地図上の記号は変わらない。鍛冶の作者や地域の製法は鑑定後の説明に残る。[製作の歴史](Relics.md)や[博物館](Museum.md)でも同じ銘を使う。

![所持品に並ぶ銘と、唯一品の来歴](Images/Relic.png)

## 組み立て方

[日本語の ItemNames.xml](../Core/Language/Japanese/Strings/ItemNames.xml) は前半 200 語、後半 200 語と 6 種類の接続規則を持つ。前半の語に合う後半のグループとつなぎ方を選ぶ。例えば動作の後には生物や人物が来る。世界の種と品物の ID から専用の乱数で抽選する。戦闘や歴史の抽選列は進めない。既存の唯一品と同じ名前を引いたら再抽選する。

| 形式 | 前半 | 接続 | 後半 | 結果 |
|---|---|---|---|---|
| verb | あえぐ | なし | 妖精 | あえぐ妖精 |
| the | ザ | ・ | サン | ザ・サン |
| adjective | 素晴らしき | なし | 明日 | 素晴らしき明日 |
| sentence | 今日は | きっと | 略奪者 | 今日はきっと略奪者 |
| kana | ブシ | なし | フレイム | ブシフレイム |
| of | 忘却 | の | 狩人 | 忘却の狩人 |

## MOD で追加する

`Mods/<フォルダ>/Language/Japanese/Strings/ItemNames.xml` に差分を書く。次の例は新しい前半、接続規則、後半をそれぞれ一つ追加する。

```xml
<ItemNames>
  <Form id="Harbor.place" groups="people" joins="で待つ|で踊る" pattern="{0}{1}{2}" />
  <First id="Harbor.pier" group="Harbor.place" text="桟橋" />
  <Second id="Harbor.sailor" group="people" text="船乗り" />
</ItemNames>
```

`groups` は後半に使えるグループの空白区切り、`joins` は縦棒区切りで空の候補も使える。`pattern` の 0・1・2 は前半・接続・後半に対応する。翻訳側では既存の語と同じ ID に別の `text` を指定できる。[英語](../Core/Language/English/Strings/ItemNames.xml)では、例えば `of` の語順を `{2}{1}{0}` とする。★と括弧は [Items.Unique](../Core/Language/Japanese/Keys/Content.xml) で調整する。
