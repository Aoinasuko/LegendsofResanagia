using System.IO.Compression;
using System.Text.Json;

namespace Resanagia;

internal static class Program
{
    internal const string Release = "v0.09";

    [STAThread]
    internal static int Main(string[] args) => Start(args, new Store());

    internal static int Start(string[] args, Store store)
    {
        Application.SetHighDpiMode(HighDpiMode.PerMonitorV2);
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        try
        {
            string language = Preferences.ReadLanguage(store.PreferencesPath);
            if (args.Contains("--manage-mods")) ContentPacks.RecoveryError = "";
            try { XmlData.Load(language); }
            catch (Exception error) when (ContentPacks.RecoveryError == null && Directory.Exists(ContentPacks.ModsPath(ContentPacks.Root)))
            {
                // A failed installation must not lock the user out of the manager.
                // This session can only repair the configuration and restart or quit.
                ContentPacks.RecoveryError = error.GetBaseException().Message;
                XmlData.Load(language);
            }
        }
        catch (Exception ex)
        {
            MessageBox.Show("ゲームの定義を読み込めません。\n" + ex.GetBaseException().Message +
                "\n\n" + XmlData.DirectoryPath, "Legends of Resanagia", MessageBoxButtons.OK, MessageBoxIcon.Error);
            return 1;
        }
        Application.Run(new GameWindow(store));
        return 0;
    }

    internal static void RestartGame()
    {
        string exe = Environment.ProcessPath ?? throw new InvalidOperationException(Loc.T("Mods.NoPath"));
        var start = new System.Diagnostics.ProcessStartInfo(exe) { UseShellExecute = false, CreateNoWindow = true };
        // Framework-dependent launches can use either an apphost or dotnet host.dll.
        if (Path.GetFileNameWithoutExtension(exe).Equals("dotnet", StringComparison.OrdinalIgnoreCase))
            start.ArgumentList.Add(Path.Combine(AppContext.BaseDirectory, typeof(Program).Assembly.GetName().Name + ".dll"));
        using var child = System.Diagnostics.Process.Start(start) ?? throw new InvalidOperationException(Loc.T("Mods.NoPath"));
    }
}

internal sealed class Store
{
    // In development, bump both the file name and signature instead of migrating older saves.
    public const string Version = "41";
    static readonly byte[] Signature = System.Text.Encoding.ASCII.GetBytes("LOR" + Version);
    public readonly string FilePath, PreferencesPath;
    static readonly JsonSerializerOptions Options = new() { IncludeFields = true, IgnoreReadOnlyProperties = true };
    public readonly Museum Museum;
    public Store(string? path = null)
    {
        string home = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "LegendsOfResanagia");
        FilePath = path ?? Path.Combine(home, $"world-{Version}.lor");
        PreferencesPath = path == null ? Path.Combine(home, "settings.json") : path + ".settings.json";
        Museum = new Museum(path == null ? Path.Combine(home, "museum.json") : path + ".museum.json");
    }
    public bool Exists => File.Exists(FilePath);
    public void Save(Game g)
    {
        ModHooks.Saving(g);
        g.ContentOrder = ContentPacks.SaveOrder;
        g.NumericDefinitions = Game.CurrentDefinitions();
        Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
        string temp = FilePath + ".tmp";
        using (var output = File.Create(temp))
        using (var stream = new BrotliStream(output, CompressionLevel.Fastest))
        {
            stream.Write(Signature);
            JsonSerializer.Serialize(stream, g, Options);
        }
        if (Exists) File.Replace(temp, FilePath, FilePath + ".bak");
        else File.Move(temp, FilePath);
    }
    public Game Load()
    {
        using var file = File.OpenRead(FilePath);
        using var stream = new BrotliStream(file, CompressionMode.Decompress);
        Span<byte> format = stackalloc byte[Signature.Length];
        stream.ReadExactly(format);
        if (!format.SequenceEqual(Signature)) throw new InvalidDataException(Loc.T("Save.WrongVersion"));
        var g = JsonSerializer.Deserialize<Game>(stream, Options) ?? throw new InvalidDataException();
        if (g.Sites.Count == 0 || !g.Inside(g.Player.X, g.Player.Y, g.Player.Z))
            throw new InvalidDataException(Loc.T("Save.InvalidPosition"));
        if (!g.NumericDefinitions.SequenceEqual(Game.CurrentDefinitions()))
            throw new InvalidDataException(Loc.T("Save.Definitions"));
        if (!g.ContentOrder.SequenceEqual(ContentPacks.SaveOrder))
            throw new InvalidDataException(Loc.T("Save.ContentOrder", string.Join(", ", g.ContentOrder), string.Join(", ", ContentPacks.SaveOrder)));
        Scenarios.Current(g);
        ItemKnowledge.Restore(g);
        ModHooks.Loaded(g);
        return g;
    }
}

internal sealed class GameWindow : Form
{
    readonly Adventure session;
    readonly Soundtrack soundtrack = new();
    readonly Grid grid = new(), animation = new();
    bool playingFrame;
    readonly TextBox entry = new()
    {
        Visible = false,
        BorderStyle = BorderStyle.None,
        ShortcutsEnabled = true,
        BackColor = Color.FromArgb(9, 15, 25),
        ForeColor = Color.FromArgb(255, 249, 223)
    };
    readonly System.Windows.Forms.Timer timer = new() { Interval = 80 };
    readonly System.Windows.Forms.Timer stepTimer = new();
    Keys heldDirection;
    Display? display;
    Point origin;
    Keys stopRepeat;
    bool full;
    FormWindowState previousState;
    Rectangle previous;
    public GameWindow(Store store)
    {
        session = new(store);
        session.RestartGame = Program.RestartGame;
        Text = $"{Loc.T("Window.Title")}   {Program.Release}";
        BackColor = Color.FromArgb(9, 15, 25);
        DoubleBuffered = true; AutoScaleMode = AutoScaleMode.None;
        StartPosition = FormStartPosition.CenterScreen;
        var area = Screen.PrimaryScreen!.WorkingArea;
        int s = Math.Clamp(Math.Min((area.Width - 30) / Grid.W, (area.Height - 58) / (Grid.H * 2)), 6, 12);
        MinimumSize = new Size(836, 576);
        ClientSize = new Size(s * Grid.W, s * Grid.H * 2);
        Controls.Add(entry);
        entry.KeyDown += (o, k) =>
        {
            if (k.KeyCode is Keys.Enter or Keys.Escape)
            {
                session.Editing = false;
                if (k.KeyCode == Keys.Enter) session.CommitText(entry.Text);
                else session.CancelText();
                entry.Visible = false; Focus(); k.SuppressKeyPress = true; Redraw();
            }
        };
        timer.Tick += (_, _) =>
        {
            soundtrack.Next();
            if (playingFrame) { DrawNextFrame(); return; }
            if (session.Walking && ContainsFocus) { session.StepRoute(); Redraw(); Update(); }
        };
        stepTimer.Tick += (_, _) =>
        {
            if (heldDirection == Keys.None || !ContainsFocus || playingFrame) StopHeld();
            else WalkHeld(first: false);
        };
        // Use the current Windows sound scheme only when enabled in-game.
        session.Signal = warning =>
        {
            try { (warning ? System.Media.SystemSounds.Exclamation : System.Media.SystemSounds.Asterisk).Play(); }
            catch (InvalidOperationException) { /* A notification must never block saving. */ }
        };
        Shown += (_, _) => { ApplyWindowMode(); Redraw(); timer.Start(); };
        Deactivate += (_, _) =>
        {
            StopHeld();
            if (session.Walking) { session.StopWalking(Loc.T("Window.FocusLost")); Redraw(); }
        };
        Resize += (_, _) => { if (WindowState != FormWindowState.Minimized) Redraw(); };
        FormClosing += (_, e) =>
        {
            if (!session.SaveAtExit()) { session.Exit = false; e.Cancel = true; Redraw(); }
        };
    }
    protected override void Dispose(bool disposing)
    {
        if (disposing) { stepTimer.Dispose(); timer.Dispose(); soundtrack.Dispose(); display?.Dispose(); }
        base.Dispose(disposing);
    }

    void StopHeld()
    {
        stepTimer.Stop();
        heldDirection = Keys.None;
    }

    void WalkHeld(bool first)
    {
        bool moved = session.StepHeld(heldDirection, first);
        Redraw();
        // Invalidate alone lets Windows coalesce several moves into one paint.
        Update();
        if (!moved || playingFrame) { StopHeld(); return; }
        stepTimer.Interval = first ? 200 : 60;
        stepTimer.Start();
    }

    protected override void OnKeyUp(KeyEventArgs e)
    {
        if (Adventure.KeypadKey(e.KeyCode) == heldDirection) StopHeld();
        base.OnKeyUp(e);
    }
    void DrawNextFrame()
    {
        grid.Cells.CopyTo(animation.Cells, 0);
        animation.HighContrast = grid.HighContrast;
        playingFrame = session.NextFrame(animation);
        if (!playingFrame) session.Draw(grid);
        timer.Interval = playingFrame ? CombatVisuals.StepMs : 80;
        display!.Render(playingFrame ? animation : grid);
        Invalidate();
    }
    void Redraw()
    {
        soundtrack.Update(session.MusicContext(), session.Settings.Music ? session.Settings.MusicVolume : 0);
        session.NoMusic = soundtrack.NoAudio;
        int size = Math.Max(6, Math.Min(ClientSize.Width / Grid.W, ClientSize.Height / (Grid.H * 2)));
        if (display?.Size != size) { display?.Dispose(); display = new Display(size); }
        origin = new((ClientSize.Width - size * Grid.W) / 2, (ClientSize.Height - size * Grid.H * 2) / 2);
        session.Draw(grid);
        session.BeginVisuals();
        if (session.Animating || playingFrame) DrawNextFrame();
        else display.Render(grid);
        if (session.Editing)
        {
            var box = session.InputBox;
            if (entry.Font.Unit != GraphicsUnit.Pixel || Math.Abs(entry.Font.Size - size * 1.75f) > .01)
            {
                var old = entry.Font;
                entry.Font = new Font("BIZ UDゴシック", size * 1.75f, GraphicsUnit.Pixel);
                if (old.Unit == GraphicsUnit.Pixel) old.Dispose();
            }
            entry.Bounds = new Rectangle(origin.X + size * box.X, origin.Y + size * box.Y * 2, box.Width * size, size * 2);
            if (!entry.Visible)
            {
                entry.MaxLength = box.Max; entry.Text = box.Value;
                entry.ImeMode = box.Numeric ? ImeMode.Disable : ImeMode.NoControl;
                entry.Visible = true; entry.Focus(); entry.SelectAll();
            }
        }
        Invalidate();
    }
    protected override void OnPaint(PaintEventArgs e)
    {
        if (display != null) e.Graphics.DrawImageUnscaled(display.Image, origin);
    }
    void ApplyWindowMode()
    {
        if (full == session.Settings.Fullscreen) return;
        full = session.Settings.Fullscreen;
        if (full)
        {
            previousState = WindowState;
            previous = WindowState == FormWindowState.Normal ? Bounds : RestoreBounds;
            var area = Screen.FromControl(this).Bounds;
            WindowState = FormWindowState.Normal;
            FormBorderStyle = FormBorderStyle.None;
            Bounds = area;
        }
        else
        {
            FormBorderStyle = FormBorderStyle.Sizable;
            Bounds = previous;
            WindowState = previousState;
        }
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys keys)
    {
        bool repeat = (msg.LParam.ToInt64() & (1L << 30)) != 0;
        if (!repeat) StopHeld();
        bool signature = session.IsSignature(keys);
        if (entry.Visible || keys.HasFlag(Keys.Alt) && !signature) return base.ProcessCmdKey(ref msg, keys);
        var key = keys & Keys.KeyCode;
        if (key is Keys.ShiftKey or Keys.ControlKey or Keys.Menu || keys.HasFlag(Keys.Control) && !signature) return true;
        // Confirmations and run starts require a fresh press. Never pass a stop key on to play.
        if (playingFrame)
        {
            if (repeat) return true;
            session.SkipFrames();
        }
        if (!repeat) stopRepeat = session.Walking || session.BlockRepeat(key, keys.HasFlag(Keys.Shift)) ? key : Keys.None;
        if (repeat && (key == stopRepeat || session.Walking || session.BlockRepeat(key, keys.HasFlag(Keys.Shift)))) return true;
        // Only the separate navigation cluster carries the extended-key bit.
        if ((msg.LParam.ToInt64() & (1 << 24)) == 0) key = Adventure.KeypadKey(key);
        if (!keys.HasFlag(Keys.Shift) && session.CanHoldDirection(key))
        {
            // Discard OS repeats, including any queued while the world was busy.
            if (!repeat) { heldDirection = key; WalkHeld(first: true); }
            return true;
        }
        session.Key(signature ? keys : key, (keys & Keys.Shift) != 0);
        ApplyWindowMode();
        if (session.Exit) { Close(); return true; }
        Redraw(); return true;
    }
}

