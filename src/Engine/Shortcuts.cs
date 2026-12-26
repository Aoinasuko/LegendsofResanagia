namespace Resanagia;

internal static class Shortcuts
{
    // A layout-independent command ID for @, also used by saved bindings and favorites.
    public const Keys Civic = Keys.Shift | Keys.D2;

    public static readonly (string Name, Keys Command)[] Actions =
    [
        (Loc.T("UI.Shortcuts.Actions.01"), Keys.I),
        (Loc.T("UI.Shortcuts.Actions.02"), Keys.A),
        (Loc.T("UI.Shortcuts.Actions.03"), Keys.G),
        (Loc.T("UI.Shortcuts.Actions.04"), Keys.X),
        (Loc.T("UI.Shortcuts.Actions.05"), Keys.T),
        (Loc.T("Interaction.Action"), Keys.Shift | Keys.I),
        (Loc.T("UI.Shortcuts.Actions.06"), Keys.E),
        (Loc.T("UI.Shortcuts.Drink"), Keys.Q),
        (Loc.T("UI.UseItems.UseVerb.01"), Keys.R),
        (Loc.T("UI.Shortcuts.Actions.07"), Keys.Shift | Keys.R),
        (Loc.T("UI.Shortcuts.Actions.08"), Keys.Space),
        (Loc.T("UI.Shortcuts.Actions.09"), Keys.M),
        (Loc.T("UI.Shortcuts.Actions.10"), Keys.F),
        (Loc.T("UI.Shortcuts.Actions.11"), Keys.Shift | Keys.O),
        (Loc.T("UI.Shortcuts.Actions.12"), Keys.H),
        (Loc.T("UI.Shortcuts.Actions.13"), Keys.S),
        (Loc.T("UI.Shortcuts.Actions.14"), Keys.C),
        (Loc.T("UI.Shortcuts.Actions.15"), Keys.W),
        (Loc.T("UI.Shortcuts.Actions.16"), Keys.N),
        (Loc.T("UI.Shortcuts.Actions.17"), Keys.Shift | Keys.P),
        (Loc.T("Faith.Action"), Keys.P),
        (Loc.T("UI.Shortcuts.Actions.18"), Keys.Shift | Keys.M),
        (Loc.T("UI.Shortcuts.Actions.19"), Keys.U),
        (Loc.T("UI.Shortcuts.Actions.20"), Keys.V),
        (Loc.T("UI.Shortcuts.Actions.21"), Keys.Y),
        (Loc.T("UI.Shortcuts.Actions.22"), Civic),
        (Loc.T("UI.Shortcuts.Actions.23"), Keys.Shift | Keys.J),
        (Loc.T("UI.Shortcuts.Actions.24"), Keys.PageUp),
        (Loc.T("UI.Shortcuts.Actions.25"), Keys.PageDown),
        (Loc.T("UI.Shortcuts.Actions.26"), Keys.Enter),
        (Loc.T("UI.Shortcuts.Actions.27"), Keys.Tab),
        (Loc.T("UI.Shortcuts.Actions.28"), Keys.Shift | Keys.D),
        (Loc.T("Dip.Command"), Keys.Shift | Keys.B),
        (Loc.T("UI.Commands.ItemMenu.23"), Keys.D),
        (Loc.T("UI.UseItems.UseVerb.04"), Keys.Z),
        (Loc.T("UI.Shortcuts.Actions.29"), Keys.D1),
        (Loc.T("UI.Shortcuts.Actions.30"), Keys.B),
        (Loc.T("UI.Shortcuts.Actions.32"), Keys.Shift | Keys.F),
        (Loc.T("UI.Shortcuts.Actions.33"), Keys.J),
        (Loc.T("UI.Shortcuts.Actions.34"), Keys.Shift | Keys.H),
        (Loc.T("UI.Shortcuts.Actions.35"), Keys.L),
        (Loc.T("Action.Angle"), Keys.Shift | Keys.G),
        (Loc.T("Action.Lock"), Keys.Shift | Keys.T),
        (Loc.T("UI.Shortcuts.Retire"), Keys.Shift | Keys.Q),
        (Loc.T("UI.Shortcuts.Actions.36"), Keys.Shift | Keys.S)
    ];

    public static readonly string Allowed = Loc.T("UI.Shortcuts.Allowed.01");

    static readonly Dictionary<Keys, string> Names = Actions.ToDictionary(a => a.Command, a => a.Name);

    // Both custom bindings and XML actions use free shifted letters or digits.
    internal static bool Available(Keys key)
    {
        if (Names.ContainsKey(key) || key == (Keys.Shift | Keys.C)) return false;
        if (key >= Keys.D0 && key <= Keys.D9) return true;
        var letter = key & Keys.KeyCode;
        return (key & Keys.Modifiers) == Keys.Shift && letter >= Keys.A && letter <= Keys.Z;
    }

    public static string Label(Keys key)
    {
        if (key == Keys.None) return Loc.T("UI.Shortcuts.Label.01");
        if (key == Civic) return "@";
        if (key == Keys.X) return ";";
        if (key == Keys.L) return "/";
        if (key is Keys.D or Keys.Z or Keys.S or Keys.C or Keys.H or Keys.G or Keys.F or Keys.E or Keys.Q or Keys.M or Keys.P or Keys.R) return key.ToString().ToLowerInvariant();
        if (key == Keys.PageUp) return "PgUp";
        if (key == Keys.PageDown) return "PgDn";
        var code = key & Keys.KeyCode;
        var name = code >= Keys.D0 && code <= Keys.D9 ? (code - Keys.D0).ToString() : code.ToString();
        return (key & Keys.Shift) != 0 ? "Shift+" + name : name;
    }

    public static string Assign(Dictionary<Keys, Keys> bindings, Keys command, Keys shortcut)
    {
        if (!Names.ContainsKey(command)) return Loc.T("UI.Shortcuts.Assign.01");
        if (Names.TryGetValue(shortcut, out var action)) return Loc.T("UI.Shortcuts.Assign.02", action);
        if (!Available(shortcut)) return Loc.T("UI.Shortcuts.Assign.03");
        foreach (var (other, key) in bindings)
            if (key == shortcut && Names.TryGetValue(other, out var name))
                return Loc.T("UI.Shortcuts.Assign.04", Label(key), name);
        bindings[command] = shortcut;
        return "";
    }

    public static Keys Resolve(Dictionary<Keys, Keys> bindings, Keys input)
    {
        if (bindings.Count > 0 && Available(input))
            foreach (var (command, shortcut) in bindings)
                if (shortcut == input && Names.ContainsKey(command)) return command;
        return input;
    }
}
