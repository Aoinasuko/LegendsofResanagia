using System.Text.Json;

namespace Resanagia;

// Preferences belong to this player on this machine, independently of
// the world, character generation and save format.
internal sealed record Preferences
{
    public int KeyLayout { get; init; }
    public bool MenuSound { get; init; }
    public bool SaveSound { get; init; }
    public bool Fullscreen { get; init; }
    public HashSet<string> Favorites { get; init; } = [];
    public bool HighContrast { get; init; }
    public Dictionary<Keys, Keys> Bindings { get; init; } = [];

    internal static Preferences Load(string path, out string message)
    {
        message = "";
        if (!File.Exists(path)) return new();
        try
        {
            var loaded = JsonSerializer.Deserialize<Preferences>(File.ReadAllBytes(path));
            if (loaded?.Bindings == null || loaded.Favorites == null) throw new JsonException();
            // Favorites and additional bindings are stored by the old command key.
            if (loaded.KeyLayout == 0)
            {
                if (loaded.Favorites.Remove(Keys.H.ToString())) loaded.Favorites.Add((Keys.Shift | Keys.H).ToString());
                if (loaded.Favorites.Remove(Keys.S.ToString())) loaded.Favorites.Add(Keys.H.ToString());
            }
            Dictionary<Keys, Keys> valid = [];
            foreach (var (previous, key) in loaded.Bindings)
            {
                // Preserve non-conflicting personal bindings across the default layout change.
                var command = previous switch
                {
                    Keys.H when loaded.KeyLayout == 0 => Keys.Shift | Keys.H,
                    Keys.S when loaded.KeyLayout == 0 => Keys.H,
                    Keys.F2 => Keys.Shift | Keys.J,
                    Keys.F3 => Keys.H,
                    Keys.F4 => Keys.W,
                    Keys.F5 => Keys.Shift | Keys.S,
                    Keys.F6 => Keys.Shift | Keys.O,
                    Keys.F12 => Keys.Shift | Keys.F,
                    _ => previous
                };
                if (command == key) continue;
                if (Shortcuts.Assign(valid, command, key) != "")
                    message = "新しい基本キーと競合するか、使えなくなった追加キーを解除しました。";
            }
            return loaded with { Bindings = valid, KeyLayout = 1 };
        }
        catch (Exception e) when (e is JsonException or IOException or UnauthorizedAccessException)
        {
            message = "オプションを読めないため、初期設定で起動しました。";
            return new();
        }
    }

    internal void Save(string path)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        string temp = path + ".tmp";
        File.WriteAllBytes(temp, JsonSerializer.SerializeToUtf8Bytes(this with { KeyLayout = 1 }));
        File.Move(temp, path, true);
    }
}
