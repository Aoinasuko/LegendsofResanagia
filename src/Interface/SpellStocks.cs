namespace Resanagia;

internal sealed partial class Adventure
{
    bool CanCast(string spell) => SpellStock.Remaining(P, spell) != 0 && Mana.CanPay(g, P, Talents.Cost(P, spell));

    string StockLabel(string spell) =>
        SpellStock.Remaining(P, spell) is int count ? Loc.T("UI.SpellStocks.StockLabel.01", count) : Loc.T("UI.SpellStocks.StockLabel.02");

    string StockNotes(string spell)
    {
        string text = Loc.T("UI.SpellStocks.StockNotes.01", StockLabel(spell));
        if (SpellStock.Remaining(P, spell) == 0) text += Loc.T("UI.SpellStocks.StockNotes.02");
        if (P.Silenced > 0) text += Loc.T("UI.SpellStocks.StockNotes.03", P.Silenced);
        return text + "\n\n";
    }

    string ReadingNotes(Item book)
    {
        if (book.Kind != Kind.Book || book.Identified && book.Effect == "白紙") return "";
        string text = Loc.T("UI.SpellStocks.ReadingNotes.01", Talents.Level(P, Talent.読書));
        if (book.Identified)
        {
            int chance = Reading.Chance(P, book);
            var (min, max) = Reading.StockRange(P, book);
            text += Loc.T("UI.SpellStocks.ReadingNotes.02", chance);
            if (KnowsSpell(book.Effect) && SpellStock.Remaining(P, book.Effect) == null)
                text += Loc.T("UI.SpellStocks.ReadingNotes.03");
            else
            {
                string gain = min == max ? min.ToString() : $"{min}～{max}";
                text += Loc.T("UI.SpellStocks.ReadingNotes.04", gain);
                if (KnowsSpell(book.Effect)) text += Loc.T("UI.SpellStocks.ReadingNotes.05", StockLabel(book.Effect));
            }
            if (chance == 100) return text + "\n\n";
        }
        else text += Loc.T("UI.SpellStocks.ReadingNotes.06");
        return text + Loc.T("UI.SpellStocks.ReadingNotes.07");
    }
}
