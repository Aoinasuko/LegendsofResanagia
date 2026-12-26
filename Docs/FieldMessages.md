# 探索と暮らしのメッセージ

ログを一行読めば、何が起きて、次にどう動けるかわかるようにする。探索中は見聞きしたものを、作業後は得た品や変化を伝える。店や依頼では金額と相手を残す。

![カナリスのヘメノア市に着いたときのログ](Images/Arrival.png)

## 場面ごとの書き方

| 場面 | 表示例 | 補足 |
| --- | --- | --- |
| 旅を始める | あなたはカナリスのヘメノア市にたどり着いた。 | 全シナリオ共通。実際の世界名と出発地を入れる。 |
| 階段を見つける | 下り階段がある。 | 上り、下り、上下、ロープを区別する。 |
| 連続歩行が止まる | 足を止めた。東で道が分岐している。 | 理由の後に歩行の種類、現在地、出発点からの方角と歩数を添える。内部座標は出さない。 |
| 罠を外し損ねる | 手元が狂った！ | 続けて罠の結果が流れる。成功率は事前に `;` で調べられる。 |
| 真下を掘る | 地下1階まで掘り、隣に退避した。古い坑道に通じた。 | 掘り抜いた場合と、資源が採れた場合を区別する。 |
| 料理を覚える | うまくいった！「魚の香草焼き」の作り方を覚えた。 | できた品と、食べる際の注意を続ける。栄養は料理の解説で確かめる。 |
| けがを手当てする | 右腕に包帯を巻いた。 | 道具と部位を伝える。回復後の状態は体調画面に出る。 |
| 依頼を果たす | 依頼「薬草」を果たし、セリアから30 Gと黒麦パンを受け取った。 | 報酬が金貨のみでも同じ文で読める。好感度の加算値は表示しない。 |

危険の警告と、購入代金、依頼の期限、料金、材料の数、所要時間といった判断に使う情報を優先する。警告文を読んだ後に選択が必要な場面では、操作方法も添える。

## 翻訳と追加

- 通知の多くは [CoreLog.xml](../XML/Language/Japanese/Keys/CoreLog.xml)、行動の説明と歩行の中断理由は [CoreUI.xml](../XML/Language/Japanese/Keys/CoreUI.xml)、建築・採掘の条件は [CoreText.xml](../XML/Language/Japanese/Keys/CoreText.xml) にある。
- 日用品の反応は [DailyTools.xml](../XML/Language/Japanese/Keys/DailyTools.xml)、釣りは [Fishing.xml](../XML/Language/Japanese/Keys/Fishing.xml)、帰還は [Recall.xml](../XML/Language/Japanese/Keys/Recall.xml) で編集する。
- 文の並びを言語ごとに組み替えられるように、助詞や句読点を含む文をキーにする。たとえば `Log.Errands.Deliver.05` には依頼名、依頼人の表示名、報酬を渡す。報酬は金貨のみなら `.03`、品物もあれば `.04` を使う。品物には鑑定状態を反映した表示名を使う。
- 翻訳時は引数の番号を保つ。表示順は変えてよい。定義の検証は `dotnet run --project src -c Release -- --validate-data --language English`、ゲーム内の確認は `dotnet run --project src -c Release -- --check --preview` で行う。

## 参考にした実装

変愚蛮怒の[開閉と罠](https://github.com/hengband/hengband/blob/master/src/action/open-close-execution.cpp#L206-L288)、[移動](https://github.com/hengband/hengband/blob/master/src/cmd-action/cmd-move.cpp)、[食事](https://github.com/hengband/hengband/blob/master/src/cmd-item/cmd-eat.cpp)で、行動の成否や体調の変化を伝えるタイミングを参考にした。表示文は本作の地形、所持品、体調、依頼の仕組みに合わせて書き起こした。
