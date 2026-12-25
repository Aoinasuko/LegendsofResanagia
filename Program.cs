using System.IO.Compression;
using System.Text.Json;

namespace Resanagia;

internal static class Program
{
    [STAThread]
    static int Main(string[] args)
    {
        Application.SetHighDpiMode(HighDpiMode.PerMonitorV2);
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        if (args.Contains("--check") || args.Contains("--preview") || args.Contains("--validate-data"))
            return Verification.Run(args);
        try { XmlData.Load(); }
        catch (Exception ex)
        {
            MessageBox.Show("ゲームの定義を読み込めません。\n" + ex.GetBaseException().Message +
                "\n\n" + XmlData.DirectoryPath, "Legends of Resanagia", MessageBoxButtons.OK, MessageBoxIcon.Error);
            return 1;
        }
        Application.Run(new GameWindow());
        return 0;
    }
}

internal sealed class Store
{
    // In development, bump both the file name and signature instead of migrating older saves.
    public const string Version = "19";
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
        if (!format.SequenceEqual(Signature)) throw new InvalidDataException("旧版の記録です。新しい世界を作成してください。");
        var g = JsonSerializer.Deserialize<Game>(stream, Options) ?? throw new InvalidDataException();
        if (g.Sites.Count == 0 || !g.Inside(g.Player.X, g.Player.Y, g.Player.Z))
            throw new InvalidDataException("現在地を復元できません。");
        ItemKnowledge.Restore(g);
        return g;
    }
}

internal sealed class GameWindow : Form
{
#if UITEST
    readonly Adventure session=new(new Store(Path.Combine(AppContext.BaseDirectory,"uitest.lor")));
#else
    readonly Adventure session = new(new Store());
#endif
    readonly Grid grid = new();
    readonly TextBox entry = new()
    {
        Visible = false,
        BorderStyle = BorderStyle.None,
        ShortcutsEnabled = true,
        BackColor = Color.FromArgb(24, 56, 69),
        ForeColor = Color.FromArgb(255, 249, 223)
    };
    readonly System.Windows.Forms.Timer timer = new() { Interval = 80 };
    Display? display;
    Point origin;
    Keys stopRepeat;
    bool full;
    FormWindowState previousState;
    Rectangle previous;
    public GameWindow()
    {
        Text = "Legends of Resanagia   /   リザナギアの伝説";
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
                if (k.KeyCode == Keys.Enter) session.CommitText(entry.Text);
                else session.CancelInscription();
                session.Editing = false; entry.Visible = false; Focus(); k.SuppressKeyPress = true; Redraw();
            }
        };
        timer.Tick += (_, _) => { if (session.Walking && ContainsFocus) { session.StepRoute(); Redraw(); } };
        // Use the current Windows sound scheme only when enabled in-game.
        session.Signal = warning =>
        {
            try { (warning ? System.Media.SystemSounds.Exclamation : System.Media.SystemSounds.Asterisk).Play(); }
            catch (InvalidOperationException) { /* A notification must never block saving. */ }
        };
        Shown += (_, _) => { ApplyWindowMode(); Redraw(); timer.Start(); };
        Deactivate += (_, _) => { if (session.Walking) { session.StopWalking("画面から離れた。"); Redraw(); } };
        Resize += (_, _) => { if (WindowState != FormWindowState.Minimized) Redraw(); };
        FormClosing += (_, e) =>
        {
            if (!session.SaveAtExit()) { session.Exit = false; e.Cancel = true; Redraw(); }
        };
    }
    protected override void Dispose(bool disposing)
    {
        if (disposing) { timer.Dispose(); display?.Dispose(); }
        base.Dispose(disposing);
    }
    void Redraw()
    {
        int size = Math.Max(6, Math.Min(ClientSize.Width / Grid.W, ClientSize.Height / (Grid.H * 2)));
        if (display?.Size != size) { display?.Dispose(); display = new Display(size); }
        origin = new((ClientSize.Width - size * Grid.W) / 2, (ClientSize.Height - size * Grid.H * 2) / 2);
        session.Draw(grid);
        display.Render(grid);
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
        if (entry.Visible || keys.HasFlag(Keys.Alt)) return base.ProcessCmdKey(ref msg, keys);
        var key = keys & Keys.KeyCode;
        if (key is Keys.ShiftKey or Keys.ControlKey or Keys.Menu || keys.HasFlag(Keys.Control)) return true;
        // Confirmations and run starts require a fresh press. Never pass a stop key on to play.
        bool repeat = (msg.LParam.ToInt64() & (1L << 30)) != 0;
        if (!repeat) stopRepeat = session.Walking || session.BlockRepeat(key, keys.HasFlag(Keys.Shift)) ? key : Keys.None;
        if (repeat && (key == stopRepeat || session.Walking || session.BlockRepeat(key, keys.HasFlag(Keys.Shift)))) return true;
        // Only the separate navigation cluster carries the extended-key bit.
        if ((msg.LParam.ToInt64() & (1 << 24)) == 0) key = Adventure.KeypadKey(key);
        session.Key(key, (keys & Keys.Shift) != 0);
        ApplyWindowMode();
        if (session.Exit) { Close(); return true; }
        Redraw(); return true;
    }
}

