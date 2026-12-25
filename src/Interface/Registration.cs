using static Resanagia.Ink;

namespace Resanagia;

internal sealed partial class Adventure
{
    const int CreateValueX = 29;
    static int CreateY(int field) => 7 + field * 2;
    bool FixedField(int field) => field == 8 && succession || field == 9 && SelectedRace.Type.FixedSex != null;

    void SetStory(int index)
    {
        bool automatic = Value(7) == Loc.T(Scenarios.All[storyIndex].Background);
        storyIndex = index;
        if (automatic) options[7][0] = Loc.T(Scenarios.All[index].Background);
    }

    static string RaceDetails(CreatureDefinitions.People race)
    {
        var stats = AttributesOf(s => race.Type.InitialStats[(int)s]);
        var abilities = SkillDefinitions.All.Select(s => (s.Name, s.For(race.Type.Name).Rate)).ToList();
        string Preview(bool strong) => string.Join(Loc.T("UI.Screens.Preview.01"), abilities.Where(s => strong ? s.Rate > 100 : s.Rate < 100)
            .OrderByDescending(s => Math.Abs(s.Rate - 100)).Take(2).Select(s => Loc.Label(s.Name)).DefaultIfEmpty(Loc.T("UI.Screens.Preview.02")));
        return string.Join("\n", Loc.T("UI.Screens.DrawCreate.09", Family.Life(race.Type.Name)),
            Loc.Label(race.Gift), "", stats, "", Loc.T("UI.Screens.DrawCreate.05", Preview(true)),
            Loc.T("UI.Screens.DrawCreate.06", Preview(false)));
    }

    // Enter or a field letter opens a picker. Left and right still preview without leaving the form.
    void ChooseField(int field)
    {
        void Return() { cursor = field; page = Page.Create; }
        if (field == FaithField)
        {
            Open(Fields[field], Faiths.All.Select((god, i) => new Row(DivineName(god), FaithDetails(god),
                () => { choices[field] = i; Return(); })), Return, choices[field]);
            return;
        }
        if (field == Fields.Length)
        {
            Open(Loc.T("Scenario.Label"), Scenarios.All.Select((s, i) => new Row(s.Name, Loc.T(s.Background),
                () => { SetStory(i); Return(); })), Return, storyIndex);
            return;
        }
        Open(Fields[field], options[field].Select((s, i) => new Row(field == 2 ? Loc.Label(s) : s,
            field == 2 ? RaceDetails(CreatureDefinitions.Playable[i]) : "",
            () => { choices[field] = i; Return(); })), Return, choices[field]);
    }

    void DrawCreate(Grid c)
    {
        c.Print(7, 3, Loc.T("UI.Screens.DrawCreate.03"), Gold);
        c.Print(80, 3, succession ? Loc.T("UI.Screens.DrawCreate.01", g.Name, g.Year) : Loc.T("UI.Screens.DrawCreate.02"), Dim);
        for (int i = 0; i < Last; i++)
        {
            int y = CreateY(i);
            bool selected = cursor == i;
            bool story = i == Fields.Length;
            if (!FixedField(i)) MenuLetters.Mark(c, 7, y, i, selected);
            c.Print(12, y, story ? Loc.T("Scenario.Label") : Fields[i], selected ? Aqua : Dim);
            string value = story ? Scenarios.All[storyIndex].Name : i == FaithField ? DivineName(Faiths.All[choices[i]]) : i == 2 ? Loc.Label(Value(i)) : Value(i);
            c.Print(CreateValueX, y, Grid.Cut(value, 47), FixedField(i) ? Dim : selected ? White : Paper);
        }
        MenuLetters.Mark(c, 7, 32, Last, cursor == Last);
        c.Print(12, 32, Loc.T("UI.Screens.DrawCreate.08"), cursor == Last ? Aqua : Sun);

        if (cursor == FaithField)
        {
            God god = Faiths.All[choices[FaithField]];
            c.Print(80, 7, Grid.Cut(DivineName(god), 50), Gold);
            c.Paragraph(80, 9, 50, FaithDetails(god), Paper, 27);
        }
        else
        {
            c.Print(80, 7, Loc.Label(Value(2)), Aqua);
            c.Paragraph(80, 9, 50, RaceDetails(SelectedRace), Paper, 12);
        }
        if (cursor != FaithField && Grid.Width(Value(7)) > 47)
        {
            c.Print(80, 23, Fields[7], Gold);
            c.Paragraph(80, 25, 50, Value(7), Paper, 8);
        }
        c.Print(7, 38, Editing ? Loc.T("UI.Screens.DrawCreate.10") : Loc.T("UI.Screens.DrawCreate.11"), Dim);
    }
}
