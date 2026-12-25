# 釣り

釣りは本編の標準機能で、MOD を導入しなくても遊べる。

1. 市場で釣り竿と釣り餌を買い、手荷物に入れる。標準の入荷は市場に竿 1 本と餌 8 個、酒場に餌 4 個。未精算、未鑑定、壊れた道具は使えない。
2. 地上の海・川・池の岸で **Shift＋G** を押す。料理メニューの「釣り」や、持ち物の竿・餌からも開ける。候補には水域、方角、成功率が出る。
3. **↑ ↓** で投げ先を選び **Enter** で一投する。餌を一つ使い、通常の行動 1 回分の時間が進む。竿は残る。**Esc** でやめた場合や、投げ先や道具が無効な場合は、餌も時間も使わない。
4. 釣果は生の魚として手荷物に入る。持ちきれない場合は足元に置く。魚の種類と毒性は世界によって変わる。食べる前に説明を確認し、焚火や旅鍋で[料理](Cooking.md)できる。

![釣り画面で水域・方角・成功率・餌の残りを確認する](Images/Fishing.png)

## 水域と判定

足元と周囲 1 マスの水面に投げられる。海・川・池それぞれで、上下左右につながった同種の水面が **12 マス以上** 必要。斜めだけでつながった水たまり、滝、一時的な浸水、地下の水は含めない。橋から水面に投げられ、橋の下の水も広さに数える。橋の床には投げられない。

草原・森林・ジャングルでは世界シードに基づき、128 マス四方の区画ごとに確率 40% で池の候補を置く。川や街道などとの重なりで形や広さが変わる。地図の記号は水色の `~`。砂漠のオアシスも池と同じ魚群を使う。

基本成功率は海 36%、川 42%、池 48%。これに「釣り Lv − 1」の 2 倍、「器用 − 10」の 2 倍、竿と餌の `power` を加え、5～95% に収める。道具を指定しない場合は使える竿と餌からそれぞれ `power` が最大のものを使う。使える手が 1 本あればよい。

成功時は釣り 2 点と器用 4 点、失敗時は釣り 1 点と器用 1 点を得る。釣りは標準で 4 点ごとに Lv が上がる。[種族適性](Skills.md)が初期 Lv と経験値の倍率に反映される。

## 鮮魚の納品

集落の[依頼掲示板](Errands.md)で **Shift＋J**、または住民に **T** で話しかけて受注する。依頼の詳細に魚種、必要な尾数、期限、おすすめの水域が出る。指定の魚を釣るか、店で同じ種類の鮮魚を買い、調理せずに依頼人へ届ける。別の魚、解体した切り身、料理、未精算の魚や盗品は渡せない。

掲示の更新は 15 日ごと。通常の配達枠を 1 件残して空きがある集落では、標準で 60% の確率で鮮魚の注文が出る。候補はその世界に存在する無毒の魚のうち、いずれかの水域で抽選の重みが正の品種。おすすめの水域は、その世界の魚種を対象に各水域内での重みの割合から選ぶ。

注文は 1～2 尾で、報酬は 1 尾につき基本 18 G に依頼人の性格補正が付く。好感度は 12 上がり、品物ももらえることがある。魚は必要な尾数だけ渡す。報告済みの依頼から繰り返し報酬を受け取ることはできない。

## データと拡張

| ファイル | 設定 |
| --- | --- |
| [Items.xml](../Core/XML/Items.xml) | `fishingRod` と `fishingBait` を `Tool` として定義。追加道具も `Tool` を使う |
| [ShopStocks.xml](../Core/XML/ShopStocks.xml) | 販売する店、入荷数と確率 |
| [Skills.xml](../Core/XML/Skills.xml) | `<Action id="fishing" name="釣り" points="4" />` と種族ごとの `Action:fishing` 適性 |
| [Cooking.xml](../Core/XML/Cooking.xml) | `Wild type="魚"` が世界生成時の品種候補、`Supply id="fish"` が基本の食材 |
| [Fishing.xml](../Core/XML/Fishing.xml) | 技能 ID、必要面積、成功率と上限・下限、竿・餌の ID、池の生成、水域ごとの抽選、鮮魚の依頼 |

`Delivery` の `chance` は集落ごとの発注確率、`minCount` と `maxCount` は尾数の範囲、`goldPerFish` は 1 尾の基本報酬、`goodwill` は好感度の増加量。`chance="0"` で新規の注文を停止できる。依頼作成時には投げ先や餌が決まっていないため、下記の DLL による一投ごとの補正は候補選定に含めない。

`Water` は `Sea`、`River`、`Pond` の 3 件。各水域の `Fish` で指定した名前は `Cooking.xml` の品種と一致させる。世界に存在する品種を対象に `weight` の比で抽選し、指定がなければ `defaultWeight` を使う。重み 0 で抽選から外れ、全候補が 0 なら投げられない。

追加の独立した `Action` は英字で始まる ID と `name` が必要。ID に使える文字は半角英数字と `.`、`-`、`_`。DLL からは `ModApi.ActionSkills` で ID を列挙し、`ModApi.ActionSkillLevel(actor, id)` と `ModApi.PracticeAction(game, actor, id)` で参照・練習できる。ID に `Action:` は付けない。

水域固有の処理を追加する場合は `Water` の `class` に [Fishing_Behavior](../Content/Fishing/FishingData.cs) の派生クラスを完全修飾名で指定する。次の例は夜に特定の魚を釣りやすくする。

```xml
<Fishing>
  <Water id="River" op="merge" class="Example.NightFishing" />
</Fishing>
```

```csharp
using Resanagia;

namespace Example;

public sealed class NightFishing : Fishing_Behavior
{
    public override int Weight(FishingContext context, WildFood fish, int weight) =>
        (context.Minute < 360 || context.Minute >= 1080) && fish.Name == "ムーントラウト"
            ? weight * 3 : weight;
}
```

`Weight` は投げるときにこの世界の魚種ごとに呼ばれ、戻り値は 0～10000 に収める。成功時、魚を入手または足元に置いた後で `OnCaught` を呼ぶ。ゲーム全体の通知 `GameMod.OnToolUsed` は釣果にかかわらず実際の一投ごとに竿と投げ先を渡し、`task` は `fishing` になる。
