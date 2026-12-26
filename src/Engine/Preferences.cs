using System.Text.Json;

namespace Resanagia;

// Preferences belong to this player on this machine, independently of
// the world, character generation and save format.
internal sealed record Preferences
{
    const int CurrentKeyLayout = 4;
    public int KeyLayout { get; init; }
    public string Language { get; init; } = "Japanese";
    public bool MenuSound { get; init; }
    public bool SaveSound { get; init; }
    public bool Music { get; init; } = true;
    public int MusicVolume { get; init; } = 60;
    public bool Fullscreen { get; init; }
    public Dictionary<string, bool> ModOptions { get; init; } = [];
    public HashSet<string> Favorites { get; init; } = [];
    public bool HighContrast { get; init; }
    public Dictionary<Keys, Keys> Bindings { get; init; } = [];

    // Resolve the language before shortcut validation initializes translated action names.
    internal static string ReadLanguage(string path)
    {
        if (!File.Exists(path)) return "Japanese";
        try { return JsonSerializer.Deserialize<Preferences>(File.ReadAllBytes(path))?.Language ?? "Japanese"; }
        catch (Exception e) when (e is JsonException or IOException or UnauthorizedAccessException)
        {
            return "Japanese"; // The full load reports the error after language data is available.
        }
    }

    internal static Preferences Load(string path, out string message)
    {
        message = "";
        if (!File.Exists(path)) return new();
        try
        {
            var loaded = JsonSerializer.Deserialize<Preferences>(File.ReadAllBytes(path));
            if (loaded?.Bindings == null || loaded.Favorites == null || loaded.ModOptions == null) throw new JsonException();
            // Favorites and additional bindings are stored by the old command key.
            if (loaded.KeyLayout == 0)
            {
                if (loaded.Favorites.Remove(Keys.H.ToString())) loaded.Favorites.Add((Keys.Shift | Keys.H).ToString());
                if (loaded.Favorites.Remove(Keys.S.ToString())) loaded.Favorites.Add(Keys.H.ToString());
            }
            if (loaded.KeyLayout < 2 && loaded.Favorites.Remove(Keys.D.ToString()))
                loaded.Favorites.Add((Keys.Shift | Keys.D).ToString());
            if (loaded.KeyLayout < 3 && loaded.Favorites.Remove(Keys.R.ToString()))
                loaded.Favorites.Add((Keys.Shift | Keys.R).ToString());
            if (loaded.KeyLayout < 4)
            {
                // Move services first, before assigning their old key to mixing.
                if (loaded.Favorites.Remove((Keys.Shift | Keys.B).ToString()))
                    loaded.Favorites.Add(Shortcuts.Civic.ToString());
                if (loaded.Favorites.Remove(Keys.D.ToString()))
                    loaded.Favorites.Add((Keys.Shift | Keys.B).ToString());
            }
            Dictionary<Keys, Keys> valid = [];
            foreach (var (previous, key) in loaded.Bindings)
            {
                // Preserve non-conflicting personal bindings across the default layout change.
                var command = previous switch
                {
                    Keys.H when loaded.KeyLayout == 0 => Keys.Shift | Keys.H,
                    Keys.S when loaded.KeyLayout == 0 => Keys.H,
                    Keys.D when loaded.KeyLayout < 2 => Keys.Shift | Keys.D,
                    Keys.R when loaded.KeyLayout < 3 => Keys.Shift | Keys.R,
                    Keys.Shift | Keys.B when loaded.KeyLayout < 4 => Shortcuts.Civic,
                    Keys.D when loaded.KeyLayout < 4 => Keys.Shift | Keys.B,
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
                    message = Loc.T("Text.Preferences.Load.01");
            }
            return loaded with { Bindings = valid, KeyLayout = CurrentKeyLayout, MusicVolume = Math.Clamp(loaded.MusicVolume, 10, 100) };
        }
        catch (Exception e) when (e is JsonException or IOException or UnauthorizedAccessException)
        {
            message = Loc.T("Text.Preferences.Load.02");
            return new();
        }
    }

    internal void Save(string path)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        string temp = path + ".tmp";
        File.WriteAllBytes(temp, JsonSerializer.SerializeToUtf8Bytes(this with { KeyLayout = CurrentKeyLayout }));
        File.Move(temp, path, true);
    }
}
