using static Resanagia.Ink;

namespace Resanagia;

internal sealed partial class Adventure
{
    void JournalMenu(Item item, Action back)
    {
        if (!Journals.Accessible(g, item)) { back(); return; }
        string heading = item.Label + "    " + Journals.Count(item);
        bool full = (item.Entries?.Count ?? 0) >= Journals.Capacity(item);
        string Topic(JournalTopic t) => Loc.T("Journal.Topic." + t);
        void Menu() => JournalMenu(item, back);

        void Note(JournalEntry? prior, Action cancel) =>
            Prompt(Loc.T("Journal.MemoPrompt", Journals.MemoLimit), prior?.Text ?? "", Journals.MemoLimit, text =>
            {
                if (text.Length == 0 || text == prior?.Text) { cancel(); return; }
                Act(() => Journals.Memo(g, item, text, prior));
            }, cancel);

        void Copy()
        {
            var groups = Journals.Known(g).Where(e => !Journals.Contains(item, e)).GroupBy(e => e.Topic);
            void Select(IGrouping<JournalTopic, JournalEntry> group)
            {
                Open(heading + "    " + Topic(group.Key), group.OrderBy(n => n.Title).Select(n =>
                    new Row(n.Title, n.Text, () => Act(() => Journals.Write(g, item, n)))), Copy,
                    footer: Loc.T("Journal.CopyHint"));
            }
            Open(Loc.T("Journal.Write"), groups.Select(group => new Row(
                Topic(group.Key) + $"    ({group.Count()})", string.Join("\n", group.Select(e => e.Title)),
                () => Select(group), Aqua)), Menu, footer: Loc.T("Journal.Known"));
        }

        void Entry(JournalEntry entry, int index)
        {
            void Cancel() => Browse(index);
            void Details() => Entry(entry, index);
            var choices = new List<Row>();
            if (entry.Topic == JournalTopic.Memo)
                choices.Add(new(Loc.T("Journal.Edit"), entry.Text, () => Note(entry, Details)));
            else
                choices.Add(new(Loc.T("Journal.Learn"), entry.Text, () => Act(() => Journals.Read(g, item, entry)), Aqua));
            choices.Add(new(Loc.T("Journal.Delete"), entry.Text, () =>
                Confirm(Loc.T("Journal.Confirm"), entry.Title, () => Act(() => Journals.Erase(g, item, entry)), Details), Coral));
            Open(entry.Title, choices, Cancel);
        }

        void Browse(int selected = 0)
        {
            Open(heading, item.Entries!.Select((e, j) => new Row($"[{Topic(e.Topic)}]  {e.Title}",
                e.Topic == JournalTopic.Memo ? "\n" + e.Text : e.Text, () => Entry(e, j))),
                Menu, selected, Loc.T("Journal.BrowseHint"));
        }

        bool any = item.Entries is { Count: > 0 };
        bool lessons = item.Entries?.Any(e => e.Topic != JournalTopic.Memo) == true;
        string hint = Loc.T(full ? "Journal.Full" : "Journal.Hint");
        Open(heading, [
            new(Loc.T("Journal.Browse"), any ? Loc.T("Journal.BrowseHint") : Loc.T("Journal.Empty"),
                any ? () => Browse() : null, any ? Paper : Dim),
            new(Loc.T("Journal.LearnAll"), Loc.T("Journal.LearnHint"),
                lessons ? () => Act(() => Society.Use(g, item)) : null, lessons ? Aqua : Dim),
            new(Loc.T("Journal.Write"), hint, full ? null : Copy, full ? Dim : Gold),
            new(Loc.T("Journal.Memo"), hint, full ? null : () => Note(null, Menu), full ? Dim : Paper)
        ], back, any ? 0 : 2);
    }
}
