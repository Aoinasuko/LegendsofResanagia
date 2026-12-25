using System.Drawing.Imaging;

namespace Resanagia;

internal sealed partial class Adventure
{
    static void CheckJourney(bool test, string message)
    {
        if (!test) throw new InvalidOperationException("旅と拡張 / " + message);
    }

    internal static void CheckJourneyRules()
    {
        var game = AnatomyChecks.Field();
        var p = game.Player;
        CheckJourney(Scenarios.Current(game).Objective == Scenarios.Goal.Boss &&
            StartingKits.Select(game, p.Species, "").Gold == 80, "標準シナリオ");
        var training = new SkillDefinition(SkillKind.Action, "slope", "test", 2, new(1, 100)) { Step = 3 };
        training.Practice(game, p, 6);
        CheckJourney(training.Level(p) == 2, "必要経験 2、次は 5");
        training.Practice(game, p);
        CheckJourney(training.Level(p) == 3, "累計 7 で Lv3");
        CheckJourney(Inventory.Limit == 27 && Sim.FreeLoad == 30000 && Sim.Speed(p, 60000) == Sim.Speed(p, 0) / 3,
            "標準の過積載");
        try
        {
            Difficulty.Load(System.Xml.Linq.XElement.Parse("""
                <Difficulty active="travel">
                  <Preset id="travel" slots="12" freeGrams="20000" penalty="100" skillRate="125" statRate="25" actionTime="150"/>
                </Difficulty>
                """));
            CheckJourney(Inventory.Limit == 12 && Sim.FreeLoad == 20000 && Sim.Speed(p, 40000) == Sim.Speed(p, 0) / 2 &&
                Difficulty.Time(game) == 150 && Difficulty.Experience(game, p, "test", 100, false) == 125, "難易度の倍率");
            int before = p.AttributeXp[(int)Stat.筋力];
            for (int i = 0; i < 4; i++) Stats.Gain(game, p, Stat.筋力, 1);
            CheckJourney(p.AttributeXp[(int)Stat.筋力] == before + 1, "小さい経験値の繰り越し");
        }
        finally { Difficulty.Load(); }
        var state = game.State;
        for (int i = 0; i < 24; ++i)
        {
            int tier = LootData.Tier(game, 3);
            var option = LootData.Choose(game, new(LootSource.Floor, null, -2, 3, 1, null, null));
            uint next = game.State;
            game.State = state;
            int n = game.Roll(100) + 12;
            CheckJourney(tier == (n < 60 ? 0 : n < 85 ? 1 : n < 104 ? 2 : n < 116 ? 3 : 4) &&
                option?.Category == (Kind)game.Roll(5) && next == game.State, "標準抽選の再現");
            state = next;
        }
        var glyph = DisplayRules.Symbols[Kind.Arrow];
        CheckJourney(Symbol(new Item { Kind = Kind.Arrow }) == glyph && DisplayRules.Options.Count == 0, "施設・品種表示");
    }

    // Test the same public DLL and merged XML that ship in the optional example.
    internal static void CheckTidewatch(string? folder)
    {
        var file = new Store(Path.Combine(Path.GetTempPath(), $"tide-{Guid.NewGuid():N}.lor"));
        var a = new Adventure(file);
        void Press(params Keys[] keys) { foreach (var key in keys) a.Key(key); }
        void Capture(string image)
        {
            if (folder == null) return;
            var grid = new Grid();
            a.Draw(grid);
            using var display = new Display(10);
            display.Render(grid);
            display.Image.Save(Path.Combine(folder, image + ".png"), ImageFormat.Png);
        }
        try
        {
            Press(Keys.N);
            a.options[8][0] = "20261224";
            a.cursor = Fields.Length;
            int index = Scenarios.All.FindIndex(s => s.Id == "Tidewatch");
            for (int i = 0; i < index; i++) Press(Keys.Right);
            CheckJourney(a.storyIndex == index && a.Value(7) == Loc.T("Tide.Born"), "選択と経歴");
            Capture("Journey");
            Press(Keys.Shift | Keys.Enter);
            var g = a.g;
            var p = a.P;
            CheckJourney(a.page == Page.Play && g.ScenarioId == "Tidewatch" && !g.Won &&
                p.Bag.Count(i => i.BaseId == "fishingBait") == 20 && p.Bag.Any(i => i.BaseId == "fishingRod") &&
                p.Gold == 24 + a.SelectedRace.GoldBonus && p.Weapon != null && p.Armor != null, "旅支度");
            var bait = g.Ground.Where(i => i.ModData?.ContainsKey("Tidewatch.Depth") == true).ToArray();
            CheckJourney(bait.Length >= 3 && bait.Length % 3 == 0 &&
                bait.All(i => Math.Abs(i.Z) <= 3 && i.BaseId == "fishingBait"), "浅層限定の戦利品");
            CheckJourney(DisplayRules.Lines(g).Any() && ModApi.ActionSkillLevel(p, "tideWatch") == 2, "固有の技能・右欄");
            Capture("JourneyField");
            a.page = Page.Options;
            a.settingTab = SettingTab.Mods;
            a.settingRows[(int)SettingTab.Mods] = DisplayRules.Options.FindIndex(o => o.Id == "Tidewatch.Meter");
            Capture("JourneyOptions");
            Press(Keys.Enter);
            CheckJourney(!ModApi.Option("Tidewatch.Meter") &&
                !Preferences.Load(file.PreferencesPath, out _).ModOptions["Tidewatch.Meter"], "オプションの永続化");
            Press(Keys.Enter, Keys.Escape, Keys.Escape);
            g.Minute = 720;
            var friend = new Actor { Id = g.Id(), X = p.X + 1, Y = p.Y, Name = "Mio", Role = Role.Resident, Species = p.Species };
            g.Actors.Insert(0, friend);
            long start = g.Turn;
            Press(Keys.Shift | Keys.V, Keys.Enter);
            CheckJourney(a.page == Page.List && a.rows.Count == 2, "対象と確認");
            Press(Keys.Escape);
            CheckJourney(g.Turn == start && p.ActionUses["tideWatch"] == 2, "取消");
            Press(Keys.Shift | Keys.V, Keys.Enter, Keys.Down, Keys.Enter);
            CheckJourney(g.Turn == start + 2 && p.ActionUses["tideWatch"] == 5 &&
                ModApi.ActionSkillLevel(p, "tideWatch") == 3, "2 行動、DLL の訓練補正、段階成長");
            int before = p.Bag.Count(i => i.BaseId == "bag");
            p.ActionUses["fishing"] = 20;
            Press(Keys.OemPeriod);
            CheckJourney(g.Won && a.page == Page.End && p.Bag.Count(i => i.BaseId == "bag") == before + 1 &&
                g.ModData?["Tidewatch.Graduate"] == p.Name, "技能による勝利・報酬");
            Capture("JourneyEnding");
            var restored = file.Load();
            int history = restored.History.Count;
            Scenarios.Evaluate(restored);
            CheckJourney(restored.Won && restored.ScenarioId == g.ScenarioId && restored.History.Count == history &&
                restored.Player.Bag.Count(i => i.BaseId == "bag") == before + 1, "再開しても目標の処理は 1 回");
        }
        finally
        {
            File.Delete(file.FilePath);
            File.Delete(file.FilePath + ".bak");
            File.Delete(file.PreferencesPath);
        }
    }
}
