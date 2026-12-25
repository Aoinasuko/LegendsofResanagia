using static Resanagia.Ink;

namespace Resanagia;

internal sealed partial class Adventure
{
    static readonly string[] TitleItems = ["旅を続ける", "新しい世界を紡ぐ", "博物館", "旅の手引き", "オプション", "ゲームを終了"];
    readonly Grid front = new();
    bool painted;
    public void Draw(Grid c)
    {
        c.HighContrast = Settings.HighContrast;
        if (!painted) { Frontispiece.Paint(front); painted = true; }
        if (page == Page.Log) DrawLog(c);
        else if (page == Page.Museum) DrawMuseum(c);
        else if (page == Page.Create) { DrawCreate(c); }
        else if (page == Page.Atlas) DrawAtlas(c);
        else if (page == Page.Floors) DrawFloors(c);
        else if (active && !g.AwaitingHeir) Field(c);
        else
        {
            front.Cells.CopyTo(c.Cells, 0);
            var items = TitleItems;
            for (int j = 0; j < items.Length; j++)
            {
                int y = 22 + j * 3;
                if (j == cursor) { c.Fill(14, y, 38, 1, 0x173340); c.Print(15, y, ">", Aqua); c.Print(50, y, "<", Aqua); }
                c.Center(14, y, 38, items[j], j == 0 && !store.Exists ? Faint : j == cursor ? Aqua : Paper);
            }
            c.Center(8, 40, 51, "[↑↓] 選択    [Enter] 決定    [M] 博物館", Dim);
            c.Print(5, 42, "+  RESANAGIA   /   " + Store.Version, Faint);
            c.Print(112, 42, "[F1]  ヘルプ", Dim);
        }
        if (page == Page.Actions) DrawActions(c);
        if (page == Page.Pause) DrawPause(c);
        if (page == Page.Options) DrawOptions(c);
        if (page == Page.List) DrawList(c);
        if (page is Page.Dead or Page.End)
        {
            bool victory = page == Page.End;
            c.Shade(); c.Box(23, 10, 90, 24, Base, victory ? Gold : Coral);
            c.Center(24, 13, 88, victory ? "*    D    *" : "-    @    -", victory ? Aqua : Dim);
            c.Center(24, 16, 88, victory ? "不 老 不 死 の 血" : "旅 の 終 わ り", victory ? Sun : Coral);
            c.Center(25, 19, 86, victory ? "「汝の力を認めよう。我が血を受け取るがよい」" : $"{g.Year}年、第{g.Generation}代の旅人 {P.Name} は力尽きた。", White);
            c.Center(25, 21, 86, victory ? "リザナギアの試練を越え、不老不死の血を手に入れた。" : RecordText(g.Messages.LastOrDefault() ?? ""), Dim);
            c.Center(25, 24, 86, victory ? $"{P.Name}の名は {g.Name} の歴史に刻まれた。" : "二年後に生きている実子がいれば、その子を次の旅人に選べる。", Paper);
            c.Center(25, 28, 86, victory ? "[Enter] 冒険を続ける" : "[Enter] 二年後の世界へ", Aqua);
            c.Center(25, 30, 86, "[Esc] 保存してタイトルへ", Dim);
        }
        if (signEditor != null)
        {
            c.Shade(); c.Box(20, 17, 96, 12, Base);
            c.Print(26, 19, "看板に記す    /    40 文字まで", Gold);
            c.Print(26, 21, "消去するには空欄で確定し、次の画面で確認します。", Dim);
            c.Print(26, 26, "[Enter] 書き込む    [Esc] 取り消す", Aqua);
        }
        if (notice.Length > 0)
        {
            c.Fill(0, 42, Grid.W, 1, Ink.Panel);
            c.Center(0, 42, Grid.W, notice, Sun, Ink.Panel);
        }
    }
    void DrawCreate(Grid c)
    {
        c.Clear();
        c.Print(7, 2, "+   L E G E N D S    O F    R E S A N A G I A", Gold);
        c.Print(102, 2, succession ? $"{g.Name}    {g.Year}年" : "新たな世界    /    序章", Dim);
        c.Rule(7, 4, 122); c.Print(10, 4, "  旅 人 の 登 録  ", Aqua);
        for (int i = 0; i < Last; i++)
        {
            int y = 6 + i * 3;
            if (succession && i == 8)
            {
                c.Print(13, y, $"継承する世界    {g.Name}    {g.Year}年", Faint);
                continue;
            }
            bool sel = cursor == i;
            if (sel) c.Fill(8, y, 72, 1, Focus);
            c.Print(10, y, sel ? ">" : " ", Aqua);
            c.Print(13, y, Fields[i], sel ? Aqua : Dim);
            c.Print(29, y, Grid.Cut(Value(i), 47), sel ? White : Paper);
            if (options[i].Length > 1) { c.Print(26, y, "<", Faint); c.Print(77, y, ">", Faint); }
        }
        var abilities = SkillDefinitions.All.Select(s => (s.Name, s.For(Value(2)).Rate));
        string Preview(bool strong) => string.Join("・", abilities.Where(s => strong ? s.Rate > 100 : s.Rate < 100)
            .OrderByDescending(s => Math.Abs(s.Rate - 100)).Take(2).Select(s => s.Name).DefaultIfEmpty("なし"));
        c.Print(13, 13, Grid.Cut($"得意  {Preview(true)}", 31), Moss);
        c.Print(46, 13, Grid.Cut($"不得意  {Preview(false)}", 32), Coral);
        c.Fill(8, 36, 72, 2, cursor == Last ? Focus : Base);
        c.Center(8, 36, 72, cursor == Last ? ">   旅立つ   <" : "[Shift+Enter]   旅立つ", cursor == Last ? Aqua : Gold);
        c.Box(84, 6, 45, 32, Base);
        c.Center(85, 8, 43, $"+  {Value(2)}    {Value(9)}  +", Gold);
        c.Center(85, 9, 43, $"種族の平均寿命  {Family.Life(Value(2))}年", Dim);
        string[] face = [
            @"        .-=====-.        ",
            @"      .'///\\\ \ '.      ",
            @"     / // / \\ \ \ \     ",
            @"    / / .'   '._\ \ \    ",
            @"   | / / _   _   \ \ |   ",
            @"   |: ;  o   o    ; :|   ",
            @"   |  |     ^     |  |   ",
            @"   |  '.   ---   .'  |   ",
            @"  / ./--'._____.'.-.  \  ",
            @" .-'===\\       //==='.  ",
            @"// /====\\     //====\ \\",
            @"/ /======\  @  /======\ \"
        ];
        int[] hair = [0x6f8296, Gold, Paper, 0xaf7556, 0x588cca, 0xce6652];
        int[] skin = [0xd6a376, 0xffe4c1, 0xb67851, 0xac6643, 0x93afc7, 0xefbaac];
        int[] eye = [Aqua, Gold, Sky, 0xb4764c, Lilac, Coral];
        for (int y = 0; y < face.Length; y++)
            for (int x = 0; x < face[y].Length; x++)
            {
                var k = face[y][x];
                bool inner = x >= 7 && x <= 16 && y >= 4;
                int color = k == '@' ? Sun : k == 'o' ? eye[choices[3]] : y >= 9 ? 0x65b6b9 : inner ? skin[choices[4]] : hair[choices[5]];
                c.Put(x + 94, y + 11, k, color);
            }
        if (SelectedRace.LongEars) { c.Print(94, 16, "<--", skin[choices[4]]); c.Print(115, 16, "-->", skin[choices[4]]); }
        (int dx, int dy, string extra) = choices[6] switch
        {
            1 => (14, 6, "/"),
            2 => (18, 7, "o"),
            3 => (8, 6, "..    .."),
            4 => (12, 5, "[#]"),
            5 => (6, 0, "V         V"),
            6 => (9, 8, @"\\|||//"),
            7 => (8, 6, "*"),
            _ => (0, 0, "")
        };
        c.Print(94 + dx, 11 + dy, extra, Gold);
        c.Paragraph(88, 24, 37, SelectedRace.Gift, Aqua, 3);
        c.Paragraph(88, 27, 37, AttributesOf(s => SelectedRace.Type.InitialStats[(int)s]), Gold, 2);
        c.Rule(88, 29, 37); c.Paragraph(88, 30, 37, Value(7), Paper, 7);
        c.Center(0, 40, Grid.W, Editing ? "[Enter] 入力を確定    [Esc] 取り消す" : "[↑↓] 項目    [←→] 選択    [Enter] 編集・決定    [R] 外見をおまかせ    [Esc] 戻る", Dim);
    }
    sealed record Row(string Name, string Text, Action? Choose = null, int Color = Paper);
    List<Row> rows = [];
    string title = "", hint = "";
    Action? back, toggle;
    void CloseMenu() { inspectingDetails = false; page = Page.Play; }
    void Open(string name, IEnumerable<Row> items, Action? cancel = null, int selected = 0, string footer = "", Action? tab = null)
    {
        var entries = items.ToList();
        if (entries.Count == 0) entries.Add(new("該当なし", "該当する記録がありません。", null, Dim));
        rows = entries; title = name; cursor = Math.Clamp(selected, 0, rows.Count - 1);
        detailOffset = 0;
        page = Page.List; back = cancel ?? CloseMenu; toggle = tab; hint = footer;
    }
    void Confirm(string heading, string warning, Action yes, Action? no = null)
    {
        Action cancel = no ?? CloseMenu;
        Open(heading, [new("戻る", warning, cancel), new("実行する", warning, yes, Coral)], cancel);
    }
    int detailOffset;
    int TabStep { get; set; } = 1;
    void MenuKey(Keys k, bool shift)
    {
        if (inspectingDetails && rows.Count == 1 && Direction(k).Y != 0)
        {
            detailOffset = Math.Max(0, detailOffset + Direction(k).Y);
            return;
        }
        if (shift && k is Keys.PageUp or Keys.PageDown)
        {
            detailOffset = Math.Max(0, detailOffset + (k == Keys.PageUp ? -12 : 12));
            return;
        }
        detailOffset = 0;
        int dy = Direction(k).Y;
        if (k == Keys.Escape) { back?.Invoke(); return; }
        if (k is Keys.Tab or Keys.Left or Keys.Right)
        {
            TabStep = k == Keys.Left || k == Keys.Tab && shift ? -1 : 1;
            toggle?.Invoke();
            return;
        }
        if (k is Keys.Enter or Keys.Space)
        {
            if (rows[cursor].Choose is { } select) { MenuSignal(); select(); }
            return;
        }
        if (k == Keys.Home) cursor = 0;
        if (k == Keys.End) cursor = rows.Count - 1;
        if (k is Keys.PageUp or Keys.PageDown) cursor = Math.Clamp(cursor + (k == Keys.PageDown ? 26 : -26), 0, rows.Count - 1);
        if (dy != 0) cursor = Cycle(cursor + dy, rows.Count);
    }
    void DrawList(Grid c)
    {
        var current = rows[cursor];
        int count = Math.Clamp(Math.Max(rows.Count, rows.Take(26).Max(r => Grid.Lines(r.Text, 54).Count() + 4)), 12, 26);
        int top = 3 + (26 - count) / 2;
        c.Shade(); c.Box(7, top, 122, count + 12, Base);
        c.Print(11, top + 2, Grid.Cut(title, 95), Gold);
        c.Print(110, top + 2, $"{cursor + 1,6} / {rows.Count}", Dim);
        c.Rule(10, top + 4, 116);
        int scroll = Math.Clamp(cursor - count / 2, 0, Math.Max(0, rows.Count - count));
        int gap = rows.Count <= (count + 1) / 2 ? 2 : 1;
        for (int i = scroll; i < Math.Min(scroll + count, rows.Count); i++)
        {
            int y = top + 6 + (i - scroll) * gap; bool focus = i == cursor;
            if (focus) { c.Fill(10, y, 56, 1, Focus); c.Print(11, y, ">", Aqua); }
            c.Print(13, y, Grid.Cut(rows[i].Name, 52), rows[i].Color);
        }
        int foot = top + 7 + count;
        for (int i = top + 5; i < foot; i++) c.Put(67, i, '│', Line);
        int next = c.Paragraph(71, top + 6, 54, current.Name, current.Color == Paper ? Aqua : current.Color, 4);
        if (!current.Name.EndsWith(current.Text, StringComparison.Ordinal))
        {
            var lines = Grid.Lines(current.Text, 54).ToArray();
            int space = foot - 1 - next;
            if (lines.Length > space)
            {
                space--;
                detailOffset = Math.Clamp(detailOffset, 0, lines.Length - space);
                c.Print(71, foot - 1, $"[Shift+PgUp/Dn] 詳細   {detailOffset + 1}～{detailOffset + space} / {lines.Length}", Dim);
            }
            else detailOffset = 0;
            for (int j = 0; j < space && j + detailOffset < lines.Length; j++)
                c.Print(71, next + 1 + j, lines[j + detailOffset], Paper);
        }
        c.Rule(10, foot, 116);
        c.Print(11, foot + 2, "[↑↓] 選択  [PgUp/Dn] 頁  [Enter] 決定" +
            (hint.Contains("[Esc]") ? "" : "  [Esc] 戻る"), Dim);
        c.Print(70, foot + 2, Grid.Cut(hint, 55), Aqua);
    }
}

