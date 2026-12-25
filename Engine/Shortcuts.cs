namespace Resanagia;

internal static class Shortcuts
{
    public static readonly (string Name, Keys Command)[] Actions =
    [
        ("持ち物", Keys.I),
        ("道具を使う", Keys.A),
        ("拾う・開く", Keys.G),
        ("調査", Keys.X),
        ("会話", Keys.T),
        ("草と実を食べる", Keys.F),
        ("休息", Keys.R),
        ("待機", Keys.Space),
        ("魔法", Keys.K),
        ("射撃", Keys.O),
        ("矢の選択", Keys.Shift | Keys.O),
        ("体調・傷・耐性", Keys.H),
        ("隠し扉・罠の探知", Keys.S),
        ("罠の解除", Keys.C),
        ("装備", Keys.W),
        ("能力", Keys.N),
        ("一行", Keys.P),
        ("地図", Keys.M),
        ("目印・地表へ", Keys.U),
        ("街案内・階層図", Keys.V),
        ("筏", Keys.Y),
        ("施設・開村", Keys.Shift | Keys.B),
        ("依頼", Keys.Shift | Keys.J),
        ("上る・浮上", Keys.PageUp),
        ("下りる・潜る", Keys.PageDown),
        ("周囲の行動", Keys.Enter),
        ("全行動", Keys.Tab),
        ("伐採・掘削", Keys.D),
        ("精錬・地質図鑑", Keys.D1),
        ("建築", Keys.B),
        ("家具・工法", Keys.D2),
        ("製作", Keys.Shift | Keys.F),
        ("情報一覧", Keys.J),
        ("歴史", Keys.Shift | Keys.H),
        ("ログ", Keys.L),
        ("保存", Keys.Shift | Keys.S)
    ];

    public const string Allowed = "上段の 0・3～9 または Shift+英字（B C E F H J O Q S Z を除く）";

    static readonly Dictionary<Keys, string> Names = Actions.ToDictionary(a => a.Command, a => a.Name);

    // Only letters with a field action can have a shifted alias. This leaves
    // directional runs and assigned combinations such as Shift+B intact.
    static bool Available(Keys key)
    {
        if (Names.ContainsKey(key) || key == (Keys.Shift | Keys.C)) return false;
        if (key >= Keys.D0 && key <= Keys.D9) return true;
        var letter = key & Keys.KeyCode;
        return (key & Keys.Modifiers) == Keys.Shift && letter >= Keys.A && letter <= Keys.Z &&
            Names.ContainsKey(letter);
    }

    public static string Label(Keys key)
    {
        if (key == Keys.None) return "未設定";
        if (key == Keys.X) return ";";
        if (key == Keys.L) return "/";
        if (key is Keys.S or Keys.C or Keys.H) return key.ToString().ToLowerInvariant();
        if (key == Keys.PageUp) return "PgUp";
        if (key == Keys.PageDown) return "PgDn";
        var code = key & Keys.KeyCode;
        var name = code >= Keys.D0 && code <= Keys.D9 ? (code - Keys.D0).ToString() : code.ToString();
        return (key & Keys.Shift) != 0 ? "Shift+" + name : name;
    }

    public static string Assign(Dictionary<Keys, Keys> bindings, Keys command, Keys shortcut)
    {
        if (!Names.ContainsKey(command)) return "この操作には追加キーを設定できません。";
        if (Names.TryGetValue(shortcut, out var action)) return $"「{action}」の基本キーは使えません。";
        if (!Available(shortcut)) return "このキーには割り当てられません。";
        foreach (var (other, key) in bindings)
            if (key == shortcut && Names.TryGetValue(other, out var name))
                return $"{Label(key)} は「{name}」に設定済みです。";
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
