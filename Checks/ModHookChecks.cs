using System.Xml.Linq;

namespace Resanagia;

internal static class ModHookChecks
{
    static void Check(bool ok, string message)
    {
        if (!ok) throw new InvalidOperationException("DLL MOD / " + message);
    }

    public static void Run()
    {
        var g = AnatomyChecks.Field();
        var p = g.Player;
        var torch = ModApi.CreateItem(g, "torch");
        p.Bag.Add(torch);
        int before = p.Torch;
        Check(ItemDefinitions.Behavior(torch) is Item_Torch &&
            Society.Use(g, torch) && !p.Bag.Contains(torch) && p.Torch == before + torch.Power,
            "松明の使用と消費");
        p.Mp = 0;
        Check(ModApi.GrantPassive(p, "FastMind") && !ModApi.GrantPassive(p, "FastMind"), "二重付与");
        g.Turn = 2;
        Passives.Tick(g, p);
        Check(p.Mp == 0, "未発動");
        g.Turn = 3;
        Passives.Tick(g, p);
        Check(p.Mp == 1, "魔力循環");
        int hand = AnatomyRules.Index(p, BodySlot.LeftHand);
        p.Hp[hand] = 0;
        ModApi.ApplyEffect(g, p, "Regrow", 1);
        Check(p.Hp[hand] > 0, "欠損再生");
        CheckCreation();
        EquipmentHookChecks.Run();
        foreach (string name in new[] { "Resanagia.Effect_Regrow", "Unknown.Item", "System.Object" })
        {
            var row = new XElement("Tool", new XAttribute("id", "test"), new XAttribute("class", name));
            try { ModHooks.Bind<Item_Behavior>(row); }
            catch (InvalidDataException) { continue; }
            throw new InvalidOperationException("不正なクラスを受理 " + name);
        }
        if (ContentPacks.Ordered.Any(pack => pack is { Id: "SunCharm", AllowCode: true }))
            CheckSample();
        if (ContentPacks.Ordered.Any(pack => pack.Id == "RangerTools")) CheckAxe();
        if (ContentPacks.Ordered.Any(pack => pack.Id == "RiverFair")) SocietyExtensionChecks.Sample();
        if (ContentPacks.Ordered.Any(pack => pack is { Id: "StoneGrove", AllowCode: true })) WorldExtensionChecks.Sample();
    }

    static void CheckAxe()
    {
        var g = new Game { Seed = 14122 };
        WorldGen.Generate(g);
        Society.Generate(g);
        var smith = g.Actors.First(a => Markets.Fixed(a) && a.Facility == Facility.Smith);
        var counter = smith.Shop!;
        var p = g.Player;
        p.Id = g.Id();
        p.Gold = 1000;
        (p.X, p.Y, p.Z) = (counter.X, counter.Y, counter.Z);
        var tool = Markets.Stock(g, smith).Single(i => i.BaseId == "rangerAxe");
        Check(Society.Pickup(g, tool) && Mining.AvailableTool(p, Mining.Axe) == null && Society.Pay(g, smith), "未精算と会計");
        g.Day += 7;
        Markets.Day(g);
        Check(Markets.Stock(g, smith).Any(i => i.BaseId == "rangerAxe" && i.Id != tool.Id), "再入荷");
        var field = AnatomyChecks.Field();
        var actor = field.Player;
        tool.Id = field.Id();
        var basic = ModApi.CreateItem(field, Mining.Axe);
        actor.Bag.AddRange([basic, tool]);
        var t = field.At(actor.X + 1, actor.Y);
        t.Terrain = Terrain.Tree;
        var job = Mining.Inspect(field, actor.X + 1, actor.Y, 0);
        int wear = tool.Durability;
        Check(Mining.AvailableTool(actor, Mining.Axe) == tool && Fieldwork.DigTime(actor, job, tool) <
            Fieldwork.DigTime(actor, job, basic) && Fieldwork.Dig(field, 1, 0) && t.Terrain == Terrain.Ground &&
            tool.Durability == wear - 2, "MOD 斧の選択・速度・耐久");
        var save = new Store(Path.Combine(Path.GetTempPath(), $"axe-{Guid.NewGuid():N}.lor"));
        try
        {
            save.Save(field);
            var restored = save.Load().Player;
            var copy = Mining.AvailableTool(restored, Mining.Axe)!;
            Check(copy.BaseId == tool.BaseId && copy.Durability == tool.Durability, "斧の再開");
            copy.Durability = 0;
            Check(Mining.AvailableTool(restored, Mining.Axe)?.BaseId == Mining.Axe, "破損");
        }
        finally { File.Delete(save.FilePath); }
    }

    sealed class CreationProbe : Item_Behavior
    {
        internal readonly List<(Item Item, int Id)> Calls = [];
        public override void OnCreated(Game game, Item item) => Calls.Add((item, item.Id));
    }

    static void CheckCreation()
    {
        var g = AnatomyChecks.Field();
        var p = g.Player;
        var probe = new CreationProbe();
        var definitions = (IDictionary<string, ItemDef>)ItemDefinitions.All;
        var originals = definitions.Values.Where(d => d.Kind is Kind.Potion or Kind.Book or Kind.Scroll).ToArray();
        try
        {
            foreach (var d in originals) definitions[d.Id] = d with { Behavior = probe };
            var plan = Workshop.Plans["healing"];
            var bench = plan.Bench.Create(g);
            (bench.X, bench.Y, bench.Z) = (p.X, p.Y, p.Z);
            g.Ground.Add(bench);
            p.Blueprints.Add(plan.Lesson);
            int next = g.NextId;
            Check(Smithing.Product(p, plan, g.Year).Id == 0 && !Smithing.Craft(g, plan.Id) &&
                probe.Calls.Count == 0 && g.NextId == next, "プレビューと失敗時に生成しない");
            foreach (var cost in plan.Costs)
                for (int i = 0; i < cost.Amount; i++) p.Bag.Add(cost.Part.Create(g));
            Check(Smithing.Craft(g, plan.Id), "製薬の成功");
            var book = Spellcraft.Make(g, "火矢", Kind.Book, 1);
            var scroll = Spellcraft.Make(g, "火矢", Kind.Scroll, 1);
            var merchant = new Actor { Facility = Facility.Market };
            g.Plants.Add(Flora.Founder("wheat")!);
            g.Liquids.Add(new("water", "水", "泉", Essence.Heal, 1));
            g.Formulas.Add(new("test", "検査薬", g.Year, g.Sites[0].Id, "wheat", "water",
                [new(Essence.Heal, 3, 100)], "", false, false, 0, 0, 0));
            Discipline.Stock(g, merchant, new Random(1));
            Item[] expected = [p.Bag.Single(), book, scroll, merchant.Bag.Single(i => i.Kind == Kind.Potion)];
            Check(probe.Calls.SequenceEqual(expected.Select(i => (i, i.Id))) &&
                expected.All(i => i.Id > 0 && i.Names == g.KnownItems), "製作・製本・調薬の実物だけに生成フックを一度通知");
        }
        finally
        {
            foreach (var d in originals) definitions[d.Id] = d;
        }
    }

    static void CheckSample()
    {
        var g = AnatomyChecks.Field();
        var p = g.Player;
        const string key = "SunCharm.Sunlight", passive = "SunCharm.SunTouched";
        Check(ModHooks.Active && ModApi.Items.Contains("sunCharm") && ModApi.Passives.Contains(passive) &&
            ModApi.Effects.Contains(key) && SharedEffects.Skill("効能・" + key, out var effect) &&
            effect == ModApi.Effect(key) && SharedEffects.Pool.Contains(effect), "追加した三種類の定義");
        p.Mp = p.Torch = 0;
        ModHooks.HeroStarted(g);
        ModHooks.HeroStarted(g);
        var charm = p.Bag.Single(i => i.BaseId == "sunCharm");
        if (Loc.Language is "Japanese" or "English")
            Check(charm.Label == (Loc.Language == "English" ? "Sun Charm" : "日だまりのお守り"), "MOD の表示名");
        Check(Society.Use(g, charm) && !p.Bag.Contains(charm) && p.Mp == 4 && p.Torch == 8 &&
            p.Passives.Contains(passive), "旅立ち、道具の使用、独自効能");
        g.Turn = 12;
        g.Minute = 0;
        Passives.Tick(g, p);
        Check(p.Mp == 4, "夜間");
        g.Minute = 720;
        Passives.Tick(g, p);
        Check(p.Mp == 5, "昼間の独自能力");
        var action = ActionDefinitions.All.Single(r => r.Id == "SunCharm.Bask");
        Check(action.Execute(g) && p.Mp == 6, "DLL 行動");
        g.Minute = 0;
        Check(!action.Execute(g) && p.Mp == 6, "実行時の再判定");
        var npc = new Actor { Id = g.Id(), Role = Role.Resident, Wits = Intellect.人間並み, Mp = 0, X = p.X + 1, Y = p.Y };
        var npcGift = ModApi.CreateItem(g, "sunCharm");
        npc.Bag.Add(npcGift);
        Check(Tactics.Act(g, npc) && npc.Mp == 4 && !npc.Bag.Contains(npcGift) && !Tactics.Act(g, npc),
            "NPC の DLL 道具の選択・消費");

        var another = ModApi.CreateItem(g, "sunCharm");
        p.Bag.Add(another);
        another.ModData = new() { ["SunCharm.charge"] = "2" };
        var copy = another.MakeCopy(g.Id(), true);
        copy.ModData!["SunCharm.charge"] = "3";
        Check(another.ModData["SunCharm.charge"] == "2", "複製した品の状態は独立");
        g.ModData = new() { ["SunCharm.phase"] = "1" };
        var file = new Store(Path.Combine(Path.GetTempPath(), $"lor-hooks-{Guid.NewGuid():N}.lor"));
        try
        {
            file.Save(g);
            var restored = file.Load();
            ModHooks.HeroStarted(restored);
            Check(restored.ModData?["SunCharm.phase"] == "1" && restored.Player.ModData?["SunCharm.Gift"] == "1" &&
                restored.Player.Bag.Single(i => i.BaseId == "sunCharm").ModData?["SunCharm.charge"] == "2" &&
                restored.Player.Passives.Contains(passive), "保存・再開と二重受け取り防止");
        }
        finally { File.Delete(file.FilePath); }
    }
}
