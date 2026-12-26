# XML・DLL 拡張の基本

開発版 21 で導入した仕組みと、開発版 22 で更新した作例を紹介する。[最新の 32 項目の対応表](ModExpansion22.md)から分野別の仕様を確認できる。

[MOD の有効化と再起動](Modding.md)　｜　[イベントと API](ModHooks.md)　｜　[本体の定義一覧](Data.md)　｜　[開発版 20 の調査](ModExpansionAudit.md)

## XML だけで斧を追加する

[SampleMods/RangerTools](../SampleMods/RangerTools) を Mods にフォルダごと置く。タイトルの **D** から有効にし、**R → Y** で再起動する。鍛冶屋の棚で「山守の斧」を取り、店主と会計を済ませる。木の隣で **Shift+D → 木の方角** と入力する。

| ファイル | 山守の斧の例 | 動作 |
| --- | --- | --- |
| [Items.xml](../SampleMods/RangerTools/XML/Items.xml) | `id="rangerAxe" material="iron" power="4"` | 品目・材質・基本性能を定義 |
| [ShopStocks.xml](../SampleMods/RangerTools/XML/ShopStocks.xml) | `shops="Smith" item="rangerAxe" count="1" chance="100"` | 開店と再入荷で毎回 1 本を追加 |
| [ToolUses.xml](../SampleMods/RangerTools/XML/ToolUses.xml) | `id="rangerAxe" uses="Fell" targets="wood" efficiency="180" wear="2"` | 性能評価が 180% になり、伐採が成功すると耐久が 2 減る |

`uses` は伐採 Fell、地表の掘削 Dig、岩・地下の採掘 Mine を空白で区切る。未精算、未鑑定、破損、唯一品を除く。道具の威力・レベル・希少度から出した評価に効率を掛け、適合する中で最も高いものを選ぶ。作業時間には身体能力・技能・速度も影響する。中断時は耐久を消費しない。柱の撤去にも同じ判定を使う。

[入荷表](../XML/ShopStocks.xml) の `shops` は Market、Smith、Magic、Tavern など既存の施設名を空白で区切る。行ごとに入荷率 0～100%、個数 1～99 を指定する。複数材質の品は `material` で材質 ID を選べる。`rarity` には Common、Uncommon、Rare、Epic、Legendary を指定できる。標準の旅の手帳は入荷する品質ごとに行を分け、基準価格に順に 1、2、4、8、16 倍の倍率を掛ける。唯一品の指定はできない。勝利報酬は指定できない。抽選を通過した行に `class` があれば `Stock_Behavior.Quantity` が 0～99 に調整する。全体の追加・変更は `GameMod.OnDelivery` で店主の袋を編集する。再入荷の際、店主の私物は別途退避されている。

ルートの `minDays`、`maxDays` は性格補正を含めた次回入荷の最短・最長日数、`unknown` は武器・防具・薬・魔法書・巻物・魔法杖の未鑑定率。専門職による既存の品揃えや地方の発明品は引き続き各生成処理が作る。

## 独自の表を登録する

[SunCharm](../SampleMods/SunCharm/SunCharm.cs) は贈り物を [SunCharm.Offerings.xml](../SampleMods/SunCharm/XML/SunCharm.Offerings.xml) から選ぶ。起動時、許可した DLL の `GameMod.RegisterDefinitions` でファイル名から拡張子を除いた名前・ルート・読込処理を登録する。

```csharp
public override void RegisterDefinitions(ModRegistry registry) =>
    registry.Table("SunCharm.Offerings", "Offerings", table =>
    {
        var gift = table.Elements("Gift").Single(e => (string?)e.Attribute("id") == "first");
        itemId = (string?)gift.Attribute("item") ?? throw new InvalidDataException("item");
    });
```

ファイル名は英字で開始し、英数字、点、ハイフン、下線を使える。本体の表や別の登録名との重複は不可。同名の XML を有効なパック順に合成する。ファイルがなければ空のルートを渡す。読込処理は本体の定義がそろった後、`OnDefinitionsLoaded` 前に実行する。独自表の参照や値の検査は登録側で行う。別の MOD から贈り物を変える場合は前提に SunCharm を指定し、同名のファイルを以下の内容で用意する。

```xml
<Offerings>
  <Gift id="first" op="merge" item="torch"/>
</Offerings>
```

本体定義のクラス固有の設定は、`class` を持つ行の子に `<ModSettings interval="12"/>` のように 1 件だけ書ける。設定は `Configure(XElement)` へ渡る。[先天能力の例](../SampleMods/SunCharm/XML/Passives.xml)では魔力回復の間隔をここで指定する。

## 行動と NPC

- [Actions.xml の例](../SampleMods/SunCharm/XML/Actions.xml)の「日光浴」は Tab の行動一覧、検索、お気に入りに対応する。グループは Explore、Items、Society、Craft、Records から選ぶ。`nearby="true"` なら実行可能な時だけ Enter の一覧にも出る。翻訳は [Language/English/XML/Actions.xml](../SampleMods/SunCharm/Language/English/XML/Actions.xml) を使う。
- `Action_Behavior.Unavailable` は実行可能なら空文字、実行できない場合は理由を返す。表示と実行直前の両方で評価されるため、状態を変えない。`Execute` が true のときだけ本体が行動時間を進める。
- `Item_Usable.NpcScore` で戦闘中・要治療時の優先度を返す。既定の 0 は不使用。正の場合に候補に加わり、選ばれると `OnNpcUse` に敵または null が渡る。既定では `OnUse` を共用する。消費と成功通知は本体が処理する。取消時は消費されない。
- [釣り](Fishing.md)と鮮魚依頼は本体に含まれる。技能の追加、魚種ごとの抽選、釣り上げた時の特別処理にそれぞれ拡張口がある。

## 定義の照会と再現性

- `ModApi.ReadDefinitions("Items")` は合成済み XML を読み直す。戻り値の変更は本体に反映されない。繰り返し使う値は定義読込時に取り出す。
- `ModApi.RandomFor(game, "MyMod.Festival", site.Id, game.Year)` で本体の乱数を進めず、世界・用途・対象・回数に応じた乱数列を取得できる。年次イベントには `OnYearStarted`、`OnYearEnded` を使う。生成中の 1～500 年と、通常プレイ・死亡後 2 年の進行を区別できる。生成途中は主人公や全施設がまだ揃っていない。
- `ModApi.ShowSpell` と `ShowBurst` は画面効果だけを予約する。[射線と演出](Targeting.md)を参照。
- 合成時の属性変更元を記録する。異なる MOD が同じ属性を異なる値で上書きしたら `--validate-data` の報告に警告を出し、後の値を使う。明示的な競合指定は有効化を止める。
- 冒険には有効なデータ・DLL の構成と、番号で保存するバイオーム・構造物の定義順を記録する。国の政体は語彙の Word ID で記録し、国名の翻訳から判定しない。保存データに関わる MOD の変更では版を上げる。

## 確認範囲

上記 2 例を有効にして `dotnet run --project src -c Release -- --check-mods` を実行すると、購入・使用・耐久・再入荷・保存、独自の定義・行動、NPC による使用を確認できる。標準設定に戻した後に本体の総合テストを行う。

開発版 20 の調査にある全 32 候補のうち、開発版 21 は共通基盤、店と道具、釣りと依頼、行動追加、射撃と演出、年次・装備通知を中心に対応した。開発版 22 で[戦利品と物語](ModJourney.md)、[施設と歴史事件](ModSociety.md)、[地形と建築](ModWorld.md)、[戦闘と術](ModCombat.md)などに対応範囲を広げた。
