using static Resanagia.Ink;

namespace Resanagia;

internal sealed partial class Adventure
{
    public Preferences Settings { get; private set; }
    internal Action<bool>? Signal;
    static readonly string[] PauseItems = ["続ける", "ヘルプ", "オプション", "セーブしてタイトルに戻る"];

    void MenuSignal()
    {
        if (Settings.MenuSound) Signal?.Invoke(false);
    }

    void Pause()
    {
        page = Page.Pause;
        cursor = 0;
    }

    void PauseKey(Keys key)
    {
        if (key == Keys.Escape) { CloseMenu(); return; }
        int dy = Direction(key).Y;
        if (dy != 0) cursor = Cycle(cursor + dy, PauseItems.Length);
        if (key == Keys.Home) cursor = 0;
        if (key == Keys.End) cursor = PauseItems.Length - 1;
        if (key is not (Keys.Enter or Keys.Space)) return;
        if (cursor != 3) MenuSignal();
        switch (cursor)
        {
            case 0: CloseMenu(); break;
            case 1: Help(); break;
            case 2: page = Page.Options; break;
            case 3: ToTitle(); break;
        }
    }

    void DrawPause(Grid c)
    {
        c.Shade();
        c.Box(23, 8, 90, 27, Base);
        c.Print(28, 10, "+  一時停止", Gold);
        c.Print(62, 10, Grid.Cut(Date, 46), Dim);
        c.Rule(27, 12, 82);
        for (int i = 0; i < PauseItems.Length; i++)
        {
            int y = 15 + i * 3;
            if (cursor == i)
            {
                c.Fill(27, y - 1, 36, 3, Focus);
                c.Print(29, y, ">", Aqua);
            }
            c.Print(32, y, PauseItems[i], i == cursor ? Aqua : Paper);
        }
        for (int y = 14; y <= 25; y++) c.Put(66, y, '│', Line);
        c.Print(71, 15, "@  " + Grid.Cut(P.Name, 34), Sun);
        c.Print(71, 17, Grid.Cut(Location, 36), Paper);
        c.Print(71, 19, TravelLayer(Here, P.Z), Dim);
        c.Rule(71, 21, 37);
        string description = cursor switch
        {
            0 => "今いる場所から冒険を続けます。",
            1 => "操作方法や記号、旅の手引きを読みます。",
            2 => "音や画面表示を設定し、よく使う行動にキーを追加できます。",
            _ => "現在の世界と旅人を保存します。タイトルの「旅を続ける」から再開できます。"
        };
        c.Paragraph(71, 23, 37, description, Paper, 4);
        c.Rule(27, 28, 82);
        c.Center(24, 30, 88, "[↑↓] 選択      [Enter] 決定      [F1] ヘルプ      [Esc] 続ける", Aqua);
        c.Center(24, 32, 88, Grid.Cut($"{g.Name}    /    世界の種 {g.Seed}    /    第{g.Generation}代", 78), Dim);
    }

    enum SettingTab { Sound, Graphics, Keys }
    static readonly string[] TabNames = ["サウンド", "グラフィック", "キーコンフィグ"];
    SettingTab settingTab;
    readonly int[] settingRows = new int[TabNames.Length];
    bool captureKey;
    internal bool BlockRepeat(Keys key, bool shift)
    {
        if (page == Page.RunDirection || key is Keys.Escape or Keys.Enter or Keys.F1) return true;
        if (page == Page.Play)
            return shift || (Direction(KeypadKey(key)) == (0, 0) && key is not (Keys.Space or Keys.OemPeriod or Keys.Decimal or Keys.NumPad5));
        return page == Page.Options && captureKey || key is Keys.Space or Keys.R or Keys.F or Keys.Tab ||
            InspectKey(key) || LogKey(key);
    }
    int SettingRow => settingRows[(int)settingTab];
    const int ShortcutPage = 15;

    (string Name, string Value, string Info)[] Toggles() => settingTab == SettingTab.Sound ?
    [
        ("メニューの決定音", Settings.MenuSound ? "オン" : "オフ",
            "メニューで項目を決定したときに通知音を鳴らします。"),
        ("セーブの通知音", Settings.SaveSound ? "オン" : "オフ",
            "手動保存と自動保存の結果を音で知らせます。保存に失敗したときは警告音を鳴らします。")
    ] :
    [
        ("画面モード", Settings.Fullscreen ? "全画面" : "ウィンドウ",
            "現在のモニターをいっぱいに使う全画面と、サイズを変えられるウィンドウを切り替えます。"),


        ("補助文字のコントラスト", Settings.HighContrast ? "高い" : "標準",
            "説明やキー案内を明るくします。夜の暗さや視界は変わりません。")
    ];

    bool Apply(Preferences next)
    {
        try { next.Save(store.PreferencesPath); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            notice = "設定を保存できませんでした。変更前の設定を使います。  " + e.Message;
            return false;
        }
        Settings = next;
        return true;
    }

    void CaptureShortcut(Keys key, bool shift)
    {
        if (key == Keys.Escape) { captureKey = false; return; }
        if (key is Keys.ShiftKey or Keys.ControlKey or Keys.Menu) return;
        var (name, command) = Shortcuts.Actions[SettingRow];
        var shortcut = key | (shift ? Keys.Shift : Keys.None);
        var bindings = new Dictionary<Keys, Keys>(Settings.Bindings);
        string reason = Shortcuts.Assign(bindings, command, shortcut);
        if (reason != "") { notice = reason; return; }
        if (!Apply(Settings with { Bindings = bindings })) return;
        captureKey = false;
        notice = $"{name}に {Shortcuts.Label(shortcut)} を追加しました。";
        MenuSignal();
    }

    void OptionsKey(Keys key, bool shift)
    {
        if (key == Keys.Escape) { page = active ? Page.Pause : Page.Title; return; }
        if (key is Keys.Left or Keys.Right or Keys.Tab)
        {
            int step = key == Keys.Left || key == Keys.Tab && shift ? -1 : 1;
            settingTab = (SettingTab)Cycle((int)settingTab + step, TabNames.Length);
            return;
        }
        bool keyboard = settingTab == SettingTab.Keys;
        int count = keyboard ? Shortcuts.Actions.Length : Toggles().Length;
        ref int row = ref settingRows[(int)settingTab];
        if (key == Keys.Home) row = 0;
        if (key == Keys.End) row = count - 1;
        if (key is Keys.PageUp or Keys.PageDown)
            row = Math.Clamp(row + (key == Keys.PageUp ? -ShortcutPage : ShortcutPage), 0, count - 1);
        int dy = Direction(key).Y;
        if (dy != 0) row = Cycle(row + dy, count);
        if (keyboard)
        {
            if (key is Keys.Enter or Keys.Space) captureKey = true;
            if (key is Keys.Delete or Keys.Back)
            {
                var bindings = new Dictionary<Keys, Keys>(Settings.Bindings);
                if (bindings.Remove(Shortcuts.Actions[row].Command) && Apply(Settings with { Bindings = bindings }))
                    notice = "追加キーを解除しました。";
            }
            if (key == Keys.R && shift && Settings.Bindings.Count != 0)
            {
                void Return() { page = Page.Options; cursor = active ? 2 : 4; }
                Confirm("追加キーを初期化", "すべての追加キーを解除します。基本キーは残ります。", () =>
                {
                    if (Apply(Settings with { Bindings = [] })) notice = "追加キーを初期化しました。";
                    Return();
                }, Return);
            }
            return;
        }
        if (key is not (Keys.Enter or Keys.Space)) return;
        var next = (settingTab, row) switch
        {
            (SettingTab.Sound, 0) => Settings with { MenuSound = !Settings.MenuSound },
            (SettingTab.Sound, _) => Settings with { SaveSound = !Settings.SaveSound },
            (SettingTab.Graphics, 0) => Settings with { Fullscreen = !Settings.Fullscreen },

            _ => Settings with { HighContrast = !Settings.HighContrast }
        };
        if (Apply(next)) MenuSignal();
    }

    void DrawOptions(Grid c)
    {
        c.Shade();
        c.Box(11, 3, 114, 38, Base);
        c.Print(16, 5, "+  オプション", Gold);
        c.Print(87, 5, "変更は自動で保存されます", Dim);
        for (int i = 0; i < TabNames.Length; i++)
        {
            int x = 16 + i * 35;
            bool selected = (int)settingTab == i;
            c.Fill(x, 8, 34, 2, selected ? Focus : Ink.Panel);
            c.Center(x, 8, 34, TabNames[i], selected ? Aqua : Dim);
            c.Rule(x, 9, 34, selected ? Aqua : Line);
        }
        if (settingTab == SettingTab.Keys) DrawShortcuts(c);
        else
        {
            var items = Toggles();
            for (int i = 0; i < items.Length; i++)
            {
                int y = 13 + i * 4;
                if (i == SettingRow)
                {
                    c.Fill(16, y - 1, 104, 3, Focus);
                    c.Print(18, y, ">", Aqua);
                }
                c.Print(22, y, items[i].Name, i == SettingRow ? Aqua : Paper);
                c.Center(88, y, 27, items[i].Value, i == SettingRow ? Sun : Paper);
            }
            c.Rule(16, 25, 104);
            c.Paragraph(19, 27, 96, items[SettingRow].Info, Paper, 3);
            string info = settingTab == SettingTab.Sound
                ? "Windows の通知音を使用します。音量は Windows の設定に従います。"
                : "画面表示の設定はタイトルと次の冒険でも使われます。";
            c.Paragraph(19, 32, 96, info, Dim, 2);
        }
        c.Rule(16, 36, 104);
        c.Center(12, 38, 112, captureKey ? "追加するキーを押してください。    [Esc] 入力を取り消す" :
            "[←→ / Tab] タブ切替     [↑↓] 選択     [Enter] 変更     [Esc] 戻る", Aqua);
    }

    void DrawShortcuts(Grid c)
    {
        int count = Shortcuts.Actions.Length;
        int first = Math.Clamp(SettingRow - ShortcutPage / 2, 0, count - ShortcutPage);
        c.Print(20, 12, "行動", Dim);
        c.Print(45, 12, "基本キー", Dim);
        c.Print(60, 12, "追加キー", Dim);
        c.Print(81, 12, $"{SettingRow + 1} / {count}     [PgUp/Dn] 頁", Dim);
        c.Rule(16, 13, 104);
        for (int i = first; i < first + ShortcutPage; ++i)
        {
            int y = 15 + i - first;
            var (name, cmd) = Shortcuts.Actions[i];
            bool selected = i == SettingRow;
            if (selected)
            {
                c.Fill(16, y, 58, 1, Focus);
                c.Print(17, y, ">", Aqua);
            }
            c.Print(20, y, Grid.Cut(name, 24), selected ? Aqua : Paper);
            c.Print(45, y, Shortcuts.Label(cmd), Dim);
            bool assigned = Settings.Bindings.TryGetValue(cmd, out var added);
            c.Print(60, y, selected && captureKey ? "入力待ち" : assigned ? Shortcuts.Label(added) : "─",
                selected && captureKey ? Sun : assigned ? Moss : Dim);
            c.Put(76, y, '│', Line);
        }
        c.Print(81, 15, captureKey ? "キー入力待ち" : "フィールドの追加キー", captureKey ? Sun : Gold);
        c.Paragraph(81, 17, 38, "基本キーはそのまま使えます。選んだ行動にもう１つキーを設定できます。", Paper, 5);
        c.Paragraph(81, 23, 38, Shortcuts.Allowed, Aqua, 4);
        c.Print(81, 28, $"設定済み    {Settings.Bindings.Count} 件", Dim);
        c.Rule(16, 31, 104);
        c.Center(16, 33, 104, captureKey ? "使用中のキーは割り当てられません。" :
            "[Delete] 追加キーを解除       [Shift+R] すべて解除       [Home / End] 先頭・末尾", Paper);
    }
}
