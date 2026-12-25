using static Resanagia.Ink;

namespace Resanagia;

internal sealed partial class Adventure
{
    List<Exhibit> exhibits = [];
    int exhibitScroll;
    bool showOrigin, removing;

    void RegisterItem(Item item)
    {
        try
        {
            notice = store.Museum.Register(g, item, Symbol(item), ItemText(item, true))
                ? "博物館に記録しました。現物は手元に残ります。" : "この品はすでに博物館に登録されています。";
        }
        catch (Exception ex) { notice = "登録失敗  " + ex.Message; }
    }

    void VisitMuseum(int index = 0)
    {
        try { exhibits = store.Museum.Read(); }
        catch (Exception ex) { notice = "博物館の読込失敗  " + ex.Message; return; }
        page = Page.Museum;
        cursor = Math.Clamp(index, 0, Math.Max(0, exhibits.Count - 1));
        showOrigin = removing = false;
        exhibitScroll = 0;
    }

    string[] ExhibitLines() => Grid.Lines(showOrigin ? exhibits[cursor].Origin : exhibits[cursor].Details, 67).ToArray();

    void MuseumKey(Keys k)
    {
        if (removing)
        {
            removing = false;
            if (k == Keys.Y)
            {
                try { store.Museum.Remove(exhibits[cursor]); VisitMuseum(cursor); }
                catch (Exception ex) { notice = "削除失敗  " + ex.Message; }
            }
            return;
        }
        if (k == Keys.Escape) { page = Page.Title; cursor = 2; return; }
        if (exhibits.Count == 0) return;
        if (k == Keys.Delete) { removing = true; return; }
        if (k is Keys.PageUp or Keys.PageDown)
        {
            exhibitScroll = Math.Clamp(exhibitScroll + (k == Keys.PageDown ? 20 : -20), 0, Math.Max(0, ExhibitLines().Length - 21));
            return;
        }
        if (k is Keys.Tab or Keys.Enter or Keys.Left or Keys.Right) showOrigin = !showOrigin;
        else if (k == Keys.Home) cursor = 0;
        else if (k == Keys.End) cursor = exhibits.Count - 1;
        else cursor = Cycle(cursor + Direction(k).Y, exhibits.Count);
        exhibitScroll = 0;
    }

    void DrawMuseum(Grid c)
    {
        c.Clear();
        c.Box(3, 1, 130, 41, Base);
        c.Print(8, 3, "+   リ ザ ナ ギ ア 博 物 館", Gold);
        c.Print(65, 3, "R E S A N A G I A    /    C O L L E C T I O N", Faint);
        c.Print(117, 3, $"{exhibits.Count,6} 点", Dim);
        c.Rule(6, 5, 124);
        if (exhibits.Count == 0)
        {
            c.Center(5, 16, 126, "─   ◇   ─", Gold);
            c.Center(5, 20, 126, "まだ展示品がありません", Paper);
            c.Center(5, 23, 126, "旅で出会った唯一品を鑑定し、持ち物から「博物館に登録」を選びましょう。", Dim);
            c.Center(5, 25, 126, "新しい世界を紡いでも、ここに記録した品は残ります。", Dim);
        }
        else
        {
            for (int y = 6; y < 38; y++) c.Put(55, y, '│', Line);
            c.Print(8, 7, $"収蔵目録    {cursor + 1} / {exhibits.Count}", Gold);
            int first = Math.Clamp(cursor - 4, 0, Math.Max(0, exhibits.Count - 9));
            for (int j = first; j < Math.Min(first + 9, exhibits.Count); j++)
            {
                var record = exhibits[j];
                int y = 10 + (j - first) * 3;
                bool selected = j == cursor;
                if (selected) c.Fill(6, y, 48, 2, Focus);
                c.Print(8, y, $"{(selected ? '>' : ' ')} {record.Glyph} ", selected ? Aqua : Gold);
                c.Print(12, y, Grid.Cut(record.Name, 41), selected ? Sun : Paper);
                c.Print(12, y + 1, Grid.Cut($"{record.World}   第{record.Generation}代   {record.Owner}", 41), Dim);
            }
            var entry = exhibits[cursor];
            c.Print(60, 7, Grid.Cut(entry.Name, 68), Coral);
            c.Print(60, 9, Grid.Cut($"{entry.World}   種 {entry.Seed}   {entry.Year}年   第{entry.Generation}代  {entry.Owner}", 68), Dim);
            c.Rule(60, 11, 68);
            c.Print(60, 11, showOrigin ? "  品物の記録      ◆ 製作の歴史  " : "  ◆ 品物の記録      製作の歴史  ", Aqua, Base);
            var lines = ExhibitLines();
            for (int i = 0; i < 21 && i + exhibitScroll < lines.Length; i++)
                c.Print(60, 13 + i, lines[i + exhibitScroll], i == 0 && exhibitScroll == 0 ? Sun : Paper);
            if (lines.Length > 21) c.Print(60, 35, $"[PgUp/Dn] 本文   {exhibitScroll + 1} ～ {Math.Min(exhibitScroll + 21, lines.Length)} / {lines.Length}", Dim);
        }
        c.Rule(6, 38, 124);
        c.Center(5, 40, 126, removing ? "展示記録だけを削除しますか？   [Y] 削除    [Esc] 戻る" :
            exhibits.Count == 0 ? "[Esc]  タイトルへ" : "[↑↓] 展示を選択    [Tab] 記録と歴史    [Del] 登録を外す    [Esc] タイトルへ", removing ? Coral : Aqua);
    }
}
