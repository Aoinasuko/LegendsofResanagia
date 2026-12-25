namespace Resanagia;

internal sealed record ContentPack(string Id, string Directory, bool AllowCode)
{
    public bool IsCore => Id == "Core";
    public string Revision { get; init; } = "1";
    public bool HasDefinitions { get; } = Id == "Core" || System.IO.Directory.Exists(Path.Combine(Directory, "XML"));
    public bool MusicOnly { get; internal set; }
    public string LanguagePath(string name) => Path.Combine(Directory, "Language", name);
}

// The host, not a downloaded manifest, grants permission to run code.
internal static class ContentPacks
{
    public static IReadOnlyList<ContentPack> Ordered { get; private set; } = [];
    public static string Root { get; private set; } = AppContext.BaseDirectory;
    public static string CorePath(string root) => Path.Combine(root, "CoreData");
    public static string[] SaveOrder => Ordered.Where(p => !p.IsCore && (p.HasDefinitions && !p.MusicOnly || p.AllowCode))
        .Select(p => $"{p.Id}@{p.Revision}" + (p.AllowCode ? "+dll" : "")).ToArray();

    public static void Load(string? directory = null)
    {
        Root = Path.GetFullPath(directory ?? AppContext.BaseDirectory);
        Ordered = RecoveryError == null
            ? Discover(Root)
            : [new("Core", CorePath(Root), false)];
    }

    // A published copy carries its own mod list, even when published under src/bin.
    // dotnet run reads mods from the working tree to avoid stale copies in bin.
    public static string ModsPath(string root)
    {
        string local = Path.Combine(root, "Mods");
        if (File.Exists(Path.Combine(local, "ModList.xml"))) return local;
        var folder = new DirectoryInfo(root);
        for (int i = 0; i < 4 && folder != null; i++, folder = folder.Parent)
            if (folder.Name == "bin" && folder.Parent is { Parent: { } repo } source &&
                File.Exists(Path.Combine(source.FullName, "LegendsOfResanagia.csproj")))
                return Path.Combine(repo.FullName, "Mods");
        return local;
    }

    internal static string? RecoveryError { get; set; }
    internal static List<ContentPack> Discover(string root) => new ModCatalog(root).Resolve();
}
