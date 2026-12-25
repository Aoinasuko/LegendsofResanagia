namespace Resanagia;

internal static class PerceptionChecks
{
    internal static void Check(bool ok, string why)
    {
        if (!ok) throw new InvalidOperationException("透明と看破 / " + why);
    }

    static (Game World, Actor Target) Room()
    {
        var g = new Game { Seed = 184, State = 223, Year = 501 };
        var p = g.Player;
        g.Sites.Add(new() { Id = g.Id(), X = 200, Y = 200, Kind = SiteKind.Ruin });
        (p.Id, p.X, p.Y, p.Torch, p.Wits) = (g.Id(), 200, 200, 100, Intellect.人間並み);
        for (int x = 192; x <= 208; ++x)
            for (int y = 192; y <= 208; ++y)
                g.Surface[Game.Index(x, y, 0)] = new Tile { Terrain = Terrain.Floor };
        var target = new Actor
        {
            Id = g.Id(),
            X = 202,
            Y = 200,
            HomeX = 202,
            HomeY = 200,
            Name = "シルヴァ",
            Role = Role.Monster,
            Species = "人間",
            Glyph = '@',
            Wits = Intellect.人間並み,
            Hostile = true,
            Speed = 100,
            Passives = ["Invisible"]
        };
        g.Actors.Add(target);
        return (g, target);
    }

    public static void Run()
    {
        var (g, a) = Room();
        var p = g.Player;
        var store = new Store(Path.Combine(Path.GetTempPath(), $"lor-senses-{Guid.NewGuid():N}.lor"));
        try
        {
            Check(Sim.CanSee(g, a.X, a.Y) && !Sim.CanSee(g, a) && a.DisplayName(g) == "何か", "床は見えても透明な相手は見えない");
            CreatureLore.ObserveVisible(g);
            CreatureLore.Engage(g, p, a);
            Check(!g.CreatureRecords.ContainsKey(a.Id), "姿の見えない敵を図鑑に追加しない");
            p.SpouseId = a.Id;
            p.SpouseName = a.Name;
            Check(!Family.Profile(p, g).Contains(a.Name), "家系の現在の表示名も伏せる");
            p.SpouseId = 0;
            p.SpouseName = "";
            var ray = new Formula("test", "試験の矢", 1, 0, "", "", [new Dose(Essence.Fire, 2, 100)], "",
                true, true, 3, 6, 0, Shape.発射物);
            Check(Arcana.Nearest(g, ray) == null && Arcana.Trace(g, p, ray, a.X, a.Y).Error.Length > 0 &&
                !Sim.Magic(g, a, 4), "直接狙う術と自動選択から除外");
            var bow = ItemDefinitions.All["bow"];
            p.Weapon = bow.Create(g, bow.Materials[0]);
            Check(!Sim.ShotClear(g, a), "看破していない相手を弓で狙えない");
            Adventure.CheckPerceptionUi(store, g, a);
            Flora.Apply(g, p, Essence.Infrared, 3);
            Check(p.Infrared > 0 && Sim.CanSee(g, a) && a.DisplayName(g) == a.Name &&
                Arcana.Nearest(g, ray) == a && Sim.ShotClear(g, a), "赤外線で体温のある相手を看破");
            CreatureLore.Observe(g, a);
            g.CreatureRecords[a.Id].Stage = 2;
            Adventure.CheckPerceptionUi(store, g, a);
            g.At(201, 200).Terrain = Terrain.Wall;
            Check(!Sim.CanSee(g, a) && a.DisplayName(g) == "何か", "壁を通しては看破できない");
            g.At(201, 200).Terrain = Terrain.Floor;
            a.Passives.Add("Undead");
            Check(!Sim.CanSee(g, a), "アンデッドは熱源にならない");
            a.Passives.Remove("Undead");
            a.ColdBlooded = true;
            Check(!Sim.CanSee(g, a) && CreatureLore.Stage(g, a) == 0, "冷血動物は赤外線で捉えられず、知識も伏せる");
            a.Burning = 2;
            Check(Sim.CanSee(g, a), "炎上中なら熱源を感知する");
            a.Burning = 0;
            Flora.Apply(g, p, Essence.Telepathy, 3);
            Check(p.Telepathy > 0 && Sim.CanSee(g, a) && CreatureLore.Stage(g, a) == 2, "テレパシーで冷血動物を看破、既知の段階を復元");
            a.Wits = Intellect.無し;
            Check(!Sim.CanSee(g, a), "心も熱もない透明な相手は看破できない");
            Adventure.CheckPerceptionUi(store, g, a);
            p.Infrared = p.Telepathy = 0;
            a.Wits = Intellect.低い;
            p.Weapon.Affixes = [new(AffixKind.Sense, "テレパシー", 1)];
            Check(!Sim.CanSee(g, a), "看破距離を超えた相手");
            p.OtherGear[WearSlot.Head] = new Item
            {
                Id = g.Id(),
                Kind = Kind.Armor,
                Identified = true,
                Affixes = [new(AffixKind.Sense, "テレパシー", 1)]
            };
            var helm = p.OtherGear[WearSlot.Head];
            Check(Sim.CanSee(g, a) && Gear.Details(helm).Contains("テレパシー 1歩"), "装備の距離を合算し詳細で読める");
            helm.Durability = 0;
            Check(!Sim.CanSee(g, a), "壊れた装備からは看破能力を得ない");
            p.Weapon = null;
            p.Passives.Add("Telepathy");
            Check(Sim.CanSee(g, a), "先天的なテレパシー");
            p.Passives.Clear();
            store.Save(g);
            var saved = store.Load();
            var savedActor = saved.Actors.Single();
            Check(savedActor.Name == "シルヴァ" && savedActor.DisplayName(saved) == "何か" &&
                savedActor.ColdBlooded && savedActor.Passives.Contains("Invisible"), "本名と能力を隠したまま再開");
            a.X = 201;
            g.Messages.Clear();
            Check(Sim.Move(g, 1, 0) && p.X == 200 && g.Messages.Any(s => s.Contains("何か")) &&
                g.Messages.All(s => !s.Contains(a.Name)), "隣でぶつかった相手とは実名を明かさず交戦できる");

            (g, a) = Room();
            p = g.Player;
            a.Passives.Clear();
            Flora.Apply(g, p, Essence.Invisibility, 5);
            Check(p.Invisibility > 0 && Perception.Hidden(a, p), "透明になる効能");
            Sim.Tick(g);
            Check(a.Pursuit == null && a.X == a.HomeX, "敵は見えないプレイヤーを追跡しない");
            a.Passives.Add("Infrared");
            Sim.Tick(g);
            Check(a.Pursuit?.Hero == p.Id && a.Distance(p) == 1, "看破能力のある敵は追跡する");
        }
        finally { File.Delete(store.FilePath); }
    }
}

internal sealed partial class Adventure
{
    internal static void CheckPerceptionUi(Store store, Game world, Actor subject)
    {
        var ui = new Adventure(store) { g = world, page = Page.Play };
        var grid = new Grid();
        ui.Field(grid);
        int mapX = 49 + 2 * (subject.X - world.Player.X);
        int mapY = MapHeight / 2 + subject.Y - world.Player.Y;
        bool visible = Sim.CanSee(world, subject);
        PerceptionChecks.Check((grid.Cells[mapY * Grid.W + mapX].Glyph == subject.Glyph) == visible &&
            (grid.Cells[NearbyRow * Grid.W + SidebarX + 2].Glyph == subject.Glyph) == visible,
            "地図と付近のHP表示は同じ看破条件を使う");
        ui.StartInspect(subject.X, subject.Y);
        if (!Sim.CanSee(world, subject))
        {
            PerceptionChecks.Check(!ui.Visible().Contains(subject) && !ui.InspectText().Contains(subject.Name) &&
                !ui.InspectText().Contains(subject.Species) && ui.Profile(subject).StartsWith("何か"),
                "調査・一覧・詳細に種族や本名を出さない");
            ui.LookKey(Keys.Enter, false);
            PerceptionChecks.Check(ui.rows.All(r => !r.Name.Contains(subject.Name) && !r.Text.Contains(subject.Name)),
                "調査で対象を決定しても本名を出さない");
            if (world.CreatureRecords.ContainsKey(subject.Id))
            {
                ui.CreatureBook();
                PerceptionChecks.Check(ui.rows.Any(r => r.Name.Contains("何か")) &&
                    ui.rows.All(r => !r.Name.Contains(subject.Name) && !r.Text.Contains(subject.Name)),
                    "既知の生物が透明になると図鑑で実名を伏せる");
                var rumor = new Rumor { ActorId = subject.Id, Level = 3, Name = subject.Name, Detail = subject.Name };
                PerceptionChecks.Check(rumor.DisplayName(world) == "何か" &&
                    !Society.RumorText(world, rumor).Contains(subject.Name), "確定した噂でも本名を伏せる");
            }
        }
        else
        {
            PerceptionChecks.Check(ui.Visible().Contains(subject) && ui.InspectText().Contains(subject.Name) &&
                ui.Profile(subject).Contains(Passives.Of("Invisible").Name), "具体的な知識でパッシブが読める");
        }
    }
}
