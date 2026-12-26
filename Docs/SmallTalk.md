# 住民の世間話

住民から新しい噂を聞くとき、20% の確率で日常の話が返ってくる。リザナギアの手がかりを聞けるときはそちらを優先する。2 日経つ前に同じ住民に話しかけると、前に聞いた話が返ってくる。世間話では、知識や場所の手がかりは増えない。

## 性格と話題

性格の 10 軸について、左右に 11 件ずつ、計 220 件の台詞を用意した。同じ食卓の話でも、秩序を好む人は「うちは食卓の席が決まってる。猫にも一席あるんだ。」と話し、社交的な人は「うちの食卓は、椅子を増やすたびに賑やかになるよ。」と話す。

このうち 20 件はフラシアにまつわる話。世界のどこかに眠る古代のアーティファクトが地を揺らし、十五日ごとに新しい洞窟や塔を生むという。暦をつける人や、道の目印を失ってぼやく人もいる。実際の入口を知りたければ[酒場の情報屋](Informants.md)を訪ねよう。

個人の性格を表示するときと同様に、中心から離れた 3 軸を使う。値が負なら左側、正なら右側の台詞を使い、候補がない軸と値が 0 の軸は除く。各軸を引く確率は中心からの距離に比例する。選んだ側の台詞はどれも同じ確率で出る。全軸が中立などで候補がない場合は、登録済みの全ての軸と向きから選ぶ。

## MOD で台詞を追加する

MOD の `XML/SmallTalk.xml` に `Line` を追加する。`id` は他の台詞と重ならない値にする。`axis` は [Personality.xml](../XML/Personality.xml) の `Axis` の ID、`side` は `left` または `right`。話者名とかぎ括弧は会話の表示時に付くので、`text` には台詞だけを書く。

```xml
<SmallTalk>
  <Line id="example.baker" axis="generosity" side="left" text="小麦粉が余ったから、隣の家にもパンを焼いたよ。" />
</SmallTalk>
```

英語の台詞を用意する場合は、同じ MOD の `Language/English/XML/SmallTalk.xml` に同じ ID で登録する。翻訳がなければ日本語の台詞を使う。

```xml
<Language>
  <Def id="example.baker" text="I had flour to spare, so I baked a loaf for the neighbors." />
</Language>
```

本体の [台詞一覧](../XML/SmallTalk.xml) と [英訳](../XML/Language/English/XML/SmallTalk.xml) も参照できる。
