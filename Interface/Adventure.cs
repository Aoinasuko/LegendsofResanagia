using static Resanagia.Ink;

namespace Resanagia;

public partial class Game
{
    public bool AwaitingHeir;
    public int MarkX = -1, MarkY = -1;
    public string MarkName = "";
}

internal sealed partial class Adventure
{
    enum Page { Title, Create, Play, Pause, Options, RunDirection, DigDirection, BuildDirection, List, Atlas, Aim, Inspect, Actions, Log, Floors, Dead, End, Museum }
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
    public bool Exit, Editing;
    public Adventure(Store storage)
    {
        store = storage;
        cursor = store.Exists ? 0 : 1;
        Settings = Preferences.Load(store.PreferencesPath, out notice);
    }
    static int Cycle(int i, int length) => (i % length + length) % length;
    static (int X, int Y) Direction(Keys k) => k switch
    {
        Keys.Left or Keys.NumPad4 => (-1, 0),
        Keys.Right or Keys.NumPad6 => (1, 0),
        Keys.Up or Keys.NumPad8 => (0, -1),
        Keys.Down or Keys.NumPad2 => (0, 1),
        Keys.NumPad7 or Keys.Q => (-1, -1),
        Keys.NumPad9 or Keys.E => (1, -1),
        Keys.NumPad1 or Keys.Z => (-1, 1),
        Keys.NumPad3 => (1, 1),
        _ => (0, 0)
    };
    public void Key(Keys k, bool shift = false)
    {
        if (Editing) return;
        shift |= k.HasFlag(Keys.Shift);
        k &= Keys.KeyCode;
        notice = "";
        if (Walking)
        {
            StopWalking("キー入力で中断。");
            if (k != Keys.Escape) return;
        }
        if (page == Page.Options && captureKey) { CaptureShortcut(k, shift); return; }
        if (shift && page != Page.Play && k != Keys.Tab &&
            !(page == Page.Create && k == Keys.Enter) && !(page == Page.Options && k == Keys.R) &&
            !(page == Page.List && k is Keys.PageUp or Keys.PageDown) &&
            !(page is Page.Aim or Page.Inspect or Page.Atlas && Direction(k) != (0, 0))) return;
        if (page == Page.List && inspectingDetails && !shift && InspectKey(k)) { CloseMenu(); return; }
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
                if (k == Keys.N) { cursor = 1; k = Keys.Enter; }
                if (k == Keys.M) { cursor = 2; k = Keys.Enter; }
                if (k != Keys.Enter) break;
                switch (cursor)
                {
                    case 0:
                        if (!store.Exists) { notice = "旅の記録がありません。"; break; }
                        try
                        {
                            g = store.Load(); active = true;
                            if (g.AwaitingHeir) SelectHeir();
                            else if (!P.Alive) page = Page.Dead;
                            else { page = Page.Play; g.Log("記録から旅を再開した。"); }
                        }
                        catch (Exception ex) { notice = "読込失敗  " + ex.Message; active = false; }
                        break;
                    case 1: Registration(false); break;
                    case 2: VisitMuseum(); break;
                    case 3: Help(); break;
                    case 4: page = Page.Options; break;
                    case 5: Exit = true; break;
                }
                break;
            case Page.Create: CreateKey(k, shift); break;
            case Page.Museum: MuseumKey(k); break;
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
            case Page.Floors: FloorKey(k, shift); break;
            case Page.List: MenuKey(k, shift); break;
            case Page.Atlas: AtlasKey(k, shift); break;
            case Page.Aim: AimKey(k, shift); break;
            case Page.Inspect: LookKey(k, shift); break;
            case Page.Actions: ActionKey(k, shift); break;
            case Page.Log: ScrollLog(k); break;
            case Page.Dead:
                if (k == Keys.Enter) NextGeneration();
                if (k == Keys.Escape) ToTitle();
                break;
            case Page.End:
                if (k == Keys.Enter) page = Page.Play;
                if (k == Keys.Escape) ToTitle();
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
        try { store.Save(g); notice = "旅の記録を保存しました。"; saved = true; }
        catch (Exception e) { notice = "保存失敗  " + e.Message; saved = false; }
        if (Settings.SaveSound) Signal?.Invoke(!saved);
        return saved;
    }
    internal static Game Generate(int seed)
    {
        var game = new Game { Seed = seed };
        WorldGen.Generate(game);
        Society.Generate(game);
        Sim.Spawn(game);
        Society.SeedRumors(game);
        game.History = game.History.OrderBy(e => e.Year).ToList();
        return game;
    }
    CreatureDefinitions.People SelectedRace => CreatureDefinitions.Playable[choices[2]];
    static readonly string[] Fields = ["名前", "年齢", "種族", "瞳の色", "肌の色", "髪の色", "特徴", "経緯", "世界の種", "性別"];
    readonly string[][] options = [
        ["セリア"],["22"],CreatureDefinitions.Playable.Select(r => r.Type.Name).ToArray(),
        ["翡翠","琥珀","空色","鳶色","菫色","紅玉"],
        ["小麦色","象牙色","褐色","赤銅色","灰青色","薄桃色"],
        ["黒髪","金髪","白銀","栗色","青藍","赤毛"],
        ["なし","頬の傷","銀の耳飾り","そばかす","眼帯","角","長い髭","星の刺青"],
        ["故郷で病に伏す家族のため、不老不死の血を探している。"],
        ["1"], ["女性", "男性"]
    ];
    readonly int[] choices = new int[10];
    string Value(int n) => n == 9 && SelectedRace.Type.FixedSex is { } sex
        ? Family.SexName(sex) + "（種族固定）" : options[n][choices[n]];
    int Last => Fields.Length;
    public (int X, int Y, int Width, int Max, string Value, bool Numeric) InputBox =>
        page == Page.Actions ? (27, 21, 80, 40, actionQuery, false) :
        signEditor != null ? (26, 23, 82, 40, signEditor.Inscription, false) :
        (29, 6 + cursor * 3, 49, cursor switch { 0 => 16, 1 => 48, 7 => 120, _ => 10 }, Value(cursor), cursor is 1 or 8);
    public void CommitText(string input)
    {
        if (page == Page.Actions) { SubmitQuery(input); return; }
        if (signEditor != null) { CommitInscription(input); return; }
        string s = new(input.Where(c => !char.IsControl(c) && !char.IsSurrogate(c)).ToArray());
        s = s.Trim();
        if (s.Length == 0) { notice = "文字を入力してください。"; return; }
        if (cursor is 1 or 8)
        {
            s = s.Normalize(System.Text.NormalizationForm.FormKC);
            if (!s.All(char.IsAsciiDigit) || cursor == 8 && (!int.TryParse(s, out _) || int.Parse(s) < 1))
            { notice = cursor == 8 ? "世界の種は 1 ～ 2147483647 の整数です。" : "年齢は数字で入力してください。"; return; }
        }
        options[cursor][0] = s;
    }
    void Registration(bool heir)
    {
        page = Page.Create; cursor = 0; succession = heir;
        options[8][0] = (heir ? g.Seed : Random.Shared.Next(1, int.MaxValue)).ToString();
        if (heir) { options[0][0] = "ノア"; options[7][0] = $"{P.Name}の遺志を継ぎ、旅に出た。"; }
    }
    void CreateKey(Keys k, bool shift)
    {
        if (k == Keys.Escape) { ToTitle(); return; }
        if (k == Keys.R)
        {
            for (int i = 2; i <= 6; i++) choices[i] = Random.Shared.Next(options[i].Length);
            choices[9] = Random.Shared.Next(2);
            return;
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
                    Confirm("新しい世界を始める", "現在の旅の記録を新しい世界で置き換えます。", Start, () => { page = Page.Create; cursor = Last; });
                else Start();
            }
            return;
        }
        if (cursor == 9 && SelectedRace.Type.FixedSex != null) return;
        if (options[cursor].Length == 1) { if (k == Keys.Enter) Editing = true; }
        else if (dx != 0 || k == Keys.Enter) choices[cursor] = Cycle(choices[cursor] + (dx == 0 ? 1 : dx), options[cursor].Length);
    }
    void Start()
    {
        if (!succession) g = Generate(int.Parse(Value(8)));
        Site home = g.Sites.FirstOrDefault(s => s.IsTown && !g.Actors.Any(a => a.Alive && a.Hostile && a.Distance(s.X, s.Y, 0) <= 8))
            ?? g.Sites.First(s => s.IsTown);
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
        Family.Player(g, p, choices[9] == 0 ? Sex.Female : Sex.Male);
        Speeds.Assign(g, p);
        g.PendingTime = 0;
        g.Player = p;
        Society.StartingKit(g);
        p.Gold += SelectedRace.GoldBonus;
        home.Discovered = true; g.AwaitingHeir = false; active = true;
        g.ChartSurroundings();
        CreatureLore.ObserveVisible(g);
        g.History.Add(new(g.Year, $"{home.Name}で第{g.Generation}代の旅人、{p.Name}の旅が始まった。"));
        g.Log($"ようこそ、{home.Name}へ。 [T] で近くの人に話し、竜の噂を集めよう。");
        g.Log("迷ったら [Enter] で今できることを見てみよう。");
        page = Page.Play; SaveAtExit();
    }
    string Appearance => $"{Value(3)}の瞳、{Value(4)}の肌、{Value(5)}。" + (choices[6] > 0 ? Value(6) : "");
    void NextGeneration()
    {
        Family.OnDeath(g, P);
        g.History.Add(new(g.Year, $"旅人{P.Name}が{Location}で力尽きた。"));
        foreach (var a in g.Actors.Where(a => a.Companion)) { a.Companion = false; a.HomeX = a.X; a.HomeY = a.Y; a.HomeZ = a.Z; }
        Detention.Succession(g);
        Justice.Succession(g);
        g.Generation++; g.AwaitingHeir = true; g.MarkX = -1;
        for (int n = 0; n < 2; n++) WorldGen.AdvanceYear(g);
        Markets.Day(g);
        Guilds.Advance(g);
        g.Turn += 2L * 120 * 24 * 12;
        Farming.CatchUp(g);
        Errands.Refresh(g);
        Discipline.Tick(g);
        foreach (var a in g.Actors.Where(a => a.Alive))
        {
            // A guard remembers the fallen adventurer's crime, not a stranger's.
            if (a.BandId != 0 || a.Role is Role.Monster or Role.Boss or Role.Demon or Role.Giant) continue;
            a.Hostile = false; a.Alert = 0;
            a.Affinity = a.Role is Role.Animal or Role.Beast ? 0 : Personality.FirstContact(a, g.Roll(-5, 16));
        }
        g.Messages.Clear(); g.Log($"二年が過ぎた。今は{g.Year}年、かつての旅人の足跡は歴史に残っている。");
        SaveAtExit(); SelectHeir();
    }
}
