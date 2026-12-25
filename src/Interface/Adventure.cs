using static Resanagia.Ink;

namespace Resanagia;

public partial class Game
{
    public bool AwaitingHeir;
    public bool Retired;
    public int MarkX = -1, MarkY = -1;
    public string MarkName = "";
}

internal sealed partial class Adventure
{
    enum Page { Title, Create, Play, Pause, Options, RunDirection, DigDirection, BuildDirection, InteractDirection, List, Atlas, Aim, Inspect, Actions, Log, Floors, Dead, End, Museum, Mods }
    Page page;
    readonly Store store;
    Game g = null!;
    Actor P => g.Player;
    Tile Here => g.At(P.X, P.Y, P.Z);
    Site? Local => g.Site(Here.SiteId);
    int cursor;
    string notice = "";
    bool active;
    bool succession;
    internal bool NoMusic;
    internal BgmContext MusicContext()
    {
        if (page == Page.Create || active && g.AwaitingHeir) return new(BgmScene.Creation, null, false);
        if (!active) return new(BgmScene.Title, null, false);
        if (page == Page.Dead || !P.Alive) return new(BgmScene.GameOver, g, false);
        bool fighting = g.Turn < g.BattleUntil || g.Actors.Any(a => a.Hostile && !a.Companion && a.Alive &&
            !Sim.Immobilized(a) && a.Sleep <= 0 && a.Distance(P) <= 8 && Sim.CanSee(g, a));
        return new(BgmScene.World, g, fighting);
    }
    public bool Exit, Editing;
    public Adventure(Store storage)
    {
        store = storage;
        cursor = store.Exists ? 0 : 1;
        Settings = Preferences.Load(store.PreferencesPath, out notice);
        DisplayRules.Use(Settings);
        if (ContentPacks.RecoveryError != null) OpenMods();
    }
    static int Cycle(int i, int length) => (i % length + length) % length;
    static (int X, int Y) Direction(Keys k) => k switch
    {
        Keys.Left or Keys.NumPad4 => (-1, 0),
        Keys.Right or Keys.NumPad6 => (1, 0),
        Keys.Up or Keys.NumPad8 => (0, -1),
        Keys.Down or Keys.NumPad2 => (0, 1),
        Keys.NumPad7 => (-1, -1),
        Keys.NumPad9 => (1, -1),
        Keys.NumPad1 => (-1, 1),
        Keys.NumPad3 => (1, 1),
        _ => (0, 0)
    };
    public void Key(Keys k, bool shift = false)
    {
        if (Editing) return;
        // Prompts use literal keys, before shortcuts, menu letters or movement.
        if (PendingInput) { Answer(k | (shift ? Keys.Shift : Keys.None)); return; }
        shift |= k.HasFlag(Keys.Shift);
        k &= Keys.KeyCode;
        notice = "";
        if (Walking)
        {
            StopWalking(Loc.T("UI.Adventure.Key.01"));
            if (k != Keys.Escape) return;
        }
        if (page == Page.Options && captureKey) { CaptureShortcut(k, shift); return; }
        // Both A and Shift+A select the printed row. Direction and binding modes own their keys.
        if (k is >= Keys.A and <= Keys.Z &&
            (page is Page.Title or Page.List or Page.Actions or Page.Pause or Page.Create or Page.Mods or Page.Museum
                or Page.Dead or Page.End or Page.Floors || page == Page.Options && k != Keys.R ||
             page == Page.Atlas && MenuLetters.Index(k, AtlasSiteLimit, AtlasReserved) >= 0)) shift = false;
        if (shift && page is not (Page.Play or Page.InteractDirection) && k != Keys.Tab &&
            !(page == Page.Create && k == Keys.Enter) && !(page == Page.Options && k == Keys.R) &&
            !(page == Page.List && k is Keys.PageUp or Keys.PageDown) &&
            !(page == Page.Atlas && k == Keys.M) && !(page is Page.Aim or Page.Inspect or Page.Atlas && Direction(k) != (0, 0))) return;
        if (page == Page.List && inspectingDetails && InspectKey(k) &&
            (k != Keys.X || LetterRow(k) < 0)) { CloseMenu(); return; }
        if (page == Page.Play && Settings.Bindings.Count != 0)
        {
            var key = Shortcuts.Resolve(Settings.Bindings, k | (shift ? Keys.Shift : Keys.None));
            k = key & Keys.KeyCode;
            shift = key.HasFlag(Keys.Shift);
        }

        if (!shift && k == Keys.F1 && page is Page.Play or Page.Title or Page.Pause) { Help(); return; }
        switch (page)
        {
            case Page.Title:
                if (k is Keys.Up or Keys.Down or Keys.NumPad2 or Keys.NumPad8)
                    cursor = Cycle(cursor + Direction(k).Y, TitleItems.Length);
                int option = MenuLetters.Index(k, TitleItems.Length);
                if (option >= 0) { cursor = option; k = Keys.Enter; }
                if (k == Keys.N) { cursor = 1; k = Keys.Enter; }
                if (k == Keys.M) { cursor = 2; k = Keys.Enter; }

                if (k != Keys.Enter) break;
                switch (cursor)
                {
                    case 0:
                        if (!store.Exists) { notice = Loc.T("UI.Adventure.Key.02"); break; }
                        try
                        {
                            g = store.Load(); active = true;
                            if (g.AwaitingHeir) SelectHeir();
                            else if (g.Retired) { page = Page.Play; pausePoint = PausePoint.Retired; }
                            else if (!P.Alive) page = Page.Dead;
                            else { page = Page.Play; g.Log(Loc.T("Log.Adventure.Key.01")); }
                        }
                        catch (Exception ex) { notice = Loc.T("UI.Adventure.Key.03") + ex.Message; active = false; }
                        break;
                    case 1: Registration(false); break;
                    case 2: VisitMuseum(); break;
                    case 3: OpenMods(); break;
                    case 4: page = Page.Options; break;
                    case 5: Help(); break;
                    case 6: Exit = true; break;
                }
                break;
            case Page.Create: CreateKey(k, shift); break;
            case Page.Museum: MuseumKey(k); break;
            case Page.Mods: ModsKey(k); break;
            case Page.Play: PlayKey(k, shift); break;
            case Page.Pause: PauseKey(k); break;
            case Page.Options: OptionsKey(k, shift); break;
            case Page.RunDirection:
                if (k == Keys.Escape) { page = Page.Actions; break; }
                var (dx, dy) = Direction(k);
                if (dx != 0 || dy != 0) { CloseMenu(); StartRun(dx, dy); }
                break;
            case Page.DigDirection:
            case Page.BuildDirection: WorkDirection(k); break;
            case Page.InteractDirection: InteractDirection(k); break;
            case Page.Floors: FloorKey(k, shift); break;
            case Page.List: MenuKey(k, shift); break;
            case Page.Atlas: AtlasKey(k, shift); break;
            case Page.Aim: AimKey(k, shift); break;
            case Page.Inspect: LookKey(k, shift); break;
            case Page.Actions: ActionKey(k, shift); break;
            case Page.Log: ScrollLog(k); break;
            case Page.Dead:
                if (k is Keys.Enter or Keys.A) NextGeneration();
                if (k is Keys.Escape or Keys.B) ToTitle();
                break;
            case Page.End:
                if (k is Keys.Enter or Keys.A) page = Page.Play;
                if (k is Keys.Escape or Keys.B) ToTitle();
                break;
        }
    }
    void ToTitle()
    {
        if (!SaveAtExit()) return;
        active = false; page = Page.Title; cursor = store.Exists ? 0 : 1;
    }
    public bool SaveAtExit()
    {
        if (!active) return true;
        bool saved;
        try { store.Save(g); notice = Loc.T("UI.Adventure.SaveAtExit.01"); saved = true; }
        catch (Exception e) { notice = Loc.T("UI.Adventure.SaveAtExit.02") + e.Message; saved = false; }
        if (Settings.SaveSound) Signal?.Invoke(!saved);
        return saved;
    }
    internal static Game Generate(int seed, string? scenario = null)
    {
        var game = new Game { Seed = seed, ScenarioId = scenario ?? Scenarios.Default };
        WorldGen.Generate(game);
        Society.Generate(game, postRequests: false);
        Sim.Spawn(game);
        Errands.Refresh(game);
        Society.SeedRumors(game);
        game.History = game.History.OrderBy(e => e.Year).ToList();
        ModHooks.WorldCreated(game);
        return game;
    }
    CreatureDefinitions.People SelectedRace => CreatureDefinitions.Playable[choices[2]];
    static readonly string[] Fields = [Loc.T("UI.Adventure.Fields.Name"), Loc.T("UI.Adventure.Fields.Age"), Loc.T("UI.Adventure.Fields.Race"), Loc.T("UI.Adventure.Fields.Eyes"), Loc.T("UI.Adventure.Fields.Skin"), Loc.T("UI.Adventure.Fields.Hair"), Loc.T("UI.Adventure.Fields.Features"), Loc.T("UI.Adventure.Fields.Background"), Loc.T("UI.Adventure.Fields.Seed"), Loc.T("UI.Adventure.Fields.Sex"), Loc.T("Faith.Label")];
    readonly string[][] options = [
        [Loc.T("UI.Adventure.DefaultName")],["22"],CreatureDefinitions.Playable.Select(r => r.Type.Name).ToArray(),
        [Loc.T("UI.Adventure.options.01"),Loc.T("UI.Adventure.options.02"),Loc.T("UI.Adventure.options.03"),Loc.T("UI.Adventure.options.04"),Loc.T("UI.Adventure.options.05"),Loc.T("UI.Adventure.options.06")],
        [Loc.T("UI.Adventure.options.07"),Loc.T("UI.Adventure.options.08"),Loc.T("UI.Adventure.options.09"),Loc.T("UI.Adventure.options.10"),Loc.T("UI.Adventure.options.11"),Loc.T("UI.Adventure.options.12")],
        [Loc.T("UI.Adventure.options.13"),Loc.T("UI.Adventure.options.14"),Loc.T("UI.Adventure.options.15"),Loc.T("UI.Adventure.options.16"),Loc.T("UI.Adventure.options.17"),Loc.T("UI.Adventure.options.18")],
        [Loc.T("UI.Adventure.options.19"),Loc.T("UI.Adventure.options.20"),Loc.T("UI.Adventure.options.21"),Loc.T("UI.Adventure.options.22"),Loc.T("UI.Adventure.options.23"),Loc.T("UI.Adventure.options.24"),Loc.T("UI.Adventure.options.25"),Loc.T("UI.Adventure.options.26")],
        [Loc.T("UI.Adventure.options.27")],
        ["1"], [Loc.T("UI.Adventure.options.28"), Loc.T("UI.Adventure.options.29")], Faiths.All.Select(god => god.Id).ToArray()
    ];
    readonly int[] choices = new int[Fields.Length];
    string Value(int n) => n == 9 && SelectedRace.Type.FixedSex is { } sex
        ? Family.SexName(sex) + Loc.T("UI.Adventure.Value.01") : options[n][choices[n]];
    int storyIndex;
    bool PickStory => !succession && Scenarios.All.Count > 1;
    int Last => Fields.Length + (PickStory ? 1 : 0);
    public (int X, int Y, int Width, int Max, string Value, bool Numeric) InputBox =>
        prompt != null ? (12, 21, Grid.W - 24, prompt.Max, prompt.Initial, prompt.Numeric) :
        page == Page.Actions ? (27, 21, 80, 40, actionQuery, false) :
        signEditor != null ? (26, 23, 82, 40, signEditor.Inscription, false) :
        (CreateValueX, CreateY(cursor), 49, cursor switch { 0 => 16, 1 => 48, 7 => 120, _ => 10 }, Value(cursor), cursor is 1 or 8);
    public void CommitText(string input)
    {
        if (prompt is { } current)
        {
            prompt = null;
            Editing = false;
            current.Accept(new string(input.Where(c => !char.IsControl(c) && !char.IsSurrogate(c)).Take(current.Max).ToArray()).Trim());
            return;
        }
        if (page == Page.Actions) { SubmitQuery(input); return; }
        if (signEditor != null) { CommitInscription(input); return; }
        string s = new(input.Where(c => !char.IsControl(c) && !char.IsSurrogate(c)).ToArray());
        s = s.Trim();
        if (s.Length == 0) { notice = Loc.T("UI.Adventure.CommitText.01"); return; }
        if (cursor is 1 or 8)
        {
            s = s.Normalize(System.Text.NormalizationForm.FormKC);
            if (!s.All(char.IsAsciiDigit) || cursor == 8 && (!int.TryParse(s, out _) || int.Parse(s) < 1))
            { notice = cursor == 8 ? Loc.T("UI.Adventure.CommitText.02") : Loc.T("UI.Adventure.CommitText.03"); return; }
        }
        options[cursor][0] = s;
    }
    void Registration(bool heir)
    {
        page = Page.Create; cursor = 0; succession = heir;
        storyIndex = 0;
        if (!heir) options[7][0] = Loc.T(Scenarios.All[storyIndex].Background);
        options[8][0] = (heir ? g.Seed : Random.Shared.Next(1, int.MaxValue)).ToString();
        if (heir)
        {
            options[0][0] = Loc.T("UI.Adventure.DefaultHeir");
            options[7][0] = Loc.T(g.Retired ? "Retire.SuccessionBackground" : "UI.Adventure.Registration.01", P.Name);
        }
    }
    void CreateKey(Keys k, bool shift)
    {
        if (k == Keys.Escape) { ToTitle(); return; }
        if (k == Keys.R)
        {
            for (int i = 2; i <= 6; i++) choices[i] = Random.Shared.Next(options[i].Length);
            choices[9] = Random.Shared.Next(2);
            choices[FaithField] = Random.Shared.Next(Faiths.All.Length);
            return;
        }
        if (k is >= Keys.A and <= Keys.Z)
        {
            int field = MenuLetters.Index(k, Last + 1);
            if (field < 0 || FixedField(field)) return;
            cursor = field;
            k = Keys.Enter;
        }
        if (k == Keys.Enter && shift) { cursor = Last; k = Keys.Enter; }
        var (dx, dy) = Direction(k);
        if (dy != 0 || k == Keys.Tab)
        {
            int step = dy == 0 ? (shift ? -1 : 1) : dy;
            cursor = Cycle(cursor + step, Last + 1);
            if (succession && cursor == 8) cursor += step;
            return;
        }
        if (cursor == Last)
        {
            if (k == Keys.Enter)
            {
                if (!succession && store.Exists)
                    Confirm(Loc.T("UI.Adventure.CreateKey.01"), Loc.T("UI.Adventure.CreateKey.02"), Start, () => { page = Page.Create; cursor = Last; });
                else Start();
            }
            return;
        }
        if (FixedField(cursor)) return;
        if (k == Keys.Enter && (cursor == Fields.Length || cursor == FaithField || options[cursor].Length > 1))
        {
            ChooseField(cursor);
            return;
        }
        if (cursor == Fields.Length && PickStory)
        {
            if (dx != 0) SetStory(Cycle(storyIndex + dx, Scenarios.All.Count));
            return;
        }

        if (options[cursor].Length == 1 && cursor != FaithField) { if (k == Keys.Enter) Editing = true; }
        else if (dx != 0) choices[cursor] = Cycle(choices[cursor] + dx, options[cursor].Length);
    }
    void Start()
    {
        if (!succession) g = Generate(int.Parse(Value(8)), Scenarios.All[storyIndex].Id);
        var kit = StartingKits.Select(g, SelectedRace.Type.Name, Value(7));
        Site home = StartingKits.Home(g, kit);
        var p = new Actor
        {
            Id = g.Id(),
            Role = Role.Player,
            Name = Value(0),
            Age = Value(1),
            Description = Appearance,
            Background = Value(7),
            Color = Sun,
            X = home.X,
            Y = home.Y
        };
        if (g.Occupant(p.X, p.Y) != null)
        {
            var spot = g.Cells(home, 0).Where(c => c.Tile.Walkable && g.Occupant(c.X, c.Y) == null)
                .MinBy(c => p.Distance(c.X, c.Y));
            p.X = spot.X; p.Y = spot.Y;
        }
        SelectedRace.Type.Apply(p);
        p.FaithId = Value(FaithField);
        Family.Player(g, p, choices[9] == 0 ? Sex.Female : Sex.Male);
        Speeds.Assign(g, p);
        g.PendingTime = 0;
        Family.ChangeTraveler(g, p);
        Society.StartingKit(g, kit);
        ModHooks.HeroStarted(g);
        BaseKnowledge.Observe(g);
        p.ReceiveGold(g, SelectedRace.GoldBonus);
        if (ModHooks.Active) ModHooks.Journey(g, kit.Id);
        home.Discovered = true; g.AwaitingHeir = false; active = true;
        g.ChartSurroundings();
        CreatureLore.ObserveVisible(g);
        g.History.Add(new(g.Year, $"{home.Name}で第{g.Generation}代の旅人、{p.Name}の旅が始まった。"));
        g.Log(Loc.T(Scenarios.Current(g).Welcome, home.Name));
        g.Log(Loc.T("Log.Adventure.Start.02"));
        page = Page.Play; SaveAtExit();
    }
    string Appearance => Loc.T("UI.Adventure.Appearance.01", Value(3), Value(4), Value(5)) + (choices[6] > 0 ? Value(6) : "");
    void NextGeneration()
    {
        if (g.Retired)
        {
            foreach (var item in P.Bag.Where(Markets.Unpaid).ToArray()) Markets.Return(g, item);
            g.History.Add(new(g.Year, Loc.T("Retire.History", P.Name, Location)));
        }
        else
        {
            Family.OnDeath(g, P);
            g.History.Add(new(g.Year, $"旅人{P.Name}が{Location}で力尽きた。"));
        }
        foreach (var a in g.Actors.Where(a => a.Companion)) { a.Companion = false; a.HomeX = a.X; a.HomeY = a.Y; a.HomeZ = a.Z; }
        Detention.Succession(g);
        Justice.Succession(g);
        g.Generation++; g.AwaitingHeir = true; g.MarkX = -1;
        g.BattleUntil = 0;
        g.StudyNotes.Clear();
        Freshness.Advance(g, 2 * Game.TurnsPerYear / Game.TurnsPerHour);
        for (int n = 0; n < 2; n++) WorldGen.AdvanceYear(g);
        Markets.Day(g);
        Guilds.Advance(g);
        g.Turn += 2L * Game.TurnsPerYear;
        Farming.CatchUp(g);
        Errands.Refresh(g);
        Discipline.Tick(g);
        foreach (var a in g.Actors.Where(a => a.Alive))
        {
            // A guard remembers the fallen adventurer's crime, not a stranger's.
            a.Rest = Actor.MaxRest;
            a.Sleep = 0;
            if (a.BandId != 0 || a.Role is Role.Monster or Role.Boss or Role.Demon or Role.Giant) continue;
            a.Hostile = false; a.Alert = 0;
            a.Affinity = a.Role is Role.Animal or Role.Beast ? 0 : Personality.FirstContact(a, g.Roll(-5, 16));
        }
        g.Messages.Clear(); g.Log(Loc.T("Log.Adventure.NextGeneration.01", g.Year));
        SaveAtExit(); SelectHeir();
    }
}
