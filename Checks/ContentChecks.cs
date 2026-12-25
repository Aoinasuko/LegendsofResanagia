using System.Drawing.Imaging;
using System.Xml.Linq;

namespace Resanagia;

internal static class ContentChecks
{
    internal static void Check(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException("Content / " + message);
    }

    public static void Run()
    {
        Check(ItemNames.FirstCount >= 200 && ItemNames.SecondCount >= 200, "語彙数");
        Check(ItemNames.Compose("f001", "s001", 0) == "あえぐ妖精" &&
              ItemNames.Compose("f162", "s162", 0) == "ザ・サン" &&
              ItemNames.Compose("f041", "s081", 0) == "素晴らしき明日" &&
              ItemNames.Compose("f121", "s003", 0) == "今日はきっと略奪者" &&
              ItemNames.Compose("f081", "s002", 0) == "忘却の狩人", "語形");
        var sword = ItemDefinitions.All["sword"].FullName(MaterialDefinitions.All["mithril"], 2);
        Check(Loc.T("Items.Unique", sword, ItemNames.Compose("f161", "s161", 0)) == "★ミスリルソード『ブシフレイム』", "唯一品");
        var g = new Game { Seed = 77 };
        var names = Enumerable.Range(1, 300).Select(n => ItemNames.Title(g, new Item { Id = n })).ToArray();
        Check(names.Distinct().Count() >= 270 && names[0] == ItemNames.Title(g, new Item { Id = 1 }) && g.State == 1, "命名の再現");
        var original = XElement.Parse("""<Items><Tool id="s" name="甲" price="1"/><Food id="f" /></Items>""");
        XmlDefinitions.Apply(original, XElement.Parse("""<Items><Tool id="s" op="merge" price="7"/><Food op="remove" id="f"/><Tool id="a"/></Items>"""));
        Check(original.Elements().Count() == 2 && original.Element("Food") == null &&
            original.Element("Tool")!.Required("name") == "甲" && original.Element("Tool")!.Required("price") == "7", "追加・変更・削除");
        XmlDefinitions.Apply(original, XElement.Parse("""<Items><Tool op="replace" match="id=s" id="z"/></Items>"""));
        Check(original.Elements().First().Required("id") == "z", "置換と並び順");
        try
        {
            XmlDefinitions.Apply(original, XElement.Parse("""<Items><Tool id="missing" op="remove"/></Items>"""));
            throw new InvalidOperationException("不明な対象を受理");
        }
        catch (InvalidDataException) { }

        var temp = Directory.CreateTempSubdirectory("lor-packs-").FullName;
        try
        {
            Directory.CreateDirectory(Path.Combine(temp, "Core", "XML"));
            string Pack(string dir) => Directory.CreateDirectory(Path.Combine(temp, "Mods", dir)).FullName;
            File.WriteAllText(Path.Combine(Pack("a"), "Mod.xml"), """<Mod id="Later" order="5"><Requires id="First" /></Mod>""");
            File.WriteAllText(Path.Combine(Pack("b"), "Mod.xml"), """<Mod id="First" />""");
            File.WriteAllText(Path.Combine(Pack("c"), "Mod.xml"), """<Mod id="Disabled" enabled="false" />""");
            Check(ContentPacks.Discover(temp).Select(p => p.Id).SequenceEqual(["Core", "First", "Later"]), "読込順");
            File.WriteAllText(Path.Combine(temp, "Mods", "ModList.xml"), """<Mods><Mod id="First" enabled="false"/></Mods>""");
            try { ContentPacks.Discover(temp); throw new InvalidOperationException("依存先なし"); }
            catch (InvalidDataException) { }
        }
        finally { Directory.Delete(temp, true); }
    }
}

internal sealed partial class Adventure
{
    internal static void CheckLanguage(string folder, bool preview)
    {
        var path = Path.Combine(Path.GetTempPath(), "lor-lang-" + Guid.NewGuid().ToString("N") + ".lor");
        var store = new Store(path);
        try
        {
            (new Preferences { Language = Loc.Language, Bindings = { [Keys.H] = Keys.F8 } }).Save(store.PreferencesPath);
            ContentChecks.Check(Preferences.ReadLanguage(store.PreferencesPath) == Loc.Language, "言語のみの先行読込");
            var a = new Adventure(store);
            string Frame(string name)
            {
                var grid = new Grid();
                a.Draw(grid);
                if (preview)
                {
                    using var display = new Display(10);
                    display.Render(grid);
                    display.Image.Save(Path.Combine(folder, Loc.Language + name + ".png"), ImageFormat.Png);
                }
                return new string(grid.Cells.Where(c => c.Span > 0).Select(c => c.Glyph).ToArray());
            }
            string title = Frame("Title");
            ContentChecks.Check(title.Contains(Loc.T("UI.Title.NewWorld")) && !title.Contains("[UI."), "タイトル");
            a.cursor = 4; a.Key(Keys.Enter); a.Key(Keys.Right); a.Key(Keys.End);
            ContentChecks.Check(Frame("Language").Contains(Loc.T("Settings.Language")), "オプション");
            a.Key(Keys.Enter);
            ContentChecks.Check(Preferences.Load(store.PreferencesPath, out _).Language == Loc.Next(Loc.Language), "言語設定の保存");
            a.Key(Keys.Escape); a.Key(Keys.N);
            Frame("Create");
            a.CommitText("Nora"); a.options[8][0] = "20261224";
            a.Key(Keys.Shift | Keys.Enter);
            ContentChecks.Check(a.page == Page.Play && store.Exists && a.g.Year == 501, "冒険開始");
            Frame("Field");
            var world = store.Load();
            ContentChecks.Check(world.Player.Name == "Nora" && world.Player.Id == a.P.Id && world.State == a.g.State, "再開");
            if (Loc.Language == "English")
            {
                ContentChecks.Check(Loc.Label("格闘") == "Unarmed Combat" && Loc.Label("人間") == "Human" &&
                    Loc.Label("頭") == "Head" && Loc.Label(CreatureDefinitions.Playable[0].Gift).StartsWith("Well balanced"), "部位・技能・種族");
                string[] values = ["人間", "剣"];
                ContentChecks.Check(Loc.T("Items.Named", values) == "人間 · 剣" && values[1] == "剣", "入力した名前の保持");
                ContentChecks.Check(ItemDefinitions.All["sword"].FullName(MaterialDefinitions.All["mithril"], 2) == "Mithril Sword", "材質と武器名の翻訳");
                ContentChecks.Check(title.Contains("Create a world") && ItemDefinitions.All["torch"].Name == "松明" &&
                    ItemDefinitions.Supply(world, "torch").Label == "Torch", "内部名と表示の分離");
            }
        }
        finally { File.Delete(path); File.Delete(store.PreferencesPath); File.Delete(path + ".bak"); }
    }
}
