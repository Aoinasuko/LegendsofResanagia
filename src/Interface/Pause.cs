using static Resanagia.Ink;

namespace Resanagia;

internal sealed partial class Adventure
{
    public Preferences Settings { get; private set; }
    internal Action<bool>? Signal;
    static readonly string[] PauseItems = [Loc.T("UI.Pause.Resume"), Loc.T("UI.Pause.Help"), Loc.T("UI.Pause.Options"), Loc.T("UI.Pause.SaveAndQuit")];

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
        if (key is >= Keys.A and <= Keys.Z)
        {
            int choice = MenuLetters.Index(key, PauseItems.Length);
            if (choice < 0) return;
            cursor = choice;
            key = Keys.Enter;
        }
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
            case 2: optionDetail = 0; page = Page.Options; break;
            case 3: ToTitle(); break;
        }
    }

    void DrawPause(Grid c)
    {
        ListHead(c, Loc.T("UI.Pause.DrawPause.01"), Date, 1, 1, cursor + 1, PauseItems.Length);
        for (int i = 0; i < PauseItems.Length; i++) ListLine(c, i, PauseItems[i], cursor == i);
        ReadPane(c, "@  " + P.Name, SplitText(Location + "\n" + TravelLayer(Here, P.Z) + "\n" +
            Loc.T("UI.Pause.DrawPause.07", g.Name, g.Seed, g.Generation)));
        Guide(c, PauseItems.Length, false, false, true, extra: Ui("Help"));
    }

    enum SettingTab { Sound, Graphics, Keys, Mods }
    static readonly string[] TabNames = [Loc.T("UI.Options.Sound"), Loc.T("UI.Options.Graphics"),
        Loc.T("UI.Options.Keys"), .. DisplayRules.Options.Count > 0 ? new[] { "MOD" } : Array.Empty<string>()];
    SettingTab settingTab;
    readonly int[] settingRows = new int[TabNames.Length];
    bool captureKey;
    internal bool BlockRepeat(Keys key, bool shift)
    {
        if (PendingInput) return true;
        // A held menu key must not also activate a row on the next screen.
        if (key is >= Keys.A and <= Keys.Z &&
            page is Page.Title or Page.Create or Page.Pause or Page.Options or Page.List or Page.Actions
                or Page.Floors or Page.Dead or Page.End or Page.Museum or Page.Mods) return true;
        if (page is Page.RunDirection or Page.SquareDirection || key is Keys.Escape or Keys.Enter or Keys.F1) return true;
        if (page == Page.Play)
            return shift || (Direction(KeypadKey(key)) == (0, 0) && key is not (Keys.Space or Keys.OemPeriod or Keys.Decimal or Keys.NumPad5));
        return page == Page.Options && captureKey || key is Keys.Space or Keys.R or Keys.F or Keys.Tab ||
            InspectKey(key) || LogKey(key);
    }
    int SettingRow => settingRows[(int)settingTab];
    const int ShortcutPage = 15;
    const int TogglePage = 10;

    (string Name, string Value, string Info)[] Toggles() => settingTab == SettingTab.Mods ?
        DisplayRules.Options.Select(o => (o.Name, Loc.T(DisplayRules.Enabled(o.Id) ? "UI.Pause.Toggles.02" : "UI.Pause.Toggles.03"), o.Info)).ToArray()
        : settingTab == SettingTab.Sound ?
    [
        (Loc.T("UI.Pause.Toggles.01"), Settings.MenuSound ? Loc.T("UI.Pause.Toggles.02") : Loc.T("UI.Pause.Toggles.03"), ""),
        (Loc.T("UI.Pause.Toggles.05"), Settings.SaveSound ? Loc.T("UI.Pause.Toggles.02") : Loc.T("UI.Pause.Toggles.03"),
            Loc.T("UI.Pause.Toggles.06")),
        (Loc.T("Settings.Music"), Loc.T(Settings.Music ? "UI.Pause.Toggles.02" : "UI.Pause.Toggles.03"),
            Loc.T("Settings.Music.Help")),
        (Loc.T("Settings.Music.Volume"), $"{Settings.MusicVolume}%", Loc.T("Settings.Music.Volume.Help"))
    ] :
    [
        (Loc.T("UI.Pause.Toggles.07"), Settings.Fullscreen ? Loc.T("UI.Pause.Toggles.08") : Loc.T("UI.Pause.Toggles.09"), ""),
        (Loc.T("UI.Pause.Toggles.11"), Settings.HighContrast ? Loc.T("UI.Pause.Toggles.12") : Loc.T("UI.Pause.Toggles.13"),
            Loc.T("UI.Pause.Toggles.14")),
        (Loc.T("Settings.Language"), Loc.DisplayName(Settings.Language), Loc.T("Settings.Restart"))
    ];

    bool Apply(Preferences next)
    {
        try { next.Save(store.PreferencesPath); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            notice = Loc.T("UI.Pause.Apply.01") + e.Message;
            return false;
        }
        Settings = next;
        DisplayRules.Use(Settings);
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
        notice = Loc.T("UI.Pause.CaptureShortcut.01", name, Shortcuts.Label(shortcut));
        MenuSignal();
    }

    int optionDetail;
    readonly Dictionary<(SettingTab Tab, int First), int> savedSettings = [];
    List<(SettingTab Tab, int First)> SettingPages()
    {
        var pages = new List<(SettingTab, int)>();
        for (int i = 0; i < TabNames.Length; i++)
        {
            var tab = (SettingTab)i;
            int count = tab switch
            {
                SettingTab.Keys => Shortcuts.Actions.Length,
                SettingTab.Mods => DisplayRules.Options.Count,
                _ => 1
            };
            for (int j = 0; j < count; j += tab == SettingTab.Keys ? ShortcutPage : TogglePage)
                pages.Add((tab, j));
        }
        return pages;
    }

    void OptionsKey(Keys key, bool shift)
    {
        if (key == Keys.Escape) { page = active ? Page.Pause : Page.Title; return; }
        if (Direction(key).X != 0)
        {
            optionDetail = Cycle(optionDetail + Direction(key).X, SettingsInfo().Length);
            return;
        }
        optionDetail = 0;
        bool keyboard = settingTab == SettingTab.Keys;
        int count = keyboard ? Shortcuts.Actions.Length : Toggles().Length;
        int pageSize = keyboard ? ShortcutPage : TogglePage;
        ref int row = ref settingRows[(int)settingTab];
        int start = MenuLetters.Start(row, pageSize);
        if (IsTurn(key))
        {
            var pages = SettingPages();
            savedSettings[(settingTab, start)] = row;
            int step = Step(key, shift);
            int index = key == Keys.Tab ? Cycle(pages.IndexOf((settingTab, start)) + step, pages.Count) :
                pages.IndexOf(((SettingTab)Cycle((int)settingTab + step, TabNames.Length), 0));
            var next = pages[index];
            settingTab = next.Tab;
            settingRows[(int)settingTab] = savedSettings.GetValueOrDefault(next, next.First);
            return;
        }
        if (!shift && key is >= Keys.A and <= Keys.Z)
        {
            int choice = MenuLetters.Index(key, Math.Min(pageSize, count - start));
            if (choice < 0) return;
            row = start + choice;
            key = Keys.Enter;
        }
        row = MoveRow(key, row, start, Math.Min(pageSize, count - start));
        if (keyboard)
        {
            if (key is Keys.Enter or Keys.Space) captureKey = true;
            if (key is Keys.Delete or Keys.Back)
            {
                var bindings = new Dictionary<Keys, Keys>(Settings.Bindings);
                if (bindings.Remove(Shortcuts.Actions[row].Command) && Apply(Settings with { Bindings = bindings }))
                    notice = Loc.T("UI.Pause.OptionsKey.01");
            }
            if (key == Keys.R && shift && Settings.Bindings.Count != 0)
            {
                void Return() { page = Page.Options; cursor = active ? 2 : 4; }
                Confirm(Loc.T("UI.Pause.OptionsKey.02"), Loc.T("UI.Pause.OptionsKey.03"), () =>
                {
                    if (Apply(Settings with { Bindings = [] })) notice = Loc.T("UI.Pause.OptionsKey.04");
                    Return();
                }, Return);
            }
            return;
        }
        if (key is not (Keys.Enter or Keys.Space)) return;
        if (settingTab == SettingTab.Mods)
        {
            var keyId = DisplayRules.Options[row].Id;
            var settings = new Dictionary<string, bool>(Settings.ModOptions) { [keyId] = !DisplayRules.Enabled(keyId) };
            if (Apply(Settings with { ModOptions = settings })) MenuSignal();
            return;
        }
        if (settingTab == SettingTab.Sound && row == 3 || settingTab == SettingTab.Graphics && row == 2)
        {
            void Return() { page = Page.Options; cursor = active ? 2 : 4; }
            if (settingTab == SettingTab.Sound)
                Open(Loc.T("Settings.Music.Volume"), Enumerable.Range(1, 10).Select(n => new Row($"{n * 10}%",
                    "", () => { Apply(Settings with { MusicVolume = n * 10 }); Return(); })),
                    Return, Settings.MusicVolume / 10 - 1);
            else
                Open(Loc.T("Settings.Language"), Loc.Languages.Select(id => new Row(Loc.DisplayName(id),
                    Loc.T("Settings.Restart"), () => { Apply(Settings with { Language = id }); Return(); })),
                    Return, Array.IndexOf(Loc.Languages, Settings.Language));
            return;
        }
        var changed = (settingTab, row) switch
        {
            (SettingTab.Sound, 0) => Settings with { MenuSound = !Settings.MenuSound },
            (SettingTab.Sound, 1) => Settings with { SaveSound = !Settings.SaveSound },
            (SettingTab.Sound, 2) => Settings with { Music = !Settings.Music },
            (SettingTab.Graphics, 0) => Settings with { Fullscreen = !Settings.Fullscreen },

            (SettingTab.Graphics, 1) => Settings with { HighContrast = !Settings.HighContrast },
            _ => Settings
        };
        if (Apply(changed)) MenuSignal();
    }

    string[][] SettingsInfo()
    {
        if (settingTab != SettingTab.Keys) return SplitText(Toggles()[SettingRow].Info);
        var (_, cmd) = Shortcuts.Actions[SettingRow];
        return SplitText(string.Join("\n", Loc.T("UI.Pause.DrawShortcuts.02") + "  " + Shortcuts.Label(cmd),
            Loc.T("UI.Pause.DrawShortcuts.03") + "  " + (Settings.Bindings.TryGetValue(cmd, out var added) ? Shortcuts.Label(added) : "-"),
            Loc.T("UI.Pause.DrawShortcuts.08"), Shortcuts.Allowed,
            Loc.T("UI.Pause.DrawShortcuts.09", Settings.Bindings.Count), Loc.T("UI.Pause.DrawShortcuts.10")));
    }

    void DrawOptions(Grid c)
    {
        bool keyboard = settingTab == SettingTab.Keys;
        var values = keyboard ? [] : Toggles();
        int count = keyboard ? Shortcuts.Actions.Length : values.Length;
        int size = keyboard ? ShortcutPage : TogglePage;
        int first = MenuLetters.Start(SettingRow, size);
        int n = Math.Min(size, count - first);
        var tabs = SettingPages();
        int number = tabs.IndexOf((settingTab, first)) + 1;
        ListHead(c, Loc.T("UI.Pause.DrawOptions.01") + "  " + Loc.T("UI.Pause.DrawOptions.02"),
            TabNames[(int)settingTab], number, tabs.Count, SettingRow + 1, count);
        for (int i = first; i < first + n; i++)
        {
            string name, value;
            if (keyboard)
            {
                var (label, key) = Shortcuts.Actions[i];
                name = label;
                value = Shortcuts.Label(key) + "  " + (Settings.Bindings.TryGetValue(key, out var extra) ? Shortcuts.Label(extra) : "-");
            }
            else (name, value, _) = values[i];
            ListLine(c, i - first, Grid.Cut(name, 35), i == SettingRow);
            c.Print(43, i - first + 2, Grid.Cut(value, 23), i == SettingRow ? White : Dim);
        }
        var pages = SettingsInfo();
        if (keyboard || values[SettingRow].Info.Length != 0)
            ReadPane(c, keyboard ? Shortcuts.Actions[SettingRow].Name : values[SettingRow].Name, pages, optionDetail);
        if (captureKey) c.Print(2, 43, Loc.T("UI.Pause.DrawOptions.05"), Sun);
        else Guide(c, n, pages.Length > 1, true, true, extra: keyboard ? Ui("Change") : "", groups: true);
    }
}
