# 酒場で聞く世界の秘密

酒場の情報屋に **10 G** を渡すと、どの世界でも役立つ冒険のヒントを一つ聞ける。全部で50件あり、そのうち3件がリザナギアの手掛かりを得る方法を示している。竜の居場所を知るには、ヒントを頼りに住民から話を聞こう。

![情報屋から世界の秘密を10 Gで買う](Images/WorldSecrets.png)

1. 酒場の入口で `T` を押して情報屋を選ぶ。隣にいるなら `Shift+I` で方向を指定してもよい。
2. 「世界の秘密」を選ぶ。右側で未読の件数と手持ちの金貨を確認できる。鞄にしまった金貨は先に取り出しておく。
3. `Enter` で購入すると、まだ聞いていない話が一つログに出る。
4. `J` を押して `PgDn` を2回押す。「生活の知恵」の個人の記録に続いて、世界の秘密が新しい順に並ぶ。読み返すのは無料。

一度聞いた話は、ほかの街の情報屋からも出なくなる。冒険を再開しても、次の世代の旅人になっても、記録はその世界に残る。別の世界で始めると全件が未読になる。

話をすべて聞くと「世界の秘密」は選べなくなる。所持金が足りないときや情報屋が眠っているときも、金貨は減らず、未読の話は残る。

## XML と MOD

[WorldSecrets.xml](../XML/WorldSecrets.xml) の `WorldSecrets` 要素で1件の料金 `fee` を設定する。各 `Secret` に固有の `id`、見出し `title`、本文 `text` を指定する。既定の文は日本語で、[英語版](../XML/Language/English/XML/WorldSecrets.xml) では同じ ID の `Def` に英語の見出しと本文を書く。

MOD から追加する場合は、MOD の `XML/WorldSecrets.xml` に次のように書く。

```xml
<WorldSecrets>
  <Secret id="myMod-trail" title="峠の目印" text="道を外れる前に、世界地図に目印をつけておきな。" />
</WorldSecrets>
```

保存されるのは購入順の ID（`Game.HeardSecrets`）。翻訳や本文を直すときは ID を変えずに更新する。購入成功時は DLL の `OnInformationBought` に、話題 `WorldSecret/ID` と支払った金額が渡る。

[情報屋のほかのサービス](Informants.md)　｜　[金貨](Gold.md)　｜　[データの読み込みと購入判定](../src/Content/Services/WorldSecrets.cs)
