using System.Xml.Linq;

namespace Resanagia;

internal static class CreatureChecks
{
    static void Check(bool ok, string message)
    {
        if (!ok) throw new InvalidOperationException("生物 XML " + message);
    }

    public static void Run()
    {
        var races = CreatureDefinitions.Playable;
        Check(races.Length == 6 && CreatureDefinitions.Jobs.Count == 5, "旅人と住民の職業");
        foreach (var race in races)
        {
            var player = new Actor { Role = Role.Player };
            race.Type.Apply(player);
            Check(player.Glyph == '@' && player.Species == race.Type.Name &&
                player.Attributes.SequenceEqual(race.Type.InitialStats) &&
                player.MaxMp == race.Type.Mp + 2 * Stats.Delta(player, Stat.魔力) + Stats.Delta(player, Stat.知力) && player.Mp == player.MaxMp &&
                player.Hp.SequenceEqual(player.MaxHp) && player.Hp.All(hp => hp > 0), race.Type.Name);
            Check(CreatureDefinitions.Residents.Count(r => r == race) == race.Weight, "住民の出現比率");
            Check(player.NeckSlot >= 6 && Sim.BodyPart(player, player.NeckSlot) == "首" &&
                player.Parts!.Count(p => p == BodySlot.Neck) == 1, race.Type.Name + " の首");
        }
        var dwarf = new Actor { Role = Role.Player };
        races.Single(r => r.Type.Name == "ドワーフ").Type.Apply(dwarf);
        Check(dwarf.MaxHp.Take(6).SequenceEqual([28, 56, 23, 23, 28, 28]) && dwarf.Attack == 9 &&
            dwarf.Defense == 3, "ドワーフの体型と攻防");

        var g = new Game();
        var wolfKind = Sim.Wildlife[(int)Biome.Grass].Single(s => s.Name == "グラスウルフ");
        var wolf = Sim.Create(g, wolfKind, 0, 0);
        var carp = Sim.Create(g, Sim.Wildlife[(int)Biome.Ocean].Single(s => s.Name == "コーラルタイ"), 0, 0);
        Check(Sim.BodyPart(wolf, 2) == "左前脚" && wolf.Diet == Diet.Carnivore &&
            Sim.BodyPart(carp, 2) == "左胸鰭" && carp.Territorial, "生態と部位構成");
        var boss = Sim.Create(g, CreatureDefinitions.Special[Role.Boss], 0, 0);
        Check(boss.Name == "リザナギア" && boss.Color == 0x75E5FF && boss.Hp[1] == 102 &&
            boss.Skills.SequenceEqual(["不死のブレス"]) && boss.Resist == "氷雪", "竜の主");
        var beast = CreatureDefinitions.Special[Role.Beast];
        for (int i = 0; i < 64; i++) Sim.Create(g, beast, 0, 0);
        var flying = g.Actors.First(a => a.WingFlight);
        Check(Sim.CanFly(flying) && Sim.BodyPart(flying, 2) == "左翼", "固有個体の翼");
        flying.Hp[2] = 0;
        Check(!Sim.CanFly(flying) && !Sim.CanFloat(flying), "翼の負傷");

        // Change an in-memory XML copy without touching the installed data.
        var bodies = XmlData.Root("Bodies.xml", "Bodies");
        CheckLayers(bodies);
        var xml = new XElement(bodies.Elements("Body").First());
        var core = xml.Elements("Part").Single(p => p.Required("slot") == "Core");
        core.SetAttributeValue("percent", "200");
        core.SetAttributeValue("name", "心臓");
        var edited = wolf.MaxHp[0];
        var custom = wolfKind with { Body = BodyDefinition.Read(xml) };
        var second = Sim.Create(g, custom, 0, 0);
        Check(second.Hp[1] == edited * 2 && Sim.BodyPart(second, 1) == "心臓" &&
            Sim.BodyPart(wolf, 1) == "胴", "XML の変更を個体に反映");
        xml.Add(new XElement(core));
        try { BodyDefinition.Read(xml); }
        catch (InvalidDataException) { return; }
        throw new InvalidOperationException("重複した急所が受理されました。");
    }

    static void CheckLayers(XElement bodies)
    {
        var a = new Actor();
        foreach (var xml in bodies.Elements("Body"))
        {
            var body = BodyDefinition.Read(xml);
            foreach (bool flies in new[] { false, true })
            {
                body.Build(a, 25, flies);
                var parent = a.PartParents!;
                var chance = a.PartChances!;
                Check(parent.Length == a.Hp.Length && chance.Length == a.Hp.Length, "翼の有無と層の数");
                Check(a.NeckSlot == Array.IndexOf(a.Parts!, BodySlot.Neck), xml.Required("id") + " の首の位置");
                if (xml.Required("id") is "undead" or "armedUndead")
                    Check(a.NeckSlot >= 6 && a.BrainSlot == -1 && !a.Parts!.Contains(BodySlot.Heart) &&
                        body.Armed == (xml.Required("id") == "armedUndead"), "アンデッドの首と武装");
                if (xml.Required("id") is "gel" or "spirit") Check(a.NeckSlot == -1, "首のない体型");
                for (int i = 0; i < parent.Length; i++)
                {
                    Check(parent[i] == -1 ? chance[i] == 0 :
                        parent[i] >= 0 && parent[i] < parent.Length && parent[parent[i]] == -1 && chance[i] is >= 1 and <= 100,
                        xml.Required("id") + " の内外層");
                    if (a.Parts![i] is BodySlot.Head or BodySlot.Neck or BodySlot.LeftEye or BodySlot.RightEye)
                        Check(parent[i] == -1, "頭・首・目の外層");
                    if (a.Parts[i] == BodySlot.Brain) Check(parent[i] == 0, "頭の内側に脳");
                    if (a.Parts[i] is BodySlot.Heart or BodySlot.Liver or BodySlot.LeftKidney or BodySlot.RightKidney)
                        Check(parent[i] == 1, "胴の内側に臓器");
                }
            }
        }

        var template = bodies.Elements("Body").Single(b => b.Required("id") == "biped");
        static XElement Part(XElement b, string name) => b.Elements("Part").Single(p => p.Required("slot") == name);
        var custom = new XElement(template);
        Part(custom, "Brain").SetAttributeValue("chance", 100);
        custom.ReplaceNodes(custom.Elements().Reverse().ToArray());
        BodyDefinition.Read(custom).Build(a, 25, false);
        Check(a.PartChances![a.BrainSlot] == 100 && a.PartParents![a.BrainSlot] == 0, "XMLの順序と内層の確率");
        Check(a.NeckSlot >= 6 && a.Parts![a.NeckSlot] == BodySlot.Neck && a.PartParents![a.NeckSlot] == -1,
            "XMLの順序にかかわらず首を参照");

        void Reject(string slot, string? inside, int? chance)
        {
            var copy = new XElement(template);
            Part(copy, slot).SetAttributeValue("inside", inside);
            Part(copy, slot).SetAttributeValue("chance", chance);
            try { BodyDefinition.Read(copy); }
            catch (InvalidDataException) { return; }
            throw new InvalidOperationException($"内層の不正な指定を受理 {slot} / {inside} / {chance}");
        }
        Reject("Brain", null, 12);
        Reject("Brain", "Head", null);
        Reject("Brain", "Head", 0);
        Reject("Brain", "Head", 101);
        Reject("Brain", "Tail", 12);
        Reject("Brain", "Brain", 12);
        Reject("Brain", "Heart", 12);
        Reject("Heart", "LeftWing", 8);
        Reject("Core", "Head", 8);
    }
}
