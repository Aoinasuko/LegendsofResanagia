using static Resanagia.Ink;

namespace Resanagia;

// The displayed page and the accepted letters must never diverge as the cursor moves.
internal static class MenuLetters
{
    const string Alphabet = "ABCDEFGHIJKLMNOPQRSTUVWXYZ";
    static string Letters(string reserved) => reserved.Length == 0 ? Alphabet :
        new string(Alphabet.Where(c => !reserved.Contains(c)).ToArray());

    internal static int Start(int cursor, int size) => cursor / size * size;

    internal static int Index(Keys key, int count, string reserved = "")
    {
        if (key is < Keys.A or > Keys.Z) return -1;
        int index = Letters(reserved).IndexOf((char)('A' + (key - Keys.A)));
        return index >= 0 && index < count ? index : -1;
    }

    internal static string Label(int index, string reserved = "") => $"{Letters(reserved)[index]})";

    internal static string Range(int count, string reserved = "")
    {
        if (count <= 0) return "";
        var letters = Letters(reserved);
        int end = Math.Min(count, letters.Length);
        var ranges = new List<string>();
        for (int i = 0; i < end; i++)
        {
            char first = letters[i];
            while (i + 1 < end && letters[i + 1] == letters[i] + 1) i++;
            ranges.Add(first == letters[i] ? first.ToString() : $"{first}-{letters[i]}");
        }
        return string.Join("/", ranges);
    }

    internal static void Mark(Grid grid, int x, int y, int index, bool selected, string reserved = "")
    {
        if (selected) grid.Print(x, y, ">", Aqua);
        grid.Print(x + 2, y, Label(index, reserved), selected ? Aqua : Dim);
    }
}
