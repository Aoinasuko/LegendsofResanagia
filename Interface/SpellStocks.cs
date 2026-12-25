namespace Resanagia;

internal sealed partial class Adventure
{
    bool CanCast(string spell) => SpellStock.Remaining(P, spell) != 0 && Mana.CanPay(g, P, Talents.Cost(P, spell));

    string StockLabel(string spell) =>
        SpellStock.Remaining(P, spell) is int count ? $"残り {count} 回" : "無制限";

    string StockNotes(string spell)
    {
        string text = $"ストック    {StockLabel(spell)}";
        if (SpellStock.Remaining(P, spell) == 0) text += "\n魔法書を読み直して補充しよう。";
        if (P.Silenced > 0) text += $"\n沈黙中。あと {P.Silenced} ターンは唱えられない。";
        return text + "\n\n";
    }

    string ReadingNotes(Item book)
    {
        if (book.Kind != Kind.Book || book.Identified && book.Effect == "白紙") return "";
        string text = $"読書 Lv {Talents.Level(P, Talent.読書)}";
        if (book.Identified)
        {
            int chance = Reading.Chance(P, book);
            var (min, max) = Reading.StockRange(P, book);
            text += $"    成功率 {chance}%\n";
            if (KnowsSpell(book.Effect) && SpellStock.Remaining(P, book.Effect) == null)
                text += "自分で唱えられる回数は無制限。";
            else
            {
                string gain = min == max ? min.ToString() : $"{min}～{max}";
                text += $"成功時のストック    ＋{gain} 回";
                if (KnowsSpell(book.Effect)) text += $"    現在 {StockLabel(book.Effect)}";
            }
            if (chance == 100) return text + "\n\n";
        }
        else text += "    成功率 不明";
        return text + "\n失敗時は何も起きない 50％、混乱 30％、\n周囲で魔法が暴走 20％。\n\n";
    }
}
