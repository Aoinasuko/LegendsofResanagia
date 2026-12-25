# BGM の再生と追加

タイトルまたは Esc の **オプション → サウンド** に進む。**C** で BGM のオン・オフ、**D** で 10% 刻みの音量を選べる。初期設定はオン、60%。通知音と Windows 全体の音量は変わらない。

## 標準の選曲

| 場面 | 条件 | 曲数 |
| --- | --- | ---: |
| タイトル・キャラクター作成 | タイトルから作成に移っても同じ曲を続ける。後継者の選択も含む | 1 |
| 朝 | 6 時から正午まで | 10 |
| 昼 | 正午から 18 時まで | 10 |
| 夜 | 18 時から翌朝 6 時まで | 10 |
| 戦闘 | 戦える敵が視界内の 8 マス以内にいるか、直近に交戦した | 5 |
| ゲームオーバー | 旅人が死亡してから世代を交代するまで | 1 |

味方とそれ以外の生物が攻撃を交わすと、敵が見えなくなっても攻撃から 4 ターンは戦闘曲が優先される。近接や弓は外れたときも数える。死亡時は戦闘曲から専用曲へ切り替える。メニューを開いたり閉じたりしても同じ場面なら曲を続ける。

曲順は世界生成や戦闘に使う乱数とは独立している。同じ候補が続く間はシャッフルした曲を一巡してから再抽選する。曲が複数あるときは一巡の境目でも同じ曲を連続させない。標準で 350 ミリ秒かけて音量を下げ、次の曲を 350 ミリ秒かけて立ち上げる。

## 配布ファイルと出典

```text
LegendsOfResanagia.exe
credits.txt
CoreData/
  XML/Bgm.xml
  Language/
  Sound/Bach/85.mid
Mods/
  ModList.xml
```

[Mutopia Project](https://www.mutopiaproject.org/collections.html) が Public Domain と表示するバッハの MIDI を 37 曲収録。底本は [Bach-Gesellschaft Ausgabe](https://imslp.org/wiki/Bach-Gesellschaft_Ausgabe_(Bach,_Johann_Sebastian)) の第 III 巻、第 XIII 巻第 2 部、第 XIV 巻。曲名、BWV 番号、担当者と各曲の参照先は [credits.txt](../credits.txt) に記載した。[配布元の利用条件](https://www.mutopiaproject.org/legal.html#publicdomain)

開発時はリポジトリ直下で `./Tools/Get-Soundtrack.ps1` を実行すると、配布に使ったファイルを `Ref/Sound/Bach` に取得する。ファイルのハッシュを照合し、一致しない既存ファイルは上書きしない。外部素材を置く `Ref` は Git 管理外。ビルド時に [XML/Bgm.xml](../XML/Bgm.xml) と音源をそれぞれ `CoreData/XML` と `CoreData/Sound` にコピーする。配布版では取得作業もネット接続も不要。

## XML で曲を追加する

例として `Mods/Wayfarer/Mod.xml` に `<Mod id="Wayfarer" name="旅の音楽" version="1"/>` と書く。自分で用意した曲を `Mods/Wayfarer/Sound/dawn.mid` と `Mods/Wayfarer/Sound/caves/deep.mid` に置く。[MOD の導入と切り替え](Modding.md)も参照。

`Mods/Wayfarer/XML/Bgm.xml` を次のようにすると、朝の曲が 1 曲増え、地下 2 階以深では時間帯の曲より洞窟の曲を優先する。

```xml
<Bgm>
  <Playlist id="Morning" op="merge">
    <Track id="Wayfarer.Dawn" file="dawn.mid"/>
  </Playlist>
  <Playlist id="Wayfarer.Cave" scenes="World" maxZ="-2" priority="30">
    <Track id="Wayfarer.Deep" file="caves/deep.mid"/>
  </Playlist>
</Bgm>
```

- `file` はその属性を定義した MOD 自身の `Sound` からの相対パス。絶対パスや `..` は使用不可。既存のリストに曲を追加しても元の曲の検索先は変わらない。
- `Playlist` の `id` は全体で、`Track` の `id` はリスト内で一意にする。既存のリストや曲を変更するときは `op="merge"`、置換は `op="replace"`、削除は `op="remove"` を使う。
- `scenes` には `Title`、`Creation`、`World`、`GameOver` のいずれかを指定。複数はカンマ区切り。時間・階層・交戦条件は通常 `World` で使う。
- `startHour` は開始時刻を含み、`endHour` は終了時刻を含まない。例として `startHour="18" endHour="6"` は夜間。両方を省略すると終日。
- `minZ` と `maxZ` は両端を含む。地上は 0、地下は負の数。範囲は −100～100。 `combat` は `true` で戦闘時、`false` で非戦闘時、省略で両方。
- 条件を全て満たし、再生候補のあるリストで最大の `priority` を採用。同順位なら候補を合わせる。標準は戦闘 100、それ以外 0。設定範囲は −10000～10000。
- ルートの `fadeMs` はフェード片側の長さを 0～5000 ミリ秒で指定する。全リスト共通。
- DLL を使わず定義が `Bgm.xml` だけの MOD は、世界の保存に必要な MOD 一覧に含めない。

## DLL で条件を追加する

[DLL MOD の構成](ModHooks.md)に従い、公開クラスを `Bgm_Behavior` から派生させる。次の例では、XML の時間条件に加えて DLL が階層を判定する。

```xml
<Bgm>
  <Playlist id="Wayfarer.DeepDay" scenes="World" startHour="6" endHour="18"
            priority="30" class="Example.Music_Deep">
    <ModSettings depth="2"/>
    <Track id="Wayfarer.Day" file="caves/deep.mid"/>
  </Playlist>
</Bgm>
```

```csharp
using Resanagia;
using System.Xml.Linq;

namespace Example;

public sealed class Music_Deep : Bgm_Behavior
{
    int depth;

    public override void Configure(XElement definition)
    {
        depth = (int?)definition.Element("ModSettings")?.Attribute("depth") ?? 2;
    }

    public override bool CanPlay(BgmContext context) => context.Z <= -depth;
}
```

`CanPlay` は描画更新や曲の終了時にも呼ばれる。状態を読み取るだけにし、ゲームの乱数やターンを進めない。引数から `Scene`、`World`、`Hour`、`Z`、`InCombat` を参照できる。タイトルと作成時は `World` が null。例外を投げた条件はその起動中は無効になる。DLL を使う場合は通常の [許可と保存構成](Modding.md) が適用される。

## 再生方式と検証

[再生条件](../src/Engine/Audio/Bgm.cs) と [選曲処理](../src/Engine/Audio/Soundtrack.cs) はゲーム側で実行する。[MIDI の解析](../src/Engine/Audio/MidiSequence.cs) と [WinMM への送信](../src/Engine/Audio/MidiPlayer.cs) は専用スレッドで行う。標準 MIDI ファイル形式 0・1、拡張子 `.mid`・`.midi`、最大 8 MiB。システムエクスクルーシブは送信しない。

見つからない曲や読み込めない曲は候補から外す。Windows に MIDI 出力機器がない場合も無音でプレイできる。音源を追加したら再起動する。検証用ソースのある環境では `dotnet run --project src -c Release -- --check-bgm` で全曲の長さ、WinMM への無音出力、場面・時刻・戦闘・死亡と世代交代、曲の探索範囲を検証できる。
