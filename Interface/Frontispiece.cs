using static Resanagia.Ink;

namespace Resanagia;

internal static class Frontispiece
{
    static readonly string[] Logo = [
        "11110 11111 01111 00100 10001 00100 01111 111 00100",
        "10001 10000 10000 01010 11001 01010 10000 010 01010",
        "10001 10000 10000 10001 11001 10001 10000 010 10001",
        "11110 11110 01110 10001 10101 10001 10111 010 10001",
        "10100 10000 00001 11111 10011 11111 10001 010 11111",
        "10010 10000 00001 10001 10011 10001 10001 010 10001",
        "10001 11111 11110 10001 10001 10001 01111 111 10001"
    ];
    public static void Paint(Grid c)
    {
        c.Clear();
        var rng = new Random(2497);
        for (int y = 0; y < Grid.H; y++)
            for (int x = 0; x < Grid.W; x++)
            {
                double d = Math.Sqrt(Math.Pow((x - 96) * .5, 2) + Math.Pow(y - 14, 2));
                int bg = Mix(0x080e1c, 0x21465a, Math.Pow(Math.Min(y / 28d, 1), 1.7));
                bg = Mix(bg, 0x318696, Math.Exp(-Math.Pow(d / 18, 2)));
                int r = rng.Next(100);
                char star = r < 1 ? '+' : r < 5 ? '.' : ' ';
                c.Put(x, y, star, r < 1 ? Sun : Dim, bg);
                if (d < 11.8)
                {
                    int lit = Mix(0xacf7e5, 0x3d98a7, (y - 2) / 24d);
                    c.Put(x, y, ".,:'  "[(x * 3 + y * 5 + r) % 6], Mix(lit, 0x206878, .35), lit);
                }
            }
        for (int i = 0; i < 38; i++)
        {
            int x = rng.Next(55, 140), y = rng.Next(15, 27);
            int w = rng.Next(5, 24);
            for (int k = 0; k < w; k++) c.Put(x + k, y, rng.Next(3) == 0 ? '_' : '-', 0x5eafb5);
        }
        for (int layer = 0; layer < 4; layer++)
            for (int x = 0; x < Grid.W; x++)
            {
                double a = x + layer * 43;
                int top = (int)(23 + layer * 4 + Math.Sin(a * .12) * 3 + Math.Sin(a * .045) * 5 + Math.Cos(a * .34) * 1.6 + rng.NextDouble() * 1.8);
                int rock = new[] { 0x255066, 0x18394e, 0x112a3d, 0x0c1a29 }[layer];
                for (int y = top; y < Grid.H; y++)
                    c.Put(x, y, y == top ? "/\\^"[rng.Next(3)] : " .;:' "[rng.Next(6)], Mix(rock, 0xa0dcd6, y == top ? .48 : rng.NextDouble() * .12), rock);
            }
        for (int i = 0; i < 46; i++)
        {
            int x = rng.Next(54, 136), y = rng.Next(40, 47), h = rng.Next(4, 15);
            for (int j = 0; j < h; j++)
                for (int k = -j / 3; k <= j / 3; k++)
                    c.Put(x + k, y - h + j, k == 0 ? '^' : k < 0 ? '/' : '\\', 0x285065, 0x081522);
        }
        // Scan polygons into glyphs, one character per sample.
        void Shape(int bg, int light, string texture, params int[] vertices)
        {
            for (int y = 0; y < Grid.H; y++)
            {
                var nodes = new List<int>();
                for (int i = 0, j = vertices.Length - 2; i < vertices.Length; j = i, i += 2)
                {
                    int x1 = vertices[j], y1 = vertices[j + 1], x2 = vertices[i], y2 = vertices[i + 1];
                    if ((y1 <= y && y2 > y) || (y1 > y && y2 <= y))
                        nodes.Add((int)Math.Round(x1 + (double)(x2 - x1) * (y - y1) / (y2 - y1)));
                }
                nodes.Sort();
                for (int i = 0; i + 1 < nodes.Count; i += 2)
                    for (int x = nodes[i]; x < nodes[i + 1]; x++)
                    {
                        bool rim = x == nodes[i];
                        c.Put(x, y, rim ? '/' : texture[rng.Next(texture.Length)], rim ? light : Mix(bg, light, rng.NextDouble() * .29), bg);
                    }
            }
        }
        const int dark = 0x071626, edge = 0x448b94;
        Shape(0x0b1f30, edge, ".:'/ ", 101, 25, 95, 19, 95, 11, 92, 6, 101, 11, 110, 21);
        Shape(0x0c2436, 0x438893, "..::// ", 100, 21, 106, 9, 121, 3, 130, 2, 124, 5, 122, 10, 126, 15, 133, 21, 124, 18, 120, 18, 118, 21, 113, 19, 107, 20);
        Shape(dark, 0x6abbb7, "/ .", 99, 21, 104, 9, 119, 3, 134, 1, 119, 5, 107, 10, 104, 21);
        Shape(dark, edge, ".:", 105, 10, 121, 4, 111, 10, 117, 21, 109, 12, 108, 20);
        Shape(dark, edge, ". ", 108, 11, 121, 9, 133, 20, 120, 11);
        Shape(dark, edge, ".:,~ ", 110, 23, 123, 28, 132, 26, 134, 22, 137, 26, 134, 29, 125, 31, 112, 29);
        Shape(dark, edge, ".:'~ ", 85, 12, 94, 11, 99, 13, 101, 17, 107, 19, 114, 20, 119, 24, 123, 29, 108, 29, 103, 24, 99, 23, 98, 28, 93, 29, 95, 22, 91, 19, 93, 16, 90, 14);
        Shape(dark, edge, "~. ", 88, 16, 89, 13, 96, 14, 97, 18, 101, 21, 95, 23, 90, 20);
        Shape(dark, edge, "/.. ", 82, 12, 88, 10, 94, 7, 91, 11, 98, 9, 94, 13, 88, 15, 84, 15, 78, 17, 75, 15, 76, 14);
        c.Print(86, 11, "^/^^", 0x629eab, dark);
        c.Print(82, 13, "'>", Sun, dark);
        c.Print(77, 16, "v v '", 0x73c7bf, dark);
        c.Print(85, 15, "\\", Aqua, dark);
        c.Print(80, 17, "---'", edge, dark);
        for (int i = 0; i < 4; i++) c.Print(89 + i, 17 + i, "\\+", 0x53908f, dark);
        c.Print(90, 28, "///^^^   ///^^^    ///^^^", 0x5ca4a5, dark);
        Shape(0x091622, 0x388296, "./|:~ ", 62, 44, 69, 38, 86, 34, 80, 30, 91, 29, 117, 29, 127, 33, 136, 36, 136, 45);
        c.Print(82, 30, "=--=^::::..--=--___    ..-~=^^^", 0x5aa4a2);
        for (int i = 0; i < 92; i++)
        {
            int x = rng.Next(57, 96), y = rng.Next(16, 40);
            if (y < 17 + (x - 73) / 2 || x > 85) continue;
            c.Put(x, y, ".'+*"[rng.Next(4)], rng.Next(5) == 0 ? Sun : 0x59b7b3);
        }
        for (int i = 0; i < c.Cells.Length; i++)
        {
            var a = c.Cells[i];
            double fade = Math.Clamp((72 - i % Grid.W) / 27d, 0, 1);
            c.Cells[i] = a with { Fg = Mix(a.Fg, Ink.Void, fade * .87), Bg = Mix(a.Bg, Ink.Void, fade * .96) };
        }
        c.Print(9, 6, "+ ───────────  L E G E N D S   O F  ─────────── +", Gold);
        for (int y = 0; y < Logo.Length; y++)
            for (int x = 0; x < Logo[y].Length; x++)
                if (Logo[y][x] == '1') c.Put(8 + x, 8 + y, y == 6 ? '▓' : '█', Mix(White, Gold, y / 6d));
        c.Center(8, 17, 51, "リ ザ ナ ギ ア の 伝 説", Sun);
        c.Center(8, 19, 51, "─   +   ─", Faint);
    }
}

