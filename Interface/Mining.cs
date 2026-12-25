using static Resanagia.Ink;

namespace Resanagia;

internal sealed partial class Adventure
{
    void MiningMenu()
    {
        var choices = new List<Row>();
        choices.Add(new("伐採・採掘する", "[D] で方向を待ち受ける。木は伐採斧、岩はつるはし、足元は地表ならショベル、地下ならつるはしを自動で使う。", StartDig, Moss));
        var anvil = Workshop.Benches["anvil"];
        bool near = Smithing.Available(g, anvil);
        foreach (var (ore, count) in Inventory.Stacks(P.Bag.Where(i => i.Identified && !Markets.Unpaid(i) && Mining.IsOre(i))))
        {
            string text = $"{ore.Name} 1 個 → {Workshop.Parts[ore.MaterialId].Name} 1 個\n\n" +
                (near ? "足元か隣の金床を使う。" : "金床が必要。鍛冶屋で借りられる。");
            choices.Add(new($"精錬    {Markets.Tag(ore)}{ore.Name}    × {count}", text, near ? () => Act(() => Mining.Refine(g, ore)) : null, near ? Sky : Dim));
        }
        string tools = string.Join("\n", new[] { Mining.Axe, Mining.Shovel, Mining.Pick }
            .Select(id => Column(ItemDefinitions.All[id].Name, 16) + (Mining.AvailableTool(P, id) == null ? "なし" : "使用可")));
        choices.Add(new("道具と作業の手引き", tools +
            "\n\n市場や鍛冶屋の棚で [G]、店主に [T] で支払う。鍛冶屋で製法も教わることができる。" +
            "\n\n野外で樹木を伐採し、地表にショベルで竪穴を開ける。つるはしで岩を採掘し、地下ではさらに深く掘り進める。" +
            "\n\n鉱石を持って金床のそばで [1] を押すと精錬できる。原石・石材・木材はそのまま使える。", null, Paper));
        choices.Add(new("鉱脈と宝石の分布", "鉱石・宝石が見つかる地表の標高、地層と環境を確認する。", MiningAtlas, Aqua));
        Open($"精錬と地質    /    {Game.LevelName(P.Z)}    /    伐採 Lv {Talents.Level(P, Talent.伐採)}    採掘 Lv {Talents.Level(P, Talent.採掘)}",
            choices, null, 0, "[Tab] 鉱脈と宝石の分布", MiningAtlas);
    }

    void MiningAtlas()
    {
        var top = g.At(P.X, P.Y);
        string Where(Deposit d) => d.Biomes.Length == 0 ? "全域" : string.Join("・", d.Biomes.Select(b => BiomeData.Of(b).Name));
        string Height(Deposit d) => (d.Low, d.High) switch
        {
            (-100, 100) => "制限なし",
            (-100, _) => d.High + " 以下",
            (_, 100) => d.Low + " 以上",
            _ => d.Low + " ～ " + d.High
        };
        Open($"地質図鑑    /    {BiomeData.Of(top.Biome).Name}    標高 {top.Height}    {Game.LevelName(P.Z)}",
            Mining.Minerals.OrderByDescending(d => d.Fits(top, P.Z)).Select(d =>
            {
                bool fits = d.Fits(top, P.Z);
                string range = $"{Game.LevelName(d.MaxZ)} ～ {Game.LevelName(d.MinZ)}";
                string label = $"{d.Glyph}  {Column(d.Name, 16)}  {(fits ? "適地" : "    ")}  {range}";
                string text = $"分布    {range}\n地表の標高    {Height(d)}\n地域    {Where(d)}\n\n" +
                    (fits ? "この土地・この深さで見つかる可能性がある。" : "現在地の標高・地域・深さのいずれかが条件外。") +
                    "\n\n" + (d.Ore ? $"金床で精錬すると{d.Part.Name}になる。" : $"{d.Part.Name}はそのまま製作に使える。") +
                    "\n\n[D] → 方向で隣の岩を採掘。\n[X] で見えている岩を調べる。";
                return new Row(label, text, null, fits ? d.Color : Dim);
            }), MiningMenu, 0, "[Tab] 作業に戻る", MiningMenu);
    }
}
