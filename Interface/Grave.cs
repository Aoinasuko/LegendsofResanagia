using static Resanagia.Ink;

namespace Resanagia;

internal sealed partial class Adventure
{
    // The grave is the only illustration. Keep the inscription within the stone, including wide names.
    void DrawGrave(Grid c)
    {
        const int width = 46, x = (Grid.W - width) / 2;
        void Stone(int row, string text, int color = Dim) => c.Center(x, row, width, text, color);

        Stone(3, "_");
        Stone(4, "_| |_");
        Stone(5, "|_   _|");
        Stone(6, "| |");
        Stone(7, "___________|_|___________");
        Stone(8, ".-'                         '-.");
        Stone(9, ".'                               '.");
        Stone(10, "/                                   \\");
        Stone(11, "/                                     \\");
        Stone(12, "/                                       \\");
        for (int y = 13; y <= 26; y++)
        {
            c.Put(x + 2, y, '|', Dim);
            c.Put(x + width - 3, y, '|', Dim);
        }
        Stone(15, Loc.T("UI.Grave.Epitaph"), Gold);
        Stone(18, Grid.Cut(P.Name, width - 8), White);
        Stone(20, Grid.Cut(Loc.T("UI.Grave.Hero", g.Generation, Loc.Label(P.Species)), width - 8), Paper);
        Stone(23, Grid.Cut(Date, width - 8), Paper);
        Stone(25, Grid.Cut(Loc.T("UI.Grave.Place", Location), width - 8), Dim);
        Stone(27, "|________________________________________|");
        c.Print(x - 7, 26, @"    \|/ ", Moss);
        c.Print(x - 7, 27, @"  \ \|/ /", Moss);
        c.Print(x + width - 2, 27, @"  \|/  /", Moss);
        c.Print(x - 9, 28, @"___\_V_/__", Faint);
        c.Print(x + width - 1, 28, @"__\V/_/____", Faint);
        c.Center(0, 31, Grid.W, Loc.T("UI.Screens.Draw.09"), Dim);
        EndChoices(c, true);
    }
}
