using static Resanagia.Ink;

namespace Resanagia;

internal sealed partial class Adventure
{
    const int NameField = 0, SexField = 1, RaceField = 2, AgeField = 3, FaithField = 4, BackgroundField = 5;
    const int SeedField = 6, DamageField = 7, StructureField = 8, HistoryField = 9;
    static readonly int[] DamageSteps = Enumerable.Range(5, 16).Select(i => i * 10).ToArray();
    static readonly int[] DensitySteps = [50, 100, 200];
    static readonly int[] YearSteps = [300, 500, 700, 1000];
    static readonly string[] Fields = [
        Loc.T("UI.Adventure.Fields.Name"), Loc.T("UI.Adventure.Fields.Sex"), Loc.T("UI.Adventure.Fields.Race"),
        Loc.T("UI.Adventure.Fields.Age"), Loc.T("Faith.Label"), Loc.T("UI.Adventure.Fields.Background"),
        Loc.T("UI.Adventure.Fields.Seed"), Loc.T("Setup.Damage"), Loc.T("Setup.Structures"), Loc.T("Setup.Years")
    ];
    readonly string[][] options = [
        [Loc.T("UI.Adventure.DefaultName")], [Loc.T("UI.Adventure.options.28"), Loc.T("UI.Adventure.options.29")],
        CreatureDefinitions.Playable.Select(r => r.Type.Name).ToArray(), ["22"], Faiths.All.Select(god => god.Id).ToArray(), [""],
        ["1"], DamageSteps.Select(n => FormattableString.Invariant($"x{n / 100.0:0.0}")).ToArray(),
        DensitySteps.Select(n => Loc.T($"Setup.Count{n}")).ToArray(), YearSteps.Select(n => Loc.T("Setup.YearCount", n)).ToArray()
    ];
    readonly int[] choices = new int[Fields.Length];
    CreatureDefinitions.People SelectedRace => CreatureDefinitions.Playable[choices[RaceField]];
    int storyIndex;
    string appearance = "", suggestedBio = "";
    bool PickStory => !succession && Scenarios.All.Count > 1;
    int Last => succession ? SeedField : Fields.Length + (PickStory ? 1 : 0);
    const int CreateValueX = 25;
    static int CreateY(int field) => 2 + field + (field >= SeedField ? 1 : 0);
    bool FixedField(int field) => field == SexField && SelectedRace.Type.FixedSex != null;
    string Value(int n) => n == SexField && SelectedRace.Type.FixedSex is { } sex
        ? Family.SexName(sex) + Loc.T("UI.Adventure.Value.01") : options[n][choices[n]];

    void Registration(bool heir)
    {
        page = Page.Create; detailPage = cursor = 0; succession = heir; storyIndex = 0;
        Array.Clear(choices);
        options[NameField][0] = Loc.T(heir ? "UI.Adventure.DefaultHeir" : "UI.Adventure.DefaultName");
        options[AgeField][0] = "22";
        if (!heir)
        {
            options[SeedField][0] = Random.Shared.Next(1, int.MaxValue).ToString();
            choices[DamageField] = Array.IndexOf(DamageSteps, 100);
            choices[StructureField] = Array.IndexOf(DensitySteps, 100);
            choices[HistoryField] = Array.IndexOf(YearSteps, 500);
        }
        SuggestBio(true);
    }

    void SuggestBio(bool newLook)
    {
        if (newLook) appearance = Society.AppearanceOf(words => words[Random.Shared.Next(words.Length)]);
        string origin = succession
            ? Loc.T(g.Retired ? "Retire.SuccessionBackground" : "UI.Adventure.Registration.01", P.Name)
            : Loc.T(Scenarios.All[storyIndex].Background);
        options[BackgroundField][0] = suggestedBio = appearance + " " + origin;
    }

    void SetStory(int index)
    {
        storyIndex = index;
        if (Value(BackgroundField) == suggestedBio) SuggestBio(false);
    }

    void CreateKey(Keys k, bool shift)
    {
        if (k == Keys.Escape) { ToTitle(); return; }
        if (Direction(k).X != 0)
        {
            detailPage = Cycle(detailPage + Direction(k).X, RegistrationText().Length);
            return;
        }
        detailPage = 0;
        if (k == Keys.R)
        {
            foreach (int i in new[] { SexField, RaceField, FaithField }) choices[i] = Random.Shared.Next(options[i].Length);
            if (Value(BackgroundField) == suggestedBio) SuggestBio(true);
            return;
        }
        if (k is >= Keys.A and <= Keys.Z)
        {
            int field = MenuLetters.Index(k, Last + 1);
            if (field < 0 || FixedField(field)) return;
            cursor = field;
            k = Keys.Enter;
        }
        if (k == Keys.Enter && shift) cursor = Last;
        int dy = Direction(k).Y;
        if (dy != 0)
        {
            int at = cursor + dy;
            while (FixedField(at)) at += dy;
            cursor = Math.Clamp(at, 0, Last);
            return;
        }
        if (cursor == Last)
        {
            if (k != Keys.Enter) return;
            if (!succession && store.Exists)
                Confirm(Loc.T("UI.Adventure.CreateKey.01"), Loc.T("UI.Adventure.CreateKey.02"), Start, () => { page = Page.Create; cursor = Last; });
            else Start();
            return;
        }
        if (FixedField(cursor)) return;
        if (cursor is NameField or AgeField or BackgroundField or SeedField)
        {
            if (k == Keys.Enter) Editing = true;
            return;
        }
        if (k == Keys.Enter) ChooseField(cursor);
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

    // Enter or a field letter opens a picker.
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
        Open(Fields[field], options[field].Select((s, i) => new Row(field == RaceField ? Loc.Label(s) : s,
            field == RaceField ? RaceDetails(CreatureDefinitions.Playable[i]) : FieldHint(field, i),
            () => { choices[field] = i; Return(); })), Return, choices[field]);
    }

    static string FieldHint(int field, int choice) => field switch
    {
        SeedField => Loc.T("Setup.SeedHint"),
        DamageField => Loc.T("Setup.DamageHint", DamageSteps[choice]),
        StructureField => Loc.T("Setup.CountHint", DensitySteps[choice]),
        HistoryField => Loc.T("Setup.YearsHint", YearSteps[choice] + 1),
        _ => ""
    };

    string[][] RegistrationText()
    {
        if (cursor == FaithField) return SplitText(FaithDetails(Faiths.All[choices[FaithField]]));
        if (cursor >= SeedField && cursor < Last)
            return SplitText((cursor == Fields.Length ? Loc.T(Scenarios.All[storyIndex].Background)
                : FieldHint(cursor, choices[cursor])) + "\n" + Loc.T("Setup.Inherited"));
        return SplitText(RaceDetails(SelectedRace) + "\n" + Fields[BackgroundField] + "\n" + Value(BackgroundField));
    }

    void DrawCreate(Grid c)
    {
        string world = succession ? Loc.T("UI.Screens.DrawCreate.01", g.Name, g.Year) : Loc.T("UI.Screens.DrawCreate.02");
        ListHead(c, Loc.T("UI.Screens.DrawCreate.03") + "  " + world, Loc.T("Setup.Character"), 1, 1, cursor + 1, Last + 1);
        if (!succession) c.Print(2, CreateY(SeedField) - 1, Loc.T("Setup.World"), Sun);
        for (int i = 0; i < Last; i++)
        {
            bool story = i == Fields.Length;
            string value = story ? Scenarios.All[storyIndex].Name : i == FaithField ? DivineName(Faiths.All[choices[i]]) :
                i == RaceField ? Loc.Label(Value(i)) : Value(i);
            string label = story ? Loc.T("Scenario.Label") : Fields[i];
            int y = CreateY(i);
            if (!FixedField(i)) ListLine(c, y - 2, Grid.Cut(label, CreateValueX - 7), cursor == i, letterIndex: i);
            else c.Print(6, y, Grid.Cut(label, CreateValueX - 7), Dim);
            c.Print(CreateValueX, y, Grid.Cut(value, 66 - CreateValueX), FixedField(i) ? Dim : cursor == i ? White : Paper);
        }
        ListLine(c, CreateY(Last) - (succession ? 3 : 2), Ui("Start"), cursor == Last, Sun, letterIndex: Last);
        string subject = cursor == FaithField ? DivineName(Faiths.All[choices[FaithField]]) :
            cursor >= SeedField && cursor < Last ? cursor == Fields.Length ? Loc.T("Scenario.Label") : Fields[cursor] :
            Loc.Label(Value(RaceField));
        var pages = RegistrationText();
        ReadPane(c, subject, pages, detailPage);
        if (Editing) c.Print(2, 43, Loc.T("UI.Screens.DrawCreate.10"), Aqua);
        else Guide(c, Last + 1, pages.Length > 1, false, true, extra: Ui("Create"));
    }
}
