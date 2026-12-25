namespace Resanagia;

// The game thread chooses the playlist. Only the MIDI worker touches the device.
// Music uses its own random draws, independent of world generation and combat.
internal sealed class Soundtrack : IDisposable
{
    readonly MidiPlayer player = new();
    readonly HashSet<string> unavailable = new(StringComparer.OrdinalIgnoreCase);
    readonly List<string> remaining = [];
    string[] pool = [];
    BgmContext context;
    int volume;
    internal string? Current { get; private set; }
    internal bool NeedsNext => Current != null && player.Finished;
    internal bool NoAudio => volume > 0 && Current == null;

    internal Soundtrack()
    {
        foreach (var path in Bgm.Lists.SelectMany(x => x.Paths))
            if (!File.Exists(path)) unavailable.Add(path);
    }

    public void Update(BgmContext next, int level)
    {
        context = next;
        if (level != volume)
        {
            volume = level;
            if (volume > 0) player.SetVolume(level);
        }
        Refresh();
    }

    public void Next()
    {
        if (NeedsNext) Refresh();
    }

    void Refresh()
    {
        bool ended = NeedsNext;
        if (ended && player.Error != null) unavailable.Add(Current!);
        string[] choices = volume > 0 ? Bgm.Select(context, unavailable) : [];
        if (!pool.SequenceEqual(choices))
        {
            pool = choices;
            remaining.Clear();
        }
        if (!ended && (Current == null ? pool.Length == 0 : pool.Contains(Current))) return;
        if (pool.Length == 0) Current = null;
        else
        {
            if (remaining.Count == 0)
            {
                remaining.AddRange(pool);
                Random.Shared.Shuffle(System.Runtime.InteropServices.CollectionsMarshal.AsSpan(remaining));
                if (remaining.Count > 1 && remaining[^1] == Current)
                    (remaining[0], remaining[^1]) = (remaining[^1], remaining[0]);
            }
            Current = remaining[^1];
            remaining.RemoveAt(remaining.Count - 1);
        }
        player.Play(Current, volume, Bgm.FadeMs);
    }

    public void Dispose() => player.Dispose();
}

