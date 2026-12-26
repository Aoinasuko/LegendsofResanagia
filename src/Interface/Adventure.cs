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
    enum Page { Title, Create, Play, Pause, Options, RunDirection, DigDirection, BuildDirection, SquareDirection, List, Atlas, Aim, Inspect, Actions, Log, Floors, Dead, End, Museum, Mods }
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
        if (page == Page.List && (sorting || shift && k == Keys.S && canSort))
        {
            SortKey(k, shift);
            return;
        }
        // Both A and Shift+A select the printed row. Direction and binding modes own their keys.
        if (k is >= Keys.A and <= Keys.Z &&
            (page is Page.Title or Page.List or Page.Actions or Page.Pause or Page.Create or Page.Mods or Page.Museum
                or Page.Dead or Page.End or Page.Floors || page == Page.Options && k != Keys.R ||
             page == Page.Atlas && MenuLetters.Index(k, AtlasSiteLimit, AtlasReserved) >= 0)) shift = false;
        if (shift && page is not (Page.Play or Page.SquareDirection) && k != Keys.Tab &&
            !(page == Page.Create && k == Keys.Enter) && !(page == Page.Options && k == Keys.R) &&
            !(page == Page.List && k is Keys.PageUp or Keys.PageDown) &&
            !(page == Page.Atlas && k == Keys.M) && !(page is Page.Aim or Page.Inspect or Page.Atlas && Direction(k) != (0, 0))) return;
        if (page == Page.List && inspectingDetails && InspectKey(k) &&
            (k != Keys.X || (listReserved.Length == 0 && LetterRow(k) < 0))) { CloseMenu(); return; }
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
                    case 4: optionDetail = 0; page = Page.Options; break;
                    case 5: Help(); break;
                    case 6: Exit = true; break;
                }
                break;
            case Page.Create: CreateKey(k, shift); break;
            case Page.Museum: MuseumKey(k, shift); break;
            case Page.Mods: ModsKey(k, shift); break;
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
            case Page.SquareDirection: SquareKey(k); break;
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
    internal static Game Generate(int seed, string? scenario = null, int playerDamagePercent = 100,
        int structurePercent = 100, int historyYears = 500)
    {
        var game = new Game
        {
            Seed = seed, ScenarioId = scenario ?? Scenarios.Default,
            PlayerDamagePercent = playerDamagePercent, StructurePercent = structurePercent, HistoryYears = historyYears
        };
        WorldGen.Generate(game);
        Society.Generate(game, postRequests: false);
        Sim.Spawn(game);
        Errands.Refresh(game);
        Society.SeedRumors(game);
        MartialArts.Stock(game);
        WorldGen.DungeonDoors(game);
        MartialArts.Bury(game);
        Flasias.Begin(game);
        Ecology.Seed(game);
        Errands.Refresh(game);
        game.History = game.History.OrderBy(e => e.Year).ToList();
        ModHooks.WorldCreated(game);
        return game;
    }
    public (int X, int Y, int Width, int Max, string Value, bool Numeric) InputBox =>
        prompt != null ? (12, 21, Grid.W - 24, prompt.Max, prompt.Initial, prompt.Numeric) :
        page == Page.Actions ? (27, 21, 80, 40, actionQuery, false) :
        signEditor != null ? (26, 23, 82, 40, signEditor.Inscription, false) :
        (CreateValueX, CreateY(cursor), 66 - CreateValueX, cursor switch { NameField => 16, AgeField => 48, BackgroundField => 240, _ => 10 },
            Value(cursor), cursor is AgeField or SeedField);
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
        if (cursor is AgeField or SeedField)
        {
            s = s.Normalize(System.Text.NormalizationForm.FormKC);
            if (!s.All(char.IsAsciiDigit) || cursor == SeedField && (!int.TryParse(s, out int seed) || seed < 1))
            { notice = cursor == SeedField ? Loc.T("UI.Adventure.CommitText.02") : Loc.T("UI.Adventure.CommitText.03"); return; }
        }
        options[cursor][0] = s;
    }
    void Start()
    {
        if (!succession) g = Generate(int.Parse(Value(SeedField)), Scenarios.All[storyIndex].Id,
            DamageSteps[choices[DamageField]], DensitySteps[choices[StructureField]], YearSteps[choices[HistoryField]]);
        string bio = Value(BackgroundField);
        // Keep the automatic appearance available to family inheritance only while the text still contains it.
        string look = bio.StartsWith(appearance, StringComparison.Ordinal) ? appearance : "";
        string story = bio[look.Length..].TrimStart();
        var kit = StartingKits.Select(g, SelectedRace.Type.Name, story);
        Site home = StartingKits.Home(g, kit);
        var p = new Actor
        {
            Id = g.Id(),
            Role = Role.Player,
            Name = Value(NameField),
            Age = Value(AgeField),
            Description = look,
            Background = story,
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
        Family.Player(g, p, choices[SexField] == 0 ? Sex.Female : Sex.Male);
        Speeds.Assign(g, p);
        g.PendingTime = 0;
        Family.ChangeTraveler(g, p);
        g.Log(Loc.T("Log.Adventure.Start.01", g.Name, home.Name));
        Society.StartingKit(g, kit);
        ModHooks.HeroStarted(g);
        BaseKnowledge.Observe(g);
        p.ReceiveGold(g, SelectedRace.GoldBonus);
        if (ModHooks.Active) ModHooks.Journey(g, kit.Id);
        home.Discovered = true; g.AwaitingHeir = false; active = true;
        g.ChartSurroundings();
        CreatureLore.ObserveVisible(g);
        g.History.Add(new(g.Year, $"{home.Name}で第{g.Generation}代の旅人、{p.Name}の旅が始まった。"));
        if (Scenarios.Current(g).Welcome is { } welcome) g.Log(Loc.T(welcome, home.Name));
        page = Page.Play; SaveAtExit();
    }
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
        Flasias.Renew(g, silent: true);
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
