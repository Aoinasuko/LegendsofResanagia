using System.Drawing.Imaging;
using System.Xml.Linq;

namespace Resanagia;

internal static class ModManagerChecks
{
    internal static void Run(string? previewFolder = null)
    {
        string temp = Directory.CreateTempSubdirectory("lor-manager-").FullName;
        try
        {
            Directory.CreateDirectory(Path.Combine(temp, "Core", "XML"));
            string Manifest(string folder, string xml)
            {
                var dir = Directory.CreateDirectory(Path.Combine(temp, "Mods", folder));
                File.WriteAllText(Path.Combine(dir.FullName, "Mod.xml"), xml);
                return dir.FullName;
            }
            void Reject(string id)
            {
                try { ContentPacks.Discover(temp); }
                catch (InvalidDataException error) when (error.Message.Contains(id)) { return; }
                throw new InvalidOperationException("不正な MOD 構成を受理 " + id);
            }
            Manifest("Reeds", """<Mod id="Reeds" name="葦原の釣り場" order="1"><Requires id="Harbor" minVersion="1.2" /><Conflicts id="Ice"/></Mod>""");
            Reject("Harbor");
            Manifest("Harbor", """<Mod id="Harbor" version="1.1"/>""");
            Reject("Harbor");
            Manifest("Harbor", """<Mod id="Harbor" version="1.10"><Requires id="Reeds"/></Mod>""");
            Reject("Reeds");
            Manifest("Harbor", """<Mod id="Harbor" name="漁港と市場" version="1.10" order="50"><Requires id="Core"/></Mod>""");
            Manifest("Ice", """<Mod id="Ice" name="凍てついた海" order="100"/>""");
            Reject("Ice");
            Manifest("Ice", """<Mod id="Ice" name="凍てついた海" order="100" enabled="false"/>""");
            Manifest("SunCharm", $"""<Mod id="SunCharm" apiVersion="{ModApi.Version + 1}"/>""");
            Reject("SunCharm");
            string charm = Manifest("SunCharm", $"""<Mod id="SunCharm" name="日だまりのお守り" apiVersion="{ModApi.Version}" order="200"/>""");
            // No actual assembly is needed or loaded while editing the list.
            Directory.CreateDirectory(Path.Combine(charm, "Assemblies"));
            File.WriteAllBytes(Path.Combine(charm, "Assemblies", "SunCharm.dll"), []);
            Reject("SunCharm");
            string settings = Path.Combine(temp, "Mods", "ModList.xml");
            File.WriteAllText(settings, """<Mods><Mod id="Other" enabled="false"/><Mod id="Harbor" order="45"/></Mods>""");
            Adventure.CheckModManager(temp, settings, previewFolder);
        }
        finally { Directory.Delete(temp, true); }
    }
}

internal sealed partial class Adventure
{
    internal static void CheckModManager(string root, string settings, string? previewFolder)
    {
        int restarted = 0;
        Adventure New() => new(new Store(Path.Combine(root, "manager.lor"))) { RestartGame = () => restarted++ };
        var a = New();
        void Check(bool success, string reason)
        {
            if (!success) throw new InvalidOperationException("MOD 一覧 / " + reason);
        }
        void Press(params Keys[] keys) { foreach (var key in keys) a.Key(key); }
        string before = File.ReadAllText(settings);
        Press(Keys.D);
        Check(a.page == Page.Mods && TitleItems[3] == Loc.T("Mods.Title"), "タイトルから開く");
        a.OpenMods(root);
        Check(a.catalog?.Entries.Count == 4 && a.modPreview.Select(p => p.Id).SequenceEqual(["Core", "Harbor", "Reeds"]),
            "有効順と前提順、未許可 DLL を選択対象から外す");
        if (previewFolder != null)
        {
            var grid = new Grid();
            a.Draw(grid);
            using var display = new Display(10);
            display.Render(grid);
            display.Image.Save(Path.Combine(previewFolder, "Mods.png"), ImageFormat.Png);
        }
        Press(Keys.Down, Keys.Space, Keys.R);
        Check(a.modProblem.Contains("Harbor") && a.modPrompt == ModPrompt.None, "前提不足で保存を防ぐ");
        Press(Keys.Enter, Keys.Down, Keys.Space, Keys.R);
        Check(a.modProblem.Contains("Ice") && a.modPrompt == ModPrompt.None && before == File.ReadAllText(settings), "片側の競合宣言");
        Press(Keys.Space, Keys.End, Keys.Enter);
        Check(a.modPrompt == ModPrompt.Trust, "DLL の許可");
        Press(Keys.N);
        Check(!a.catalog!.Entries[^1].Enabled, "許可を拒否");
        Press(Keys.Enter, Keys.Y, Keys.R);
        Check(a.modPrompt == ModPrompt.Restart && restarted == 0, "保存前の確認");
        Press(Keys.N, Keys.Escape, Keys.Y);
        Check(!a.Exit && a.page == Page.Title && before == File.ReadAllText(settings), "未確定の変更を破棄");
        a.OpenMods(root);
        Press(Keys.End, Keys.Space, Keys.Y, Keys.R, Keys.Y);
        Check(a.Exit && restarted == 1 && File.ReadAllText(settings + ".bak") == before, "保存・再起動");
        var resolved = ContentPacks.Discover(root);
        Check(resolved.Select(p => p.Id).SequenceEqual(["Core", "Harbor", "Reeds", "SunCharm"]) &&
            resolved[^1].AllowCode, "再起動後の順序と許可");
        var xml = XElement.Load(settings);
        Check(xml.Elements().Any(r => (string?)r.Attribute("id") == "Other") &&
            xml.Elements().Any(r => (int?)r.Attribute("order") == 45), "他の MOD の設定を保持");
        a = New();
        a.OpenMods(root);
        Press(Keys.End, Keys.Space, Keys.R, Keys.Y);
        Check(restarted == 2 && !XElement.Load(settings).Elements().Any(r => r.Flag("code")) &&
            ContentPacks.Discover(root).Count == 3, "無効化すると DLL 許可も解除");
        a = New();
        a.OpenMods(root);
        var external = XElement.Load(settings);
        external.Add(new XElement("Mod", new XAttribute("id", "Later"), new XAttribute("enabled", false)));
        external.Save(settings);
        Press(Keys.Enter, Keys.R, Keys.Y);
        Check(!a.Exit && restarted == 2 && a.modFailure.Contains(Loc.T("Mods.Changed")) &&
            XNode.DeepEquals(external, XElement.Load(settings)), "外部の変更があれば保存を止める");
        Press(Keys.L, Keys.Y);
        a.RestartGame = () => throw new IOException("test");
        Press(Keys.Enter, Keys.R, Keys.Y);
        Check(!a.Exit && a.modFailure.Contains("test") && a.catalog?.Dirty == false &&
            ContentPacks.Discover(root).Count == 2, "再起動失敗後の保存済み構成と再試行");
        a.RestartGame = () => restarted++;
        Press(Keys.R, Keys.Y);
        Check(a.Exit && restarted == 3, "再起動を再試行");
    }
}
