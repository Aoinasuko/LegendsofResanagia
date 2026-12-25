namespace Resanagia;

internal static class ShortcutChecks
{
    static void Check(bool ok, string message)
    {
        if (!ok) throw new InvalidOperationException("キーコンフィグ / " + message);
    }

    public static void Run()
    {
        const Keys civic = Keys.Shift | Keys.B, alias = Keys.Shift | Keys.I;
        Check(Shortcuts.Actions[0] == ("持ち物", Keys.I), "先頭は持ち物");
        const Keys save = Keys.Shift | Keys.S;
        Check(Shortcuts.Label(alias) == "Shift+I" && Shortcuts.Label(Keys.D2) == "2" &&
              Shortcuts.Label(save) == "Shift+S", "キーの表記");

        var bindings = new Dictionary<Keys, Keys>();
        var commands = Shortcuts.Actions.Select(a => a.Command).ToHashSet();
        Check(commands.Count == Shortcuts.Actions.Length && commands.Contains(civic) &&
            commands.Contains(Keys.Shift | Keys.F) && !commands.Overlaps([Keys.Escape, Keys.F1, Keys.F11]), "操作一覧");
        for (Keys k = Keys.F2; k <= Keys.F12; k++) Check(!commands.Contains(k), k + " の操作");
        foreach (var command in commands)
        {
            bindings.Clear();
            Check(Shortcuts.Assign(bindings, command, alias) == "" &&
                Shortcuts.Resolve(bindings, alias) == command &&
                Shortcuts.Resolve(bindings, command) == command &&
                Shortcuts.Resolve(bindings, Keys.I) == Keys.I, "追加キーと基本キーの両立 " + command);
        }

        bindings.Clear();
        Check(Shortcuts.Assign(bindings, Keys.I, Keys.D5) == "" &&
            Shortcuts.Assign(bindings, civic, alias) == "", "上段の5とShift付きの文字の設定");
        foreach (var key in new[] { Keys.None, Keys.F1, Keys.F11, Keys.Escape, Keys.Enter, Keys.Up, Keys.PageDown,
            Keys.NumPad5, Keys.ShiftKey, Keys.Control | alias, Keys.Alt | alias, Keys.Shift | Keys.D3,
            Keys.Shift | Keys.F, Keys.Shift | Keys.O, Keys.Shift | Keys.S, Keys.Shift | Keys.Q,
            Keys.Shift | Keys.E, Keys.Shift | Keys.Z, Keys.Shift | Keys.C }.Concat(commands))
        {
            Check(Shortcuts.Assign(bindings, Keys.I, key) != "" && Shortcuts.Resolve(bindings, key) == key,
                "予約キー・使用不可の組み合わせ " + key);
        }
        Check(Shortcuts.Assign(bindings, Keys.I, alias) != "" &&
            Shortcuts.Assign(bindings, Keys.F11, Keys.D3) != "" &&
            bindings.Count == 2 && bindings[Keys.I] == Keys.D5 && bindings[civic] == alias,
            "競合・無効な操作で設定が変わらない");
        Check(Shortcuts.Assign(bindings, Keys.I, Keys.D0) == "" &&
            Shortcuts.Assign(bindings, save, Keys.D5) == "" &&
            Shortcuts.Resolve(bindings, Keys.D0) == Keys.I &&
            Shortcuts.Resolve(bindings, Keys.D5) == save &&
            Shortcuts.Resolve(bindings, alias) == civic, "変更で空いたキーを再利用");
        bindings.Clear();
        Check(Shortcuts.Resolve(bindings, alias) == alias, "解除後はそのまま");
    }
}
