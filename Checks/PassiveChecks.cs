namespace Resanagia;

internal static class PassiveChecks
{
    static void Check(bool ok, string message)
    {
        if (!ok) throw new InvalidOperationException("先天能力 / " + message);
    }

    static (Game, Actor) Room()
    {
        Game g = new() { Seed = 134, State = 412, Year = 501 };
        g.Sites.Add(new() { Id = g.Id(), X = 40, Y = 40, Kind = SiteKind.Ruin });
        var p = g.Player;
        (p.X, p.Y, p.Id, p.Species, p.Name) = (40, 40, g.Id(), "人間", "旅人");
        for (int x = 34; x <= 48; x++)
            for (int y = 34; y <= 48; y++) g.Surface[Game.Index(x, y, 0)] = new Tile { Terrain = Terrain.Floor };
        var a = new Actor { Id = g.Id(), X = 41, Y = 40, Species = "ゴブリン", Name = "検査役", Role = Role.Monster, Hostile = true };
        g.Actors.Add(a);
        return (g, a);
    }

    public static void Run()
    {
        var all = Passives.All.ToArray();
        Check(all.Length >= 201 && all.DistinctBy(p => p.Name).Count() == all.Length, "固有名と定義数");
        foreach (var p in all) Check(Passives.Text(p).Length > 0, p.Id + "の説明");
        Check(Passives.Of("HeadOnly") is { Kind: PassiveKind.Special, Random: false }, "不死の骸は固定種専用");
        var revenants = CreatureDefinitions.Monsters.Where(m => m.Passives.Contains("HeadOnly")).ToArray();
        Check(revenants.Select(m => m.Name).ToHashSet().SetEquals(
            ["ゾンビ", "ドロウンド", "屍兵", "グール", "骸骨", "スケルトンの弓兵", "スケルトンの騎士", "ミイラ", "リッチ"]),
            "実体のある死者に不死の骸を付与");
        Check(revenants.All(m => !m.HasVitality && m.Passives.Contains("Undead") &&
            m.Body.Slots.Contains(BodySlot.Head) && m.Body.Slots.Contains(BodySlot.Neck) &&
            !m.Body.Slots.Contains(BodySlot.Heart) && !m.Body.Slots.Contains(BodySlot.Brain)),
            "死者の体型と反転治癒");
        Check(revenants.Where(m => m.Body.Armed).Select(m => m.Name).ToHashSet()
            .SetEquals(["スケルトンの弓兵", "スケルトンの騎士"]),
            "スケルトンの弓兵と騎士は武具を保持");
        Check(CreatureDefinitions.Monsters.SelectMany(m => m.Passives).Distinct().Count() == all.Length, "全能力が固定モンスターに割り当て済み");
        var (g, a) = Room();
        for (int i = 1; i <= 300; i++)
        {
            var first = new Actor { Id = i, Role = Role.Beast };
            var second = new Actor { Id = i, Role = Role.Beast };
            Passives.Roll(g, first); Passives.Roll(g, second);
            Check(first.Passives.Count <= 3 && first.Passives.All(k => Passives.Of(k).Random) &&
                first.Passives.SetEquals(second.Passives), "上限、固定専用の除外、乱数の再現性");
        }
        // Deliberately give a fixed-only ability a 100% chance. The flag wins.
        var xml = XmlData.Root("Passives.xml", "Passives");
        try
        {
            foreach (var e in xml.Elements())
            {
                string id = e.Required("id");
                e.SetAttributeValue("chance", id switch { "Invisible" or "Regenerate" => 100, "DuelGuard" => 50, _ => 0 });
                e.SetAttributeValue("random", id != "Invisible");
                if (id == "Venom" || id == "Thorns") e.SetAttributeValue("proc", 100);
            }
            Passives.Load(xml);
            int observed = 0;
            for (int i = 0; i < 1000; i++)
            {
                var b = new Actor { Id = i, Role = Role.Demon };
                Passives.Roll(g, b);
                Check(b.Passives.Contains("Regenerate") && !b.Passives.Contains("Invisible") &&
                    b.Passives.All(id => id is "DuelGuard" or "Regenerate"), "付与率0・100、random=false");
                if (b.Passives.Contains("DuelGuard")) observed++;
            }
            Check(observed is >= 430 and <= 570, "付与率50");
            g.Player.Passives = ["Venom"];
            g.Player.Precision = 200;
            a.Passives = ["Thorns"];
            Sim.Attack(g, a);
            Check(a.Poison == 3 && g.Player.Hp[1] == 37, "攻撃と反撃の連動");
        }
        finally { Passives.Load(); }
        ResistAndReflect();
        Persistence();
    }

    static void ResistAndReflect()
    {
        var (g, a) = Room();
        var p = g.Player;
        a.Passives = ["Reflect"];
        p.Passives = ["Reflect"];
        a.Wits = Intellect.高い;
        Check(Tactics.SharedScore(g, a, p, "効能・Confuse", Essence.Confuse) == 0, "反射する相手への魔法を避ける");
        Flora.Apply(g, a, Essence.Confuse, 7, p, true);
        Check(a.Confusion == 0 && p.Confusion == 7 && !g.Reflecting, "二重反射しない");
        Sim.ElementHit(g, p, a, 1, 5, "火炎", "魔法", true);
        Check(p.Hp[1] == 35 && a.Hp[1] == 40, "属性魔法の反射");
        p.Innate["魔法"] = 20;
        Flora.Apply(g, a, Essence.Poison, 9, p, true);
        Check(a.Poison == 0 && p.Poison == 0, "反射先の魔法耐性");
        Flora.Apply(g, a, Essence.Poison, 5, p, false);
        Check(a.Poison == 5 && p.Poison == 0, "非魔法は反射しない");
        a.Passives = ["Manavore"]; a.Mp = 0;
        Flora.Apply(g, a, Essence.Cut, 6, p, true);
        Check(a.Mp == 6 && a.Hp[1] == 40, "魔力捕食");
        a.Passives = ["Deathless", "ClearBlood", "Bloodless", "FrostWard", "FateWard"];
        a.Poison = 0;
        Flora.Apply(g, a, Essence.InstantDeath, 7, p, true);
        Flora.Apply(g, a, Essence.DeathClock, 7, p, true);
        Sim.AddPoison(a, 18, p);
        Sim.BodyHit(g, p, a, 2, 7, "刃", "切傷");
        Sim.BodyHit(g, p, a, 4, 4, "氷", "凍傷");
        Check(a.Alive && a.BodyClock == null && a.Poison == 0 && !a.Wounds.Any(w => w.Bleeding || w.Permanent), "即死・宣告・毒・出血・凍傷の無効化");
        a.Passives = ["Regenerate", "Undead"];
        a.Skills = ["治癒の歌"];
        a.Hp[0] = 1;
        Check(Tactics.BestSkill(g, a, p) == null, "回復が害になる場合は治癒の歌を避ける");
        g.Turn = 6;
        Passives.Tick(g, a);
        Check(a.Hp[2] == 14 && a.Hp[4] == 22, "不死者の自然再生");
        Flora.Apply(g, a, Essence.Heal, 5, p, true);
        Check(a.Hp[1] == 35 && a.Wounds.Last().InflictedBy == p.Id, "回復の反転と責任");
        Flora.Apply(g, a, Essence.InstantHeal, 10, p);
        Check(!a.Alive && a.Dead, "反転による死亡処理");
        (g, a) = Room(); p = g.Player;
        a.Passives = ["Rage", "Muscle", "FireBorn", "FastMind"];
        a.Hp[1] = 10; a.Mp = 0;
        int attack = 3, armor = 0;
        Passives.ModifyAttack(g, a, p, null, false, false, false, 1, ref attack, ref armor);
        Check(attack == 7 && Stats.Value(a, Stat.筋力) == 14 && Sim.Resistance(a, 1, "火炎") == 12, "戦闘条件、能力値と耐性");
        g.Turn = 3; Passives.Tick(g, a);
        Check(a.Mp == 1, "魔力循環");
        a.Passives = ["Sprint", "Scourge"]; a.Hp[1] = 40;
        Sim.BodyHit(g, p, a, 1, 30, "瀕死テスト");
        Check(a.BodyClock?.Haste > 0, "危機に加速");
        p.Passives = ["SoulGem"]; p.Mp = 0;
        Sim.BodyHit(g, p, a, 1, 10, "討伐テスト");
        Check(!a.Alive && p.Mp > 0 && p.HiddenPoison > 0, "討伐時と死亡時");
    }

    static void Persistence()
    {
        var (g, a) = Room();
        a.Passives = ["SpareHeart", "SecondWind"];
        Sim.BodyHit(g, g.Player, a, 1, 60, "致命傷");
        Check(a.Hp[1] == 1 && a.Alive && a.HeartSpent && a.WindSpent && !a.Unconscious, "二つの一度限りの救命");
        var store = new Store(Path.Combine(Path.GetTempPath(), $"lor-passives-{Guid.NewGuid():N}.lor"));
        try
        {
            store.Save(g);
            var loaded = store.Load();
            var b = loaded.Actors.Single();
            Check(b.HeartSpent && b.WindSpent && b.Passives.SetEquals(a.Passives), "能力と使用状態の保存");
            Sim.BodyHit(loaded, loaded.Player, b, 1, 1, "再度の致命傷");
            Check(b.Dead, "再読み込みで二度発動しない");
        }
        finally { File.Delete(store.FilePath); }
    }
}
