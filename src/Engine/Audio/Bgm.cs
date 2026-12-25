using System.Xml.Linq;

namespace Resanagia;

public enum BgmScene { Title, Creation, World, GameOver }

public readonly record struct BgmContext(BgmScene Scene, Game? World, bool InCombat)
{
    public int Hour => World?.Minute / 60 ?? 0;
    public int Z => World?.Player.Z ?? 0;
}

// As with item and combat behaviors, one DLL instance belongs to each XML row.
// Called on the UI thread. A condition should only observe the world.
public abstract class Bgm_Behavior : DefinitionBehavior
{
    public abstract bool CanPlay(BgmContext context);
}

internal static class Bgm
{
    internal sealed record Playlist(string Id, BgmScene[] Scenes, int From, int To, bool? Combat,
        int MinZ, int MaxZ, int Priority, Bgm_Behavior? Condition, string[] Paths)
    {
        bool disabled;

        internal bool Matches(BgmContext context)
        {
            if (disabled || !Scenes.Contains(context.Scene) || Combat != null && Combat != context.InCombat ||
                context.Z < MinZ || context.Z > MaxZ) return false;
            int hour = context.Hour;
            if (From < To ? hour < From || hour >= To : hour < From && hour >= To) return false;
            if (Condition == null) return true;
            try { return Condition.CanPlay(context); }
            catch (Exception ex)
            {
                disabled = true;
                if (context.World != null) ModHooks.Failed(context.World, Condition, ex);
                return false;
            }
        }
    }

    internal static int FadeMs { get; private set; }
    internal static Playlist[] Lists { get; private set; } = [];

    internal static void Load()
    {
        var root = XmlData.Root("Bgm.xml", "Bgm");
        root.Only("fadeMs");
        FadeMs = root.IntOr("fadeMs", 350, 0, 5000);
        HashSet<string> ids = [];
        List<Playlist> lists = [];
        foreach (var row in root.Elements())
        {
            row.Only("id", "scenes", "startHour", "endHour", "combat", "minZ", "maxZ", "priority", "class");
            string id = row.Required("id");
            if (row.Name != "Playlist" || !ids.Add(id)) throw row.Error("Playlist の種類または ID が不正です。");
            var scenes = row.Required("scenes").Split(',', StringSplitOptions.TrimEntries)
                .Select(s => Enum.TryParse<BgmScene>(s, out var scene) && Enum.IsDefined(scene) && scene.ToString() == s
                    ? scene : throw row.Error($"不明な BGM 場面 {s}")).ToArray();
            int from = row.IntOr("startHour", 0, 0, 23), to = row.IntOr("endHour", 24, 0, 24);
            if (from == to) throw row.Error("開始時刻と終了時刻をずらしてください。");
            int min = row.IntOr("minZ", Game.MinZ, Game.MinZ, Game.MaxZ);
            int max = row.IntOr("maxZ", Game.MaxZ, min, Game.MaxZ);
            HashSet<string> tracks = [];
            List<string> paths = [];
            foreach (var track in row.Elements())
            {
                track.Only("id", "file");
                if (track.Name != "Track" || track.HasElements || !tracks.Add(track.Required("id")))
                    throw track.Error("Track の種類または ID が不正です。");
                paths.Add(SoundPath(track));
            }
            lists.Add(new(id, scenes, from, to, row.Attribute("combat") == null ? null : row.Flag("combat"),
                min, max, row.IntOr("priority", 0, -10000, 10000), ModHooks.Bind<Bgm_Behavior>(row), paths.ToArray()));
        }
        Lists = lists.OrderByDescending(l => l.Priority).ToArray();
    }

    // Look up the pack which supplied the file attribute, not the playlist.
    // Adding a track to a core list must never redirect its siblings to the mod.
    internal static string SoundPath(XElement track)
    {
        string file = track.Required("file").Replace('\\', '/');
        if (file.Split('/').Any(part => part is "" or "." or ".." || part != part.Trim() ||
            part.EndsWith('.') || part.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0) ||
            Path.GetExtension(file).ToLowerInvariant() is not (".mid" or ".midi"))
            throw track.Error("Sound 以下の MIDI ファイルを相対パスで指定してください。", "file");
        string owner = track.Attribute("file")!.Annotation<XmlDefinitions.Origin>()?.Pack ?? "Core";
        var pack = ContentPacks.Ordered.Single(p => p.Id == owner);
        return Path.GetFullPath(Path.Combine(pack.Directory, "Sound", file));
    }

    internal static string[] Select(BgmContext context, HashSet<string> unavailable)
    {
        int? priority = null;
        HashSet<string> result = new(StringComparer.OrdinalIgnoreCase);
        foreach (var list in Lists)
        {
            if (priority.HasValue && list.Priority < priority) break;
            if (!list.Matches(context)) continue;
            foreach (string path in list.Paths)
            {
                if (unavailable.Contains(path)) continue;
                priority = list.Priority;
                result.Add(path);
            }
        }
        return result.ToArray();
    }
}

