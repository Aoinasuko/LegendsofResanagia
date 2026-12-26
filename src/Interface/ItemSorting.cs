using System.Globalization;
using static Resanagia.Ink;

namespace Resanagia;

internal sealed partial class Adventure
{
    enum ItemOrder { Name, Weight, Price, Rarity, Acquired, Original }
    static readonly ItemOrder[] SortOptions = Enum.GetValues<ItemOrder>();
    ItemOrder sortBy = ItemOrder.Original;
    bool descending, sorting, canSort, sortReverse;
    int sortCursor;
    List<Row> originalRows = [];
    string listReserved = "";

    static string SortName(ItemOrder order, bool reverse) =>
        Ui("Sort" + order) + (order == ItemOrder.Original ? "" : reverse ? " ↓" : " ↑");

    void FocusOriginal(int index)
    {
        var selected = originalRows[Math.Clamp(index, 0, originalRows.Count - 1)];
        cursor = rows.FindIndex(row => ReferenceEquals(row, selected));
    }

    // Reorder the display only. Inventory stacks, container operations, and menu
    // closures keep their original indices. Rows such as "Share" stay in place.
    List<Row> OrderedRows()
    {
        if (!canSort || sortBy == ItemOrder.Original) return originalRows;
        var result = new List<Row>(originalRows);
        var names = StringComparer.Create(CultureInfo.GetCultureInfo(Loc.Language == "Japanese" ? "ja-JP" : "en-US"), true);
        long Number(Row row)
        {
            var i = row.SortItem!;
            return sortBy switch
            {
                ItemOrder.Weight => (long)Inventory.Mass(i) * row.SortCount,
                ItemOrder.Price => row.SortPrice ?? (long)(i.Kind == Kind.Gold ? i.Coins : i.Price) * row.SortCount,
                ItemOrder.Rarity => i.Identified ? (long)i.Rarity : -1,
                ItemOrder.Acquired => Inventory.AcquisitionOrder(i, P),
                _ => 0
            };
        }
        bool Unknown(Row row) => sortBy == ItemOrder.Rarity && !row.SortItem!.Identified ||
            sortBy == ItemOrder.Acquired && Inventory.AcquisitionOrder(row.SortItem!, P) == 0;

        for (int start = 0, end; start < originalRows.Count; start = end)
        {
            end = start + 1;
            while (end < originalRows.Count && originalRows[end].Section == originalRows[start].Section) end++;
            var items = originalRows.GetRange(start, end - start).Where(row => row.SortItem != null);
            // A local shop or a new stack may have no acquisition date. Do not infer
            // an unidentified item's rarity from its position, even in reverse order.
            var knownFirst = items.OrderBy(Unknown);
            IEnumerable<Row> ordered = sortBy == ItemOrder.Name
                ? descending ? knownFirst.ThenByDescending(r => r.SortItem!.Label, names) : knownFirst.ThenBy(r => r.SortItem!.Label, names)
                : descending ? knownFirst.ThenByDescending(Number) : knownFirst.ThenBy(Number);
            int target = start;
            foreach (var item in ordered)
            {
                while (result[target].SortItem == null) target++;
                result[target++] = item;
            }
        }
        return result;
    }

    void SelectOrder(int index)
    {
        sortCursor = index;
        var order = SortOptions[index];
        sortReverse = order == sortBy ? descending : order is ItemOrder.Price or ItemOrder.Weight or ItemOrder.Rarity;
    }

    void SortKey(Keys k, bool shift)
    {
        if (!sorting)
        {
            sorting = true;
            SelectOrder(sortBy == ItemOrder.Original ? 0 : (int)sortBy);
            return;
        }
        if (k == Keys.Escape || (k == Keys.S && shift)) { sorting = false; return; }
        int letter = MenuLetters.Index(k, SortOptions.Length);
        if (letter >= 0)
        {
            if (letter != sortCursor) SelectOrder(letter);
        }
        else if (Direction(k).X != 0)
        {
            if (SortOptions[sortCursor] != ItemOrder.Original) sortReverse = !sortReverse;
            return;
        }
        else if (k is not (Keys.Enter or Keys.Space))
        {
            int next = MoveRow(k, sortCursor, 0, SortOptions.Length);
            if (next != sortCursor) SelectOrder(next);
            return;
        }

        var selected = rows[cursor];
        sortBy = SortOptions[sortCursor];
        descending = sortReverse;
        rows = OrderedRows();
        cursor = rows.FindIndex(row => ReferenceEquals(row, selected));
        listVisits.Clear();
        sorting = false;
    }

    void DrawSort(Grid c)
    {
        c.Print(69, 0, Ui("SortTitle"), Gold);
        for (int i = 0; i < SortOptions.Length; i++)
        {
            var order = SortOptions[i];
            bool active = sortCursor == i;
            if (active) c.Print(69, 1 + i, ">", Aqua);
            c.Print(71, 1 + i, MenuLetters.Label(i), active ? Aqua : Dim);
            c.Print(74, 1 + i, Ui("Sort" + order), active ? Aqua : Paper);
            if (active && order != ItemOrder.Original)
                c.Print(99, 1 + i, Ui(sortReverse ? "Descending" : "Ascending"), Aqua);
            if (order == sortBy) c.Print(123, 1 + i, Ui("Current"), Moss);
        }
        c.Print(2, 43, Ui("SortGuide"), Aqua, width: 132);
    }
}
