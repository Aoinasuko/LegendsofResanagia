using System.Xml.Linq;

namespace Resanagia;

internal sealed record ContentPack(string Id, string Directory, bool AllowCode)
{
    public bool IsCore => Id == "Core";
    public string Revision { get; init; } = "1";
    public bool HasDefinitions { get; } = System.IO.Directory.Exists(Path.Combine(Directory, "XML"));
    public string LanguagePath(string name) => Path.Combine(Directory, "Language", name);
}

// The host, not a downloaded manifest, grants permission to run code.
internal static class ContentPacks
{
    public static IReadOnlyList<ContentPack> Ordered { get; private set; } = [];
    public static string Root { get; private set; } = AppContext.BaseDirectory;
    public static string[] SaveOrder => Ordered.Where(p => !p.IsCore && (p.HasDefinitions || p.AllowCode))
        .Select(p => $"{p.Id}@{p.Revision}" + (p.AllowCode ? "+dll" : "")).ToArray();

    public static void Load(string? directory = null)
    {
        Root = Path.GetFullPath(directory ?? BasePath());
        Ordered = RecoveryError == null
            ? Discover(Root)
            : [new("Core", Path.Combine(Root, "Core"), false)];
    }

    // dotnet run reads the working tree so deleting a mod cannot leave a stale copy in bin.
    static string BasePath()
    {
        var folder = new DirectoryInfo(AppContext.BaseDirectory);
        for (int i = 0; i < 4 && folder != null; i++, folder = folder.Parent)
            if (folder.Name == "bin" && folder.Parent is { } source &&
                File.Exists(Path.Combine(source.FullName, "LegendsOfResanagia.csproj")))
                return source.FullName;
        return AppContext.BaseDirectory;
    }

    internal static string? RecoveryError { get; set; }
    internal static List<ContentPack> Discover(string root) => new ModCatalog(root).Resolve();
}
