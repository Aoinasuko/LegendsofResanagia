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
            case 2: page = Page.Options; break;
            case 3: ToTitle(); break;
        }
    }

    void DrawPause(Grid c)
    {
        c.Clear();
        c.Print(28, 11, Loc.T("UI.Pause.DrawPause.01"), Gold);
        c.Print(70, 11, Grid.Cut(Date, 46), Dim);
        for (int i = 0; i < PauseItems.Length; i++)
        {
            int y = 15 + i * 2;
            MenuLetters.Mark(c, 26, y, i, cursor == i);
            c.Print(32, y, PauseItems[i], cursor == i ? Aqua : Paper);
        }
        c.Print(70, 15, "@  " + Grid.Cut(P.Name, 38), Sun);
        c.Print(70, 17, Grid.Cut(Location, 42), Paper);
        c.Print(70, 19, TravelLayer(Here, P.Z), Paper);
        c.Print(70, 21, Grid.Cut(Loc.T("UI.Pause.DrawPause.07", g.Name, g.Seed, g.Generation), 54), Dim);
        c.Print(28, 26, Loc.T("UI.Pause.DrawPause.06"), Dim);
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
        if (page is Page.RunDirection or Page.InteractDirection || key is Keys.Escape or Keys.Enter or Keys.F1) return true;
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
        (Loc.T("UI.Pause.Toggles.01"), Settings.MenuSound ? Loc.T("UI.Pause.Toggles.02") : Loc.T("UI.Pause.Toggles.03"),
            Loc.T("UI.Pause.Toggles.04")),
        (Loc.T("UI.Pause.Toggles.05"), Settings.SaveSound ? Loc.T("UI.Pause.Toggles.02") : Loc.T("UI.Pause.Toggles.03"),
            Loc.T("UI.Pause.Toggles.06")),
        (Loc.T("Settings.Music"), Loc.T(Settings.Music ? "UI.Pause.Toggles.02" : "UI.Pause.Toggles.03"),
            Loc.T("Settings.Music.Help")),
        (Loc.T("Settings.Music.Volume"), $"{Settings.MusicVolume}%", Loc.T("Settings.Music.Volume.Help"))
    ] :
    [
        (Loc.T("UI.Pause.Toggles.07"), Settings.Fullscreen ? Loc.T("UI.Pause.Toggles.08") : Loc.T("UI.Pause.Toggles.09"),
            Loc.T("UI.Pause.Toggles.10")),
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
        int pageSize = keyboard ? ShortcutPage : TogglePage;
        ref int row = ref settingRows[(int)settingTab];
        if (!shift && key is >= Keys.A and <= Keys.Z)
        {
            int start = MenuLetters.Start(row, pageSize);
            int choice = MenuLetters.Index(key, Math.Min(pageSize, count - start));
            if (choice < 0) return;
            row = start + choice;
            key = Keys.Enter;
        }
        if (key == Keys.Home) row = 0;
        if (key == Keys.End) row = count - 1;
        if (key is Keys.PageUp or Keys.PageDown)
            row = Math.Clamp(row + (key == Keys.PageUp ? -pageSize : pageSize), 0, count - 1);
        int dy = Direction(key).Y;
        if (dy != 0) row = Cycle(row + dy, count);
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
        var next = (settingTab, row) switch
        {
            (SettingTab.Sound, 0) => Settings with { MenuSound = !Settings.MenuSound },
            (SettingTab.Sound, 1) => Settings with { SaveSound = !Settings.SaveSound },
            (SettingTab.Sound, 2) => Settings with { Music = !Settings.Music },
            (SettingTab.Sound, _) => Settings with { MusicVolume = Settings.MusicVolume % 100 + 10 },
            (SettingTab.Graphics, 0) => Settings with { Fullscreen = !Settings.Fullscreen },

            (SettingTab.Graphics, 1) => Settings with { HighContrast = !Settings.HighContrast },
            _ => Settings with { Language = Loc.Next(Settings.Language) }
        };
        if (Apply(next)) MenuSignal();
    }

    void DrawOptions(Grid c)
    {
        c.Clear();
        c.Print(16, 5, Loc.T("UI.Pause.DrawOptions.01"), Gold);
        c.Print(87, 5, Loc.T("UI.Pause.DrawOptions.02"), Dim);
        for (int i = 0; i < TabNames.Length; i++)
        {
            int span = 105 / TabNames.Length;
            int x = 16 + i * span;
            bool selected = (int)settingTab == i;
            c.Print(x, 8, selected ? "[" + TabNames[i] + "]" : TabNames[i], selected ? Aqua : Dim, width: span - 1);
        }
        if (settingTab == SettingTab.Keys) DrawShortcuts(c);
        else
        {
            var items = Toggles();
            int start = MenuLetters.Start(SettingRow, TogglePage);
            if (items.Length > TogglePage)
                c.Print(81, 11, Loc.T("UI.Pause.DrawShortcuts.04", SettingRow + 1, items.Length), Dim);
            for (int i = start; i < Math.Min(start + TogglePage, items.Length); i++)
            {
                int y = 13 + (i - start) * (items.Length <= 6 ? 2 : 1);
                bool selected = i == SettingRow;
                MenuLetters.Mark(c, 14, y, i - start, selected);
                c.Print(20, y, Grid.Cut(items[i].Name, 59), selected ? Aqua : Paper);
                c.Print(81, y, Grid.Cut(items[i].Value, 38), selected ? Sun : Paper);
            }
            int details = items.Length <= 6 ? 15 + items.Length * 2 : 25;
            c.Paragraph(16, details, 104, items[SettingRow].Info, Paper, 5);
            if (settingTab == SettingTab.Sound)
                c.Print(16, details + 2, Loc.T(NoMusic ? "Settings.Music.Unavailable" : "UI.Pause.DrawOptions.03"), Dim);
        }
        c.Print(16, 37, captureKey ? Loc.T("UI.Pause.DrawOptions.05") :
            Loc.T("UI.Pause.DrawOptions.06"), Aqua);
    }

    void DrawShortcuts(Grid c)
    {
        int count = Shortcuts.Actions.Length;
        int first = MenuLetters.Start(SettingRow, ShortcutPage);
        c.Print(20, 12, Loc.T("UI.Pause.DrawShortcuts.01"), Dim);
        c.Print(45, 12, Loc.T("UI.Pause.DrawShortcuts.02"), Dim);
        c.Print(60, 12, Loc.T("UI.Pause.DrawShortcuts.03"), Dim);
        c.Print(81, 12, Loc.T("UI.Pause.DrawShortcuts.04", SettingRow + 1, count), Dim);
        for (int i = first; i < Math.Min(count, first + ShortcutPage); ++i)
        {
            int y = 15 + i - first;
            var (name, cmd) = Shortcuts.Actions[i];
            bool selected = i == SettingRow;
            if (!captureKey) MenuLetters.Mark(c, 14, y, i - first, selected);
            else if (selected) c.Print(14, y, ">", Aqua);
            c.Print(20, y, Grid.Cut(name, 24), selected ? Aqua : Paper);
            c.Print(45, y, Shortcuts.Label(cmd), Dim);
            bool assigned = Settings.Bindings.TryGetValue(cmd, out var added);
            c.Print(60, y, selected && captureKey ? Loc.T("UI.Pause.DrawShortcuts.05") : assigned ? Shortcuts.Label(added) : "-",
                selected && captureKey ? Sun : assigned ? Moss : Dim);
        }
        c.Print(81, 15, captureKey ? Loc.T("UI.Pause.DrawShortcuts.06") : Loc.T("UI.Pause.DrawShortcuts.07"), captureKey ? Sun : Gold);
        c.Paragraph(81, 17, 38, Loc.T("UI.Pause.DrawShortcuts.08"), Paper, 5);
        c.Paragraph(81, 23, 38, Shortcuts.Allowed, Aqua, 4);
        c.Print(81, 28, Loc.T("UI.Pause.DrawShortcuts.09", Settings.Bindings.Count), Dim);
        c.Print(16, 34, captureKey ? Loc.T("UI.Pause.DrawShortcuts.10") :
            Loc.T("UI.Pause.DrawShortcuts.11"), Paper);
    }
}
