using System.Buffers.Binary;

namespace Resanagia;

// Standard MIDI files. Only channel voice messages reach the user's synth.
// In particular, a mod's system-exclusive data must not reconfigure a device.
internal sealed class MidiSequence
{
    internal readonly record struct Message(double Milliseconds, int Data);
    readonly record struct Event(long Tick, int Data, int Tempo = 0);
    internal readonly List<Message> Messages = [];
    internal readonly TimeSpan Duration;

    internal MidiSequence(string path)
    {
        using var file = File.OpenRead(path);
        if (file.Length is < 14 or > 8 * 1024 * 1024) throw new InvalidDataException("Invalid MIDI file size.");
        byte[] bytes = new byte[file.Length];
        file.ReadExactly(bytes);
        var reader = new Reader(bytes);
        var header = reader.Chunk("MThd"u8);
        int format = header.Word(), tracks = header.Word(), division = header.Word();
        if (format > 1 || tracks is < 1 or > 256 || format == 0 && tracks != 1 || division == 0)
            throw new InvalidDataException("Invalid or unsupported MIDI header.");

        List<Event> events = [];
        long endTick = 0;
        for (int i = 0; i < tracks; i++)
        {
            var track = reader.Chunk("MTrk"u8);
            endTick = Math.Max(endTick, track.Track(events));
        }

        // Format 1 has one tempo map shared by all tracks. Stable ordering
        // preserves simultaneous program, controller and note changes.
        bool smpte = (division & 0x8000) != 0;
        double msPerTick = smpte ? FrameTime(division) : 500.0 / division;
        double elapsed = 0;
        long previous = 0;
        bool hasNotes = false;
        foreach (var e in events.OrderBy(e => e.Tick))
        {
            elapsed += (e.Tick - previous) * msPerTick;
            previous = e.Tick;
            if (e.Tempo > 0)
            {
                if (!smpte) msPerTick = e.Tempo / (1000.0 * division);
                continue;
            }
            if ((e.Data & 0xf0) == 0x90 && e.Data >> 16 != 0) hasNotes = true;
            Messages.Add(new(elapsed, e.Data));
        }
        elapsed += (endTick - previous) * msPerTick;
        if (!hasNotes || elapsed is <= 0 or > 86400000)
            throw new InvalidDataException("Empty or excessively long MIDI sequence.");
        Duration = TimeSpan.FromMilliseconds(elapsed);
    }

    static double FrameTime(int division)
    {
        int fps = 256 - (division >> 8), ticks = division & 0xff;
        if (ticks == 0 || fps is not (24 or 25 or 29 or 30)) throw new InvalidDataException("Invalid SMPTE division.");
        return 1000.0 / ((fps == 29 ? 30000.0 / 1001 : fps) * ticks);
    }

    ref struct Reader(ReadOnlySpan<byte> bytes)
    {
        ReadOnlySpan<byte> remaining = bytes;
        ReadOnlySpan<byte> Take(int count)
        {
            if ((uint)count > (uint)remaining.Length) throw new InvalidDataException("Invalid MIDI length.");
            var part = remaining[..count];
            remaining = remaining[count..];
            return part;
        }

        public Reader Chunk(ReadOnlySpan<byte> name)
        {
            if (!Take(4).SequenceEqual(name)) throw new InvalidDataException("Invalid MIDI chunk.");
            return new Reader(Take(BinaryPrimitives.ReadInt32BigEndian(Take(4))));
        }

        public int Word() => BinaryPrimitives.ReadUInt16BigEndian(Take(2));
        int Byte() => Take(1)[0];
        int Variable()
        {
            int value = 0;
            for (int i = 0; i < 4; i++)
            {
                int b = Byte();
                value = value << 7 | (b & 0x7f);
                if (b < 128) return value;
            }
            throw new InvalidDataException("Invalid MIDI variable length quantity.");
        }

        public long Track(List<Event> events)
        {
            long tick = 0;
            int status = 0;
            while (!remaining.IsEmpty)
            {
                if (events.Count >= 500000) throw new InvalidDataException("Too many MIDI events.");
                tick += Variable();
                int b = Byte();
                if (b >= 128) status = b;
                if (status == 0xff)
                {
                    status = 0;
                    int type = Byte();
                    var data = Take(Variable());
                    if (type == 0x2f)
                    {
                        if (!data.IsEmpty) throw new InvalidDataException("Invalid MIDI end of track.");
                        return tick;
                    }
                    if (type == 0x51)
                    {
                        if (data.Length != 3) throw new InvalidDataException("Invalid MIDI tempo.");
                        int tempo = data[0] << 16 | data[1] << 8 | data[2];
                        if (tempo == 0) throw new InvalidDataException("Invalid MIDI tempo.");
                        events.Add(new(tick, 0, tempo));
                    }
                    continue;
                }
                if (status is 0xf0 or 0xf7)
                {
                    status = 0;
                    Take(Variable());
                    continue;
                }
                if (status is < 0x80 or >= 0xf0) throw new InvalidDataException("Invalid MIDI status.");
                int first = b < 128 ? b : Byte();
                int second = (status & 0xf0) is 0xc0 or 0xd0 ? 0 : Byte();
                if ((first | second) >= 128) throw new InvalidDataException("Invalid MIDI channel data.");
                events.Add(new(tick, status | first << 8 | second << 16));
            }
            throw new InvalidDataException("Missing MIDI end of track.");
        }
    }
}
