using System.Xml.Linq;

namespace Resanagia;

internal static class SkillChecks
{
    static void Check(bool value, string message)
    {
        if (!value) throw new InvalidOperationException("技能 / " + message);
    }

    public static void Run()
    {
        foreach (var race in CreatureDefinitions.Playable)
        {
            var aptitudes = SkillDefinitions.All.Select(s => s.For(race.Type.Name)).ToList();
            Check(aptitudes.Any(a => a.Start > 1 && a.Rate > 100) && aptitudes.Any(a => a.Rate < 100),
                $"{race.Type.Name} の得意・不得意");
        }
        Check(Enum.GetValues<Talent>().All(t => SkillDefinitions.Action(t).Id == t.ToString())
            && ItemDefinitions.All.Values.Where(w => w.Kind == Kind.Weapon).All(w => SkillDefinitions.Weapon(w.Id) != null)
            && Guilds.Spells.Concat(ElementData.Attacks.Keys).All(s => SkillDefinitions.Spell(s).Id == s), "技能の対応");

        var g = new Game();
        var elf = g.Player;
        elf.Species = "エルフ";
        var dwarf = new Actor { Species = "ドワーフ" };
        Check(Society.WeaponLevel(elf, "bow") == 4 && Society.WeaponLevel(dwarf, "bow") == 1 &&
            Talents.Level(elf, Talent.防具鍛冶) == 1 && Talents.Level(dwarf, Talent.防具鍛冶) == 4 &&
            Talents.SpellLevel(elf, "治癒") == 3 && Talents.Power(elf, "治癒", 1) > Talents.Power(dwarf, "治癒", 1),
            "初期技能と魔法の効果");
        var child = new Actor
        {
            Species = "エルフ",
            Parents = new(1, "", 2, "", new() { ["エルフ"] = 0.5, ["ドワーフ"] = 0.5 }, "")
        };
        Check(SkillDefinitions.Weapon("bow")!.For(child) == new Aptitude(3, 115) &&
            SkillDefinitions.Action(Talent.防具鍛冶).For(child) == new Aptitude(3, 113), "血統ごとの加重平均と四捨五入");

        elf.Lessons.AddRange([new("bow", 5), new("bow", 10)]);
        var bow = new Item { BaseId = "bow", Kind = Kind.Weapon };
        Society.Practice(g, elf, bow);
        Check(elf.WeaponUses["bow"] == 4 && elf.SkillFractions!["Weapon:bow"] == 50,
            "得意な弓の指導を二重に受けると一射で 4.5 点");
        g.Turn = 10;
        Society.Practice(g, elf, bow);
        Check(Society.WeaponLevel(elf, "bow") == 5 && elf.WeaponUses["bow"] == 6 &&
            !elf.SkillFractions!.ContainsKey("Weapon:bow"), "指導の期限と繰り上げ");
        for (int i = 0; i < 5; i++) Talents.TrainSpell(g, elf, "治癒");
        Check(Talents.SpellLevel(elf, "治癒") == 4 && elf.SpellUses["治癒"] == 7 && elf.SpellUses.Count == 1,
            "同じ術を 5 回練習して 7 点");
        for (int i = 0; i < 4; i++) Talents.Train(g, dwarf, Talent.武器鍛冶);
        Check(Talents.Level(dwarf, Talent.武器鍛冶) == 5 && Talents.Level(dwarf, Talent.防具鍛冶) == 4,
            "NPC も技能ごとに練習する");

        SaveAndResume(g);
        CustomSkills();
    }

    static void SaveAndResume(Game g)
    {
        string path = Path.Combine(Path.GetTempPath(), $"resanagia-skills-{Guid.NewGuid():N}.lor");
        try
        {
            g.Player.X = g.Player.Y = 30;
            g.Sites.Add(new Site { Id = g.Id(), X = 30, Y = 30, Kind = SiteKind.Village });
            Talents.Train(g, g.Player, Talent.防具鍛冶);
            Check(g.Player.SkillFractions!["Action:防具鍛冶"] == 75, "不得意な技能に端数のみ加算");
            var store = new Store(path);
            store.Save(g);
            var restored = store.Load();
            for (int i = 0; i < 7; i++) Talents.Train(restored, restored.Player, Talent.防具鍛冶);
            Check(Talents.Level(restored.Player, Talent.防具鍛冶) == 2 &&
                Talents.Points(restored.Player, Talent.防具鍛冶) == 6 &&
                !restored.Player.SkillFractions!.ContainsKey("Action:防具鍛冶"), "再開後も 0.75 × 8 で 6 点");
        }
        finally { File.Delete(path); File.Delete(path + ".tmp"); }
    }

    static void CustomSkills()
    {
        var root = XmlData.Root("Skills.xml", "Skills");
        try
        {
            root.Add(XElement.Parse("""<Technique id="tasting" name="味見" source="Action:料理" stat="知力" reward="12" points="3" rate="150" />"""));
            var cooking = root.Elements("Action").Single(s => (string?)s.Attribute("id") == "料理");
            cooking.SetAttributeValue("start", "99");
            SkillDefinitions.Load(root);
            var g = new Game();
            var extra = SkillDefinitions.All.Single(s => s.Key == "Technique:tasting");
            Talents.Train(g, g.Player, Talent.料理);
            Talents.Train(g, g.Player, Talent.料理);
            Check(Talents.Level(g.Player, Talent.料理) == 99 && extra.Level(g.Player) == 2 &&
                Stats.Xp(g.Player, Stat.知力) == 12, "XML 追加の技能は親技能が最高でも独立して成長");
            for (int i = 0; i < 240; i++) Talents.Train(g, g.Player, Talent.料理);
            Check(extra.Level(g.Player) == 99 && extra.Points(g.Player) == 98 * 3, "派生技能の上限");
            cooking.SetAttributeValue("rate", "0");
            try { SkillDefinitions.Load(root); }
            catch (InvalidDataException) { return; }
            throw new InvalidOperationException("技能 / 経験倍率が 0 の定義を拒否する");
        }
        finally { SkillDefinitions.Load(); }
    }
}
