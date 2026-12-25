using System.Diagnostics;
using System.Runtime.InteropServices;

namespace Resanagia;

internal sealed class MidiPlayer : IDisposable
{
    // A superseded request can finish loading or fading without publishing
    // its error or completion flag to the new track.
    sealed class Request(string? path, int volume, int fadeMs)
    {
        internal readonly string? Path = path;
        internal readonly int FadeMs = Math.Clamp(fadeMs, 0, 10000);
        internal volatile int Volume = Math.Clamp(volume, 0, 100);
        internal volatile bool Done;
        internal volatile string? Error;
    }

    readonly AutoResetEvent changed = new(false);
    Thread? worker;
    volatile Request? latest;
    volatile bool disposed;

    public bool Finished => latest?.Done ?? true;
    public string? Error => latest?.Error;
    internal static TimeSpan Duration(string path) => new MidiSequence(path).Duration;

    public void Play(string? path, int volume, int fadeMs)
    {
        lock (changed)
        {
            if (disposed) return;
            latest = new(path, volume, fadeMs);
            if (worker == null)
            {
                worker = new Thread(Run) { IsBackground = true, Name = "Resanagia MIDI" };
                worker.Start();
            }
            changed.Set();
        }
    }

    public void SetVolume(int volume)
    {
        lock (changed)
        {
            if (disposed || latest == null) return;
            latest.Volume = Math.Clamp(volume, 0, 100);
            changed.Set();
        }
    }

    public void Dispose()
    {
        lock (changed)
        {
            if (disposed) return;
            disposed = true;
            if (worker == null) { changed.Dispose(); return; }
            changed.Set();
        }
        // Never wait indefinitely for a faulty device driver on window close.
        worker.Join(250);
    }

    void Run()
    {
        try
        {
            while (!disposed)
            {
                var request = latest;
                if (request == null || request.Done) { changed.WaitOne(); continue; }
                try
                {
                    if (request.Path == null) continue;
                    var sequence = new MidiSequence(request.Path);
                    if (!disposed && latest == request) Stream(request, sequence);
                }
                catch (Exception error)
                {
                    // Missing drivers and corrupt mod files should only end this song.
                    request.Error = error.Message;
                }
                finally { request.Done = true; }
            }
        }
        finally
        {
            lock (changed) changed.Dispose();
        }
    }

    void Stream(Request request, MidiSequence sequence)
    {
        using var output = new MidiOutput();
        double end = sequence.Duration.TotalMilliseconds;
        double fadeIn = Math.Min(request.FadeMs, end / 2), fadeOut = fadeIn;
        double peak = 1;
        int index = 0;
        bool switching = false;
        var clock = Stopwatch.StartNew();
        while (!disposed)
        {
            double now = clock.Elapsed.TotalMilliseconds;
            if (now >= end) return;
            double level = peak;
            if (!switching && now < fadeIn) level = now / fadeIn;
            if (now > end - fadeOut) level = peak * (end - now) / fadeOut;

            if (!switching && latest is { } next && next != request)
            {
                if (next.FadeMs == 0 || level == 0) return;
                // Even an interrupted fade-in must start fading out at its current level.
                switching = true;
                peak = level;
                fadeOut = Math.Min(next.FadeMs, end - now);
                end = now + fadeOut;
            }
            output.Gain(level * request.Volume / 100);
            while (index < sequence.Messages.Count && sequence.Messages[index].Milliseconds <= now)
            {
                if (disposed) return;
                output.Send(sequence.Messages[index++].Data);
            }

            // Schedule against absolute timestamps to avoid accumulating timer drift.
            double due = index < sequence.Messages.Count ? sequence.Messages[index].Milliseconds : end;
            if ((!switching && now < fadeIn) || now >= end - fadeOut) due = Math.Min(due, now + 12);
            else due = Math.Min(due, end - fadeOut);
            int delay = (int)Math.Ceiling(due - clock.Elapsed.TotalMilliseconds);
            if (delay > 0) changed.WaitOne(delay);
        }
    }

    // Scale each channel's expression (CC11), preserving the track's own
    // dynamics. Do not use mixer or system-wide MIDI volume controls.
    sealed class MidiOutput : IDisposable
    {
        readonly nint handle;
        readonly int[] expression = new int[16];
        readonly int[] sent = new int[16];
        double gain;

        public MidiOutput()
        {
            Array.Fill(expression, 127);
            Array.Fill(sent, -1);
            Check(midiOutOpen(out handle, uint.MaxValue, 0, 0, 0));
        }

        public void Gain(double level)
        {
            if (gain == level) return;
            gain = level;
            for (int channel = 0; channel < sent.Length; channel++)
                if (sent[channel] >= 0) Apply(channel);
        }

        void Apply(int channel)
        {
            int value = (int)Math.Round(gain * expression[channel]);
            if (sent[channel] == value) return;
            Check(midiOutShortMsg(handle, 0xb0 | channel | 11 << 8 | value << 16));
            sent[channel] = value;
        }

        public void Send(int data)
        {
            int channel = data & 15;
            if ((data & 0xf0) == 0xb0)
            {
                int control = data >> 8 & 127;
                if (control == 11)
                {
                    expression[channel] = data >> 16;
                    Apply(channel);
                    return;
                }
                if (control == 43) return; // low byte of the unscaled expression
                if (control == 121)
                {
                    Check(midiOutShortMsg(handle, data));
                    expression[channel] = 127;
                    sent[channel] = -1;
                    Apply(channel);
                    return;
                }
            }
            if (sent[channel] < 0) Apply(channel);
            Check(midiOutShortMsg(handle, data));
        }

        public void Dispose()
        {
            midiOutReset(handle);
            midiOutClose(handle);
        }

        static void Check(uint result)
        {
            if (result != 0) throw new IOException($"WinMM MIDI error {result}.");
        }

        [DllImport("winmm.dll")] static extern uint midiOutOpen(out nint handle, uint id, nuint callback, nuint instance, uint flags);
        [DllImport("winmm.dll")] static extern uint midiOutShortMsg(nint handle, int message);
        [DllImport("winmm.dll")] static extern uint midiOutReset(nint handle);
        [DllImport("winmm.dll")] static extern uint midiOutClose(nint handle);
    }
}
