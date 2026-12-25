namespace Resanagia;

internal static class VitalityChecks
{
    static void Check(bool pass, string requirement)
    {
        if (!pass) throw new InvalidOperationException("全体HP / " + requirement);
    }

    static Game Field()
    {
        var g = new Game { Seed = 2027 };
        g.Player.Id = g.Id();
        g.Sites.Add(new Site { Id = g.Id(), Kind = SiteKind.Town, X = 200, Y = 200 });
        g.Player.X = g.Player.Y = 200;
        for (int y = 196; y <= 204; y++)
            for (int x = 196; x <= 204; x++)
                g.Surface[Game.Index(x, y, 0)] = new Tile { Terrain = Terrain.Floor };
        return g;
    }

    static void Hit(Game g, Actor a, int slot, int damage) =>
        Sim.ElementHit(g, null, a, slot, damage, "物理", "打撃");

    public static void Run()
    {
        var g = Field();
        var p = g.Player;
        Check(p.VitalHp == 65 && p.MaxVitalHp == 65 && p.WakeHp == 33, "頭・胴を合算し復帰点は切り上げ");
        Hit(g, p, 2, 5);
        Check(p.VitalHp == 60 && p.Hp[2] == 15, "四肢は等倍");
        p.Innate["物理"] = 10;
        Hit(g, p, 0, 40);
        Check(p.Hp[0] == 5 && p.VitalHp == 20 && !p.Unconscious, "防御後に頭への実損を倍にする");
        p.Innate.Clear();
        Hit(g, p, 1, 10);
        Check(p.VitalHp == 0 && p.Hp[1] == 30 && p.Alive && p.Unconscious &&
            Sim.Evasion(p) == 0 && !Sim.Move(g, 1, 0), "胴は倍、0 で生存したまま気絶・回避と移動を停止");
        var potion = new Item { Id = g.Id(), Kind = Kind.Potion, Effect = "治癒", Power = 20, Identified = true };
        p.Bag.Add(potion);
        Check(!Society.Use(g, potion) && p.Bag.Contains(potion) && p.VitalHp == 0, "気絶中は薬を自分で使用できない");
        Sim.Heal(p, 16);
        Check(p.VitalHp == 32 && p.Unconscious, "半分未満では復帰できない");
        string path = Path.Combine(Path.GetTempPath(), $"vitality-{Guid.NewGuid():N}.lor");
        try
        {
            var store = new Store(path);
            store.Save(g);
            var resumed = store.Load();
            Check(resumed.Player.VitalHp == 32 && resumed.Player.Unconscious, "回復途上での保存・再開");
            Sim.Tick(resumed);
            Check(resumed.Player.VitalHp >= resumed.Player.WakeHp && !resumed.Player.Unconscious &&
                Sim.Move(resumed, 1, 0), "代謝で意識が戻り移動できる");
        }
        finally { File.Delete(path); File.Delete(path + ".tmp"); }

        Hit(g, p, 3, 200);
        Check(p.VitalHp == 12 && p.Hp[3] == 0 && p.Unconscious, "再受傷も部位の残量まで");
        Hit(g, p, 4, 15);
        Check(p.VitalHp == -3 && p.Unconscious, "負数と重複する気絶");
        p.CareSlot = 4;
        Sim.Heal(p, 18);
        Check(p.VitalHp == 33 && !p.Unconscious, "治療でちょうど復帰点に達する");
        Stats.Mutate(p, Stat.耐久, 1);
        Check(p.VitalHp == 36 && p.MaxVitalHp == 68 && p.WakeHp == 34, "耐久上昇でも損失を維持");
        Sim.NaturalHeal(p);
        Check(p.VitalHp == 38, "自然治癒に連動");
        foreach (int slot in new[] { 0, 1 })
        {
            var lethal = Field();
            Hit(lethal, lethal.Player, slot, lethal.Player.MaxHp[slot]);
            Check(!lethal.Player.Alive && lethal.Player.Dead && !lethal.Player.Unconscious,
                "致命部位は気絶よりも即死が優先");
        }

        g = Field();
        var person = new Actor { Id = g.Id(), Role = Role.Resident, Age = "26", X = 201, Y = 200, Regen = -100 };
        g.Actors.Add(person);
        Flora.Apply(g, person, Essence.Sleep, 6);
        Check(person.Unconscious && person.VitalHp == -6 && person.Hp.SequenceEqual(person.MaxHp) &&
            !Society.Talk(g, person) && Detention.Capture(g, person), "昏睡は部位を壊さず全体HPを減らす");
        Check(Detention.Release(g, person) && person.Unconscious, "解放で全体HPは戻らない");
        person.Z = -2;
        g.Levels[Game.Index(person.X, person.Y, person.Z)] = new Tile { Terrain = Terrain.Floor };
        for (int i = 0; i < 9; i++) Sim.Tick(g);
        Check(person.Unconscious && person.VitalHp == 30, "別階の意識回復と閾値");
        Sim.Tick(g);
        Check(!person.Unconscious && person.VitalHp >= person.WakeHp, "再生力ゼロでも気絶から復帰");

        var creatures = new Game { Seed = 328 };
        var dragon = Sim.Create(creatures, CreatureDefinitions.Special[Role.Boss], 1, 1);
        var slime = Sim.Create(creatures, CreatureDefinitions.Monsters.Single(m => m.Name == "スライム"), 2, 1);
        foreach (var creature in new[] { dragon, slime })
        {
            int before = creature.Hp[1];
            Hit(creatures, creature, 1, 1);
            Flora.Apply(creatures, creature, Essence.Sleep, 9);
            Check(!creature.HasVitality && creature.Hp[1] < before && creature.MaxVitalHp == 0 &&
                creature.VitalLoss == 0 && !creature.Unconscious && !Sim.Immobilized(creature), creature.Name + "の気絶無効");
        }
        foreach (var role in new[] { Role.Beast, Role.Demon, Role.Giant })
        {
            var generated = Enumerable.Range(0, 48).Select(i => Sim.Create(creatures,
                CreatureDefinitions.Special[role], 3 + i, (int)role)).ToArray();
            Check(generated.Any(a => !a.HasVitality) && generated.Any(a => a.HasVitality && a.VitalHp > 0),
                role + " のランダムな全体HP有無");
        }
        // Check both scales: an entire morphology can be exempt, and two
        // creatures with the same morphology can have different outcomes.
        bool exemptForm = false, mixedForm = false;
        var forms = CreatureDefinitions.Mutations.Forms;
        for (int seed = 1; seed <= 20 && !(exemptForm && mixedForm); seed++)
        {
            var world = new Game { Seed = seed };
            for (int n = 0; n < 128; n++)
                Sim.Create(world, CreatureDefinitions.Special[Role.Beast], 300 + n, 300);
            foreach (string form in forms)
            {
                var group = world.Actors.Where(a => a.Description.StartsWith(form, StringComparison.Ordinal)).ToList();
                if (group.Count < 10) continue;
                exemptForm |= group.All(a => !a.HasVitality);
                mixedForm |= group.Any(a => a.HasVitality) && group.Any(a => !a.HasVitality);
            }
        }
        Check(exemptForm && mixedForm, "形態全体の例外と、同じ形態内の個体差");
    }
}
