using System.Xml.Linq;

namespace Resanagia;

internal static class WorldExtensionChecks
{
    static void Check(bool pass, string why)
    {
        if (!pass) throw new InvalidOperationException("地形・生活 MOD / " + why);
    }

    static void Reject(Action read, string reason)
    {
        try { read(); }
        catch (InvalidDataException) { return; }
        throw new InvalidOperationException("定義エラーの見逃し / " + reason);
    }

    static XElement Table(string name) => XmlData.Root(name + ".xml", name);
    static XElement Row(XElement root, string id) => root.Elements().Single(e => (string?)e.Attribute("id") == id);

    sealed class Batch : Recipe_Behavior
    {
        public int Calls, Inputs, Products;
        public override void OnProduced(Game game, Actor worker, IReadOnlyList<Item> inputs, IReadOnlyList<Item> products)
        {
            Calls++;
            (Inputs, Products) = (inputs.Count, products.Count);
        }
    }

    static void Production()
    {
        Check(ModApi.MaterialMatches("iron", "#ferrous") && ModApi.MaterialMatches("steel", "#ferrous") &&
            !ModApi.MaterialMatches("copper", "#ferrous"), "材質タグ");
        var geology = Table("Geology");
        var iron = geology.Elements("Ore").First(e => (string?)e.Attribute("material") == "iron");
        iron.SetAttributeValue("yield", 150);
        iron.SetAttributeValue("glyph", "%");
        Mining.Read(geology);
        Check(Mining.Minerals.Any(v => v.Part.Id == "iron" && v.Yield == 150 && v.Glyph == '%'), "鉱床記号と収量");
        iron.SetAttributeValue("glyph", "鉄");
        Reject(() => Mining.Read(geology), "鉱床の漢字記号");

        var table = Table("Workshop");
        var recipe = XElement.Parse("""
            <Recipe id="batch" item="healing" bench="lab" teachers="Market" spell="治癒"
                    parts="herb|flower:2 #ferrous:1" minLevel="99" count="3"/>
            """);
        table.Add(recipe);
        Workshop.Load(table);
        var hook = new Batch();
        var plan = Workshop.Plans["batch"] = Workshop.Plans["batch"] with { Behavior = hook };
        var g = AnatomyChecks.Field();
        var p = g.Player;
        p.Blueprints.Add(plan.Lesson);
        var bench = plan.Bench.Create(g);
        (bench.X, bench.Y) = (p.X, p.Y);
        g.Ground.Add(bench);
        foreach (string id in new[] { "herb", "flower", "steel" }) p.Bag.Add(Workshop.Parts[id].Create(g));
        _ = Smithing.Product(p, plan, g.Year);
        Check(!Smithing.Craft(g, plan.Id) && p.Bag.Count == 3 && hook.Calls == 0, "技能不足とプレビューでは消費・通知しない");
        Workshop.Plans[plan.Id] = plan with { RequiredLevel = 1 };
        Check(Smithing.Craft(g, plan.Id) && hook is { Calls: 1, Inputs: 3, Products: 3 } &&
            p.Bag.All(i => i.BaseId == "healing") && p.Bag.Select(i => i.Id).Distinct().Count() == 3, "代替素材で同じ品を別製法で製作");
        recipe.SetAttributeValue("parts", "iron:1 #ferrous:1");
        Reject(() => Workshop.Load(table), "重複素材");
    }

    static void Organisms()
    {
        var flora = Table("Plants");
        var wheat = Row(flora, "wheat");
        wheat.SetAttributeValue("seasons", "Summer");
        wheat.SetAttributeValue("soil", "Grass");
        wheat.SetAttributeValue("host", "Tree");
        Flora.Load(flora);
        var g = AnatomyChecks.Field();
        var plant = Flora.Founder("wheat")!;
        bool Grows(int day) => PlantHabitat.Accepts(g, plant, 200, 200, day);
        g.At(200, 200).Terrain = Terrain.Grass;
        Check(!Grows(30), "宿主がない");
        g.At(201, 201).Terrain = Terrain.Tree;
        Check(!Grows(29) && Grows(30) && !Grows(60), "宿主と季節");
        g.At(200, 200).Terrain = Terrain.Ground;
        Check(!Grows(30), "土壌");
        wheat.SetAttributeValue("seasons", "Summer Summer");
        Reject(() => Flora.Load(flora), "重複季節");

        var anatomy = Table("Anatomy");
        anatomy.SetAttributeValue("additional", 100);
        foreach (var part in anatomy.Elements("Part"))
            part.SetAttributeValue("weight", part.Required("id") == "LeftEye" ? 4 : 0);
        Row(anatomy, "LeftEye").SetAttributeValue("lethal", true);
        anatomy.Elements("Cover").First(e => e.Required("id") == "Body").SetAttributeValue("regions", "0 1");
        PartRules.Read(anatomy);
        int eye = AnatomyRules.Index(g.Player, BodySlot.LeftEye);
        Check(Sim.HitLocation(g, g.Player) == eye && PartRules.Covers(WearSlot.Body, 0), "外層重みと防護範囲");
        g.Player.Hp[eye] = 0;
        Check(!g.Player.Alive, "追加の致命部位");
        anatomy.Elements("Part").First(e => e.Required("id") == "Brain").SetAttributeValue("lethal", false);
        Reject(() => PartRules.Read(anatomy), "脳の致命性");
    }

    sealed class Shrine : Furniture_Behavior
    {
        public int Uses, Removed;
        public bool Allowed;
        public override bool CanUse(Game game, Furnishing furniture, Actor user) => Allowed;
        public override void OnUsed(Game game, Furnishing furniture, Actor user) => Uses++;
        public override void OnRemoved(Game game, Furnishing furniture, bool destroyed) => Removed++;
    }

    static void Furniture()
    {
        var root = Table("Furniture");
        root.Add(XElement.Parse("""
            <Plan id="testShrine" name="泉" kind="Shrine" glyph="*" color="1199FF" groups="#ferrous"
                  teachers="Magic" units="1" light="3" supports="true" effect="Mana" power="5" interval="20"/>
            """));
        Construction.Read(root);
        var behavior = new Shrine();
        var plan = Construction.Plans["testShrine"] = Construction.Plans["testShrine"] with { Behavior = behavior };
        var g = AnatomyChecks.Field();
        ConstructionChecks.Clearing(g, 200, 200);
        g.Player.Mp = 0;
        g.Player.Blueprints.Add(plan.Lesson);
        g.Player.Bag.Add(Workshop.Parts["steel"].Create(g));
        Check(Construction.Build(g, plan.Id, "steel", 201, 200) && Construction.Lit(g, 200, 200, 0) &&
            Stability.Distance(g, 201, 200, 0) == 0, "祭壇の照明・支持");
        var work = Construction.At(g, 201, 200, 0)!;
        Check(!Construction.Activate(g, work) && work.NextUse == 0, "利用拒否に待ち時間は発生しない");
        behavior.Allowed = true;
        Check(Construction.Activate(g, work) && g.Player.Mp > 0 && !Construction.Activate(g, work) &&
            behavior.Uses == 1, "祭壇の使用と再使用待ち");
        Check(Construction.Dismantle(g, work) && behavior.Removed == 1 && g.Sconces.Count == 0, "撤去と消灯");
        Row(root, "testShrine").SetAttributeValue("effect", "MissingEffect");
        Reject(() => Construction.Read(root), "未定義の共通効能");
    }

    sealed class Alcove : Carving_Behavior
    {
        public override void Generate(CarvingContext context, IReadOnlyList<int> arguments, FloorBrush brush)
            => brush.Room(context.Level, arguments[0], 2, 1);
    }

    static void Landscape()
    {
        var root = Table("WorldTerrain");
        var land = Row(root, "world");
        land.SetAttributeValue("riverPairs", 0);
        land.SetAttributeValue("centralWidth", 16);
        land.SetAttributeValue("depth", 9);
        LandscapeSettings.Read(root);
        var g = new Game { Seed = 747 };
        Check(WorldGen.Natural(g, 50110, 50000).Depth == 9 && WorldGen.RiverCrosses(g, 50125, 50000, 1) &&
            !WorldGen.RiverCrosses(g, 58210, 50000, 1), "地表と世界地図の河川");
        land.SetAttributeValue("spacing", 1);
        Reject(() => LandscapeSettings.Read(root), "河川の間隔");

        var structures = Table("Structures");
        structures.Add(XElement.Parse("""<Command id="Annex" code="Join -2 0; Room 3 1 1 2"/>"""));
        structures.Add(XElement.Parse("""<Generator id="AnnexTest"><Floor code="Tower; Annex"/></Generator>"""));
        StructureCatalog.Read(structures);
        var site = new Site { Generator = "AnnexTest" };
        Check(StructureCatalog.Program(site, 1) is [{ Op: "Tower" }, { X: -2 }, { W: 1, H: 2 }], "部品展開");
        var command = new Carving("Test") { Behavior = new Alcove(), Arguments = [-2] };
        Check(command.Generate(g, site, 2, -2) is [{ Op: "Room", X: 2, Y: -2, W: 2 }], "DLL の当該階編集");
        Row(structures, "Annex").SetAttributeValue("code", "Annex");
        Reject(() => StructureCatalog.Read(structures), "再帰命令");
    }

    static void Liquid()
    {
        var root = Table("Flow");
        var water = Row(root, "Water");
        water.SetAttributeValue("interval", 2);
        water.SetAttributeValue("sweep", 0);
        water.SetAttributeValue("temperature", 10);
        water.SetAttributeValue("mix", "Mana");
        water.SetAttributeValue("mixPower", 5);
        var g = AnatomyChecks.Field();
        g.Player.Mp = 0;
        g.At(200, 200).Terrain = Terrain.Water;
        int temp = Sim.Temperature(g, 200, 200);
        FlowRules.Read(root);
        Check(Sim.Temperature(g, 200, 200) == temp + 10, "水温");
        g.Levels[Game.Index(200, 200, -1)] = new Tile { Terrain = Terrain.Chasm };
        g.Levels[Game.Index(201, 200, -1)] = new Tile { Terrain = Terrain.Lava };
        Sim.FlowChanged(g, 200, 200, 0);
        g.Turn = 1;
        Sim.AdvanceFlow(g);
        Check(g.At(200, 200, -1).Open && g.FlowFront.Count > 0, "流下待ち");
        var witness = new Actor { Id = g.Id(), X = 201, Y = 200, Z = -1, Mp = 0 };
        g.Actors.Add(witness);
        g.Turn++;
        Sim.AdvanceFlow(g);
        Check(g.Player.Z == 0 && g.At(200, 200, -1).Aquatic && witness.Mp > 0, "押し流し無効と合流反応");
        water.SetAttributeValue("mixPower", null);
        Reject(() => FlowRules.Read(root), "合流強度がない");
    }

    // --check-mods also executes the real, externally compiled StoneGrove classes.
    internal static void Sample()
    {
        var g = AnatomyChecks.Field();
        var a = g.Player;
        void Bench(string id)
        {
            var item = Workshop.Benches[id].Create(g);
            (item.X, item.Y) = (a.X, a.Y);
            g.Ground.Add(item);
        }
        Bench("anvil");
        var ore = Mining.Minerals.First(v => v.Part.Id == "iron").Gather(g);
        a.Bag.Add(ore);
        Check(Mining.Refine(g, ore) && a.Bag.Single().Price == Workshop.Parts["iron"].Price + 2, "DLL 精錬");
        Bench("lab");
        var tonic = Workshop.Plans["GroveTonic"];
        a.Blueprints.Add(tonic.Lesson);
        foreach (string id in new[] { "herb", "flower", "water" }) a.Bag.Add(Workshop.Parts[id].Create(g));
        int power = Smithing.Product(a, tonic, g.Year).Power;
        Check(Smithing.Craft(g, tonic.Id) && a.Bag.Count(i => i.BaseId == tonic.Output && i.Power == power + 2) == 2, "DLL 製作");
        g.At(a.X, a.Y).Height = 10;
        Check(!PlantHabitat.Accepts(g, Flora.Founder("healleaf")!, a.X, a.Y, 0), "DLL 生育地");
        a.Mp = 0;
        a.Hp[AnatomyRules.Index(a, BodySlot.RightHand)] = 0;
        AnatomyRules.Regrow(a, g);
        Check(a.Mp > 0, "DLL 再生");
        a.Mp = a.MaxMp;
        var shrine = new Furnishing { PlanId = "GroveShrine", MaterialId = "iron", X = a.X, Y = a.Y };
        g.Furnishings[Game.Index(a.X, a.Y, a.Z)] = shrine;
        Check(!Construction.Activate(g, shrine) && shrine.NextUse == 0, "DLL 家具");
        Terrain cover = Terrain.Ground;
        int height = 2;
        LandscapeSettings.Sample(g, new(g.Seed, 10, 30, "Grass", 1), ref cover, ref height);
        Check(cover == Terrain.Grass, "DLL 離島");
        var site = new Site { Generator = "gallery" };
        var command = StructureCatalog.Program(site, 1).Last();
        Check(command.Generate(g, site, 1, -1) is [{ X: 3, Y: -2, W: 2 }], "DLL 部屋");
        a.Boat = true;
        Check(!FlowRules.Water.Carries(g, new(a.X, a.Y, 0, null), new(a.X, a.Y, -1, null), a), "DLL 流れ");
    }

    public static void Run()
    {
        try { Production(); }
        finally { Workshop.Load(); Mining.Load(); Construction.Load(); }
        try { Organisms(); Furniture(); Landscape(); Liquid(); }
        finally
        {
            Flora.Load();
            PartRules.Load();
            Construction.Load();
            LandscapeSettings.Read(Table("WorldTerrain"));
            StructureCatalog.Load();
            FlowRules.Read(Table("Flow"));
        }
    }
}
