using System.Xml.Linq;

namespace Resanagia;

internal static class CombatExtensionChecks
{
    static void Check(bool ok, string why)
    {
        if (!ok) throw new InvalidOperationException("戦闘拡張 / " + why);
    }

    static XElement Copy(string name) => new(XmlData.Root(name + ".xml", name));

    public static void Run()
    {
        // Exercise the XML parsers and live combat with temporary records. Never write to the installed packs.
        var g = AnatomyChecks.Field();
        g.Minute = 12 * 60;
        var p = g.Player;
        var foe = new Actor { Id = g.Id(), X = 202, Y = 200, Role = Role.Monster, Wits = Intellect.高い,
            Hostile = true, Skills = ["月の声"], Mp = 2 };
        g.Actors.Add(foe);
        var items = (IDictionary<string, ItemDef>)ItemDefinitions.All;
        try
        {
            var elements = Copy("Elements");
            elements.Add(XElement.Parse("""<Element name="音波" wound="振動傷"><Attack name="音波"/></Element>"""));
            ElementData.Index(elements);
            ElementData.Load(elements);
            CombatRules.Load(XElement.Parse("""
                <CombatRules>
                  <Rule id="testAim" stat="Aim" ranged="false" add="10" percent="150"/>
                  <Rule id="testWard" stat="Resistance" element="音波" add="20"/>
                </CombatRules>
                """));
            Check(CombatRules.Modify(g, new(foe, p, null, null, 1, "物理"), CombatStat.Aim, 30) == 60, "命中補正");
            int hp = p.Hp[1];
            Sim.ElementHit(g, foe, p, 1, 4, "音波", "音波");
            Check(p.Hp[1] == hp, "追加属性の防御");
            CombatRules.Load(new("CombatRules"));
            Sim.ElementHit(g, foe, p, 1, 4, "音波", "音波");
            Check(p.Hp[1] < hp, "追加属性の攻撃");

            var skills = Copy("EnemySkills");
            skills.Add(XElement.Parse("""
                <Skill id="月の声" range="3" windup="1" cost="2" cooldownMin="2" cooldownMax="2" effect="Mana"/>
                """));
            EnemySkills.Load(skills);
            NpcActions.Load(XElement.Parse("""
                <NpcActions><Choice id="testSing" combat="true" action="Skill" range="2" role="Monster" score="30"/></NpcActions>
                """));
            p.Mp = 0;
            Check(!NpcActions.Act(g, foe, null) && NpcActions.Act(g, foe, p) && foe.Mp == 2 &&
                foe.ChargingSkill?.Remaining == 1, "戦闘条件と準備");
            Check(EnemySkills.Resume(g, foe, foe.ChargingSkill!) && foe.Mp == 0 && p.Mp > 0 &&
                foe.Cooldown == 2 && foe.ChargingSkill == null, "敵技の発動と再使用時間");

            var traps = Copy("Traps");
            foreach (var trap in traps.Elements()) trap.SetAttributeValue("weight", 0);
            traps.Add(XElement.Parse("""
                <Trap id="moonMark" name="月印" info="魔力を得る" placement="Box" maxZ="-2" weight="1" effect="Mana"/>
                """));
            TrapDefinitions.Load(traps);
            Check(TrapDefinitions.Roll(0, -2, TrapDefinitions.Placement.Floor) == null &&
                TrapDefinitions.Roll(0, -1, TrapDefinitions.Placement.Box) == null, "罠の配置制約");
            p.Mp = 0;
            Sim.FireTrap(g, p, TrapDefinitions.Roll(0, -2, TrapDefinitions.Placement.Box)!);
            Check(p.Mp > 0, "追加の箱罠");

            SpawnRules.Load(XElement.Parse("""
                <Spawns defaultWeight="0" caveGuardians="6" floorsPerTier="4">
                  <Spawn id="testPack" monster="スライム" start="21" end="5" pack="3" limit="2" weight="1"/>
                </Spawns>
                """));
            int Group() => SpawnRules.Pick(g, g.Sites[0], 200, 201, -2, 1).Count;
            Check(Group() == 0, "昼間は出現しない");
            g.Minute = 23 * 60;
            Check(Group() == 2, "夜の群れと個体数上限");

            var shapes = Copy("SpellShapes");
            shapes.Add(XElement.Parse("""
                <Shape id="十字" form="発射物" minRadius="1" maxRadius="1" minRange="4" maxRange="6" area="Cross" delay="3" school="火矢" liquid="water" weight="4"/>
                """));
            SpellShapes.Load(shapes);
            items.Add("testMoonBook", items["fireBook"] with { Id = "testMoonBook", Effect = "月の十字" });
            items.Add("testMoonVial", items["healing"] with { Id = "testMoonVial", Effect = "月の雫" });
            FixedFormulas.Index(XElement.Parse("""
                <FixedFormulas>
                  <Formula id="月の十字" spell="true" shape="十字" workshop="true"><Dose effect="Poison" power="4"/></Formula>
                  <Formula id="月の雫" shape="塗布"><Dose effect="Mana" power="6"/></Formula>
                </FixedFormulas>
                """));
            items.Add("testSimple", items["healing"] with { Id = "testSimple", Effect = "Heal" });
            FixedFormulas.SimplePotion(XElement.Parse("""<Potion effect="Heal" power="6"/>"""), "Heal");
            FixedFormulas.Load();
            Check(ItemDefinitions.Supply(g, "testSimple").Formula?.Effects[0].Effect == Essence.Heal, "単一効能の参照");
            var f = Discipline.Spell(g, "月の十字")!;
            Check(FixedFormulas.Stock(f.Name, Kind.Book) && !FixedFormulas.Stock(f.Name, Kind.Scroll) &&
                !FixedFormulas.Stock("月の雫", Kind.Potion), "登録媒体別の流通");
            var profile = SpellShapes.Find(shapes, "十字", true);
            Arcana.Study(p, f);
            Check(p.Schools![f.Name].Basis == "火矢" && profile.Chance(f with { LiquidId = "water" }) == 4 &&
                profile.Chance(f with { LiquidId = "sea" }) == 0, "形態の流派と触媒");
            var aim = Arcana.Trace(g, p, f, foe.X, foe.Y);
            Check(aim.Cells.Contains((202, 201)) && !aim.Cells.Contains((203, 201)) && SpellShapes.Delay(f) == 3 &&
                ItemDefinitions.Supply(g, "testMoonBook").Formula?.Profile == "十字", "固定書の十字範囲");
            var vial = ItemDefinitions.Supply(g, "testMoonVial");
            p.Mp = 0;
            Discipline.Apply(g, p, vial.Formula!, 0);
            Check(p.Mp > 0, "固定薬の服用");
            var arrow = Arrows.Make(g, 0);
            p.Bag.AddRange([arrow, vial]);
            Check(Arrows.Coat(g, arrow, vial) && arrow.Formula?.Effects[0].Effect == Essence.Mana, "固定薬から矢への転写");
        }
        finally
        {
            items.Remove("testSimple");
            items.Remove("testMoonBook");
            items.Remove("testMoonVial");
            ElementData.Index();
            ElementData.Load();
            FixedFormulas.Index(Copy("FixedFormulas"));
            SpellShapes.Load(Copy("SpellShapes"));
            CombatExtensions.Load();
        }
    }
}
