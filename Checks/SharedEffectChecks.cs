using System.Text.Json;

namespace Resanagia;

internal static class SharedEffectChecks
{
    static void Check(bool ok, string message)
    {
        if (!ok) throw new InvalidOperationException("共通効能 / " + message);
    }

    static void Catalog()
    {
        var ids = new HashSet<Essence>();
        var rates = new HashSet<int>();
        foreach (string file in new[] { "Effects.xml", "BodyEffects.xml", "ExtraEffects.xml" })
            foreach (var row in XmlData.Root(file, "Effects").Elements("Effect"))
            {
                var id = row.Choice<Essence>("id");
                int rate = row.Number("pool", 0, 100);
                rates.Add(rate);
                var expected = new EffectDefinition(id, row.Required("name"), row.Required("element"), row.Flag("harmful"),
                    row.Number("risk", 1, 5), rate, row.Required("description"));
                Check(ids.Add(id) && SharedEffects.Of(id) == expected && ElementData.Names.Contains(expected.Element) &&
                    Flora.Label(id) == expected.Name && Discipline.Harmful(id) == expected.Harmful, $"{file} の定義 {id}");
                string skill = $"効能・{id}";
                Check(SharedEffects.Skill(skill, out var trait) && trait == id && SharedEffects.SkillName(skill) == expected.Name,
                    $"{id} の生物技能と表示名");
                Check(Enumerable.Range(0, 100).Count(roll => SharedEffects.Admitted(id, roll)) == rate &&
                    SharedEffects.Admitted(id, rate - 1) && !SharedEffects.Admitted(id, rate), $"{id} の抽選境界 {rate}%");
            }
        Check(ids.SetEquals(Enum.GetValues<Essence>()) && ids.SetEquals(SharedEffects.Pool) &&
            ids.Count == SharedEffects.Pool.Length && ids.Count(id => id >= Essence.Pillar) >= 160, "全効能の共通候補、追加 160 種");
        Check(rates.SetEquals([30, 60, 100]), "抽選率の三段階");
        Check(!SharedEffects.Skill("火矢", out _) && !SharedEffects.Skill("効能・未定義", out _) && !SharedEffects.Skill("効能・0", out _), "固有技と未定義名は独立");
    }

    static void Selection()
    {
        var rng = new Random(2197);
        Check(SharedEffects.Draw(rng, []) == null, "空の候補群では選ばない");
        foreach (int rate in new[] { 30, 60, 100 })
        {
            var only = SharedEffects.Pool.First(id => SharedEffects.Of(id).Pool == rate);
            // A rejected candidate may leave a category empty. It is never
            // replaced by a random, unrelated effect from the complete pool.
            int accepted = 0;
            for (int i = 0; i < 2000; i++)
                if (SharedEffects.Draw(rng, [only]) is { } pick)
                {
                    Check(pick == only, "候補外の効能に入れ替わらない");
                    accepted++;
                }
            Check(rate == 100 ? accepted == 2000 : Math.Abs(accepted - rate * 20) <= 100, $"単独候補の採用率 {rate}%");
        }
        var restricted = new Random(936);
        var full = new Random(936);
        var good = SharedEffects.Pool.Where(e => !Discipline.Harmful(e)).ToArray();
        var seen = new HashSet<Essence>();
        for (int i = 0; i < 500; i++)
        {
            var chosen = SharedEffects.Draw(restricted, good);
            Check(chosen != null && good.Contains(chosen.Value), "有益な効能だけから選出");
            seen.Add(SharedEffects.Pick(full));
        }
        Check(seen.Any(e => e <= Essence.Drowsy) && seen.Any(e => e >= Essence.Pillar) &&
            seen.Any(e => e >= Essence.ShatterGear), "全体抽選で旧効能・地形・身体の効能が出る");
        Check(restricted.Next() == full.Next(), "候補数の調整は世界生成側の乱数列をずらさない");
        string[] skills = ["火矢", "吸血", "効能・InstantDeath"];
        string[] learned = ["吸血"];
        int instant = 0;
        for (int i = 0; i < 4000; i++)
        {
            var pick = SharedEffects.PickSkill(rng, skills, learned);
            Check(pick != "吸血", "習得済みの技を候補から除く");
            if (pick == "効能・InstantDeath") instant++;
        }
        var expected = SharedEffects.Of(Essence.InstantDeath).Pool * 20;
        Check(Math.Abs(instant - expected) < 140, "固有技と混ぜたときの即死の選出率");
    }

    static Game Room()
    {
        var g = new Game { Seed = 9281, State = 321 };
        var p = g.Player;
        p.X = p.Y = 32;
        p.Species = "人間";
        p.Name = "旅人";
        p.Id = g.Id();
        p.Hunger = 60;
        p.Mp = 11;
        p.Hp[2] -= 3;
        g.Actors.Add(new Actor { Id = g.Id(), Species = "狼", Name = "狼", Role = Role.Animal, Hostile = true, X = 31, Y = 32 });
        for (int x = 26; x <= 38; x++)
            for (int y = 26; y <= 38; y++)
                g.Surface[Game.Index(x, y, 0)] = new() { Terrain = Terrain.Floor, Biome = Biome.Grass };
        return g;
    }

    static Plant Herb(params Dose[] reactions) =>
        new Plant("test-herb", "青花", "薬草", [Biome.Grass], -10, 35, 1, 1, reactions[0].Effect, 4, 1, 1, false, true)
        { Reactions = reactions };

    static Formula Formula(bool spell, params Dose[] doses) =>
        new("test-dose", "青花の雫", 1, 0, "", "", doses, "", spell, true, 4, 5, 0);

    static readonly JsonSerializerOptions Capture = new() { IncludeFields = true, IgnoreReadOnlyProperties = true };

    // Compare changes to actors, belongings, fields and deferred reactions,
    // excluding source-specific messages and the room's unchanged tile grid.
    static byte[] Result(Essence id, Action<Game, Actor, Dose> apply)
    {
        var g = Room();
        var d = new Dose(id, 4, 100) { Seed = SharedEffects.Seed(g, "共通検査", (int)id) };
        apply(g, g.Player, d);
        Check(g.ReactionDepth == 0, $"{id} の連鎖処理後に深さが戻る");
        return JsonSerializer.SerializeToUtf8Bytes(new object[]
        {
            g.Player, g.Actors, g.Ground, g.Fields, g.Echoes, g.Clouds, g.Campfires, g.Payloads, g.State, g.EffectState
        }, Capture);
    }

    static void Routes(Essence id)
    {
        byte[] normal = Result(id, (g, p, d) => Flora.Apply(g, p, id, d.Power, p, false, d.Seed));
        byte[] magic = Result(id, (g, p, d) => Flora.Apply(g, p, id, d.Power, p, true, d.Seed));
        void Compare(string route, byte[] direct, Action<Game, Actor, Dose> apply) =>
            Check(Result(id, apply).AsSpan().SequenceEqual(direct), $"{id} は {route} と直接適用で同じ結果");
        Compare("植物への接触", normal, (g, p, d) =>
            Flora.Touch(g, p, Herb(d with { Method = Delivery.分泌液 }), p));
        Compare("胞子の吸入", normal, (g, p, d) =>
            Flora.Spores(g, p, Herb(d with { Method = Delivery.胞子, When = Trigger.吸入 }), p));
        Compare("飲用", normal, (g, p, d) =>
            Discipline.Apply(g, p, Formula(false, d with { Method = Delivery.薬液, When = Trigger.体内 }), 0));
        Compare("塗布した矢", normal, (g, p, d) =>
            Discipline.Apply(g, p, Formula(false, d with { Method = Delivery.薬液, When = Trigger.体内 }), 0, p));
        Compare("魔法", magic, (g, p, d) =>
            Discipline.Apply(g, p, Formula(true, d with { Method = Delivery.魔力波, When = Trigger.体内, Power = 2 }), 2, p));
        Compare("魔法の範囲内に滞在", magic, (g, p, d) =>
            Check(Exposure.Apply(g, p, d with { Method = Delivery.霧, When = Trigger.滞在 }, Encounter.Stay,
                source: p, magic: true), $"{id} の滞在発動"));
    }

    static void Conditions()
    {
        var g = Room();
        var p = g.Player;
        var enemy = g.Actors.Single();
        var light = new Dose(Essence.Light, 3, 100, Delivery.分泌液);
        var confusion = new Dose(Essence.Confuse, 7, 100, Delivery.胞子, Trigger.吸入);
        var herb = Herb(light, confusion);
        Flora.Touch(g, p, herb);
        Check(p.Torch == 36 && p.Confusion == 0, "接触と吸入を分離");
        p.Protection = 5;
        Flora.Spores(g, p, herb);
        Check(p.Confusion == 0, "守護中は吸い込まない");
        p.Protection = 0;
        p.Innate["魔法"] = 20;
        Flora.Spores(g, p, herb);
        Check(p.Confusion == 7 && p.Torch == 36, "植物の胞子には魔法耐性を適用しない");
        p.Confusion = p.Torch = 0;
        var spell = Formula(true, light, confusion);
        Discipline.Apply(g, p, spell, 1, enemy);
        Check(p.Confusion == 0 && p.Torch == 48, "魔法では魔法耐性を適用し、有益な効能は届く");
        p.Innate.Clear();
        Discipline.Apply(g, p, spell, 1, enemy);
        Check(p.Confusion == 8 && p.Torch == 96, "魔法で旧効能と新効能が同時発動");
        var cut = new Dose(Essence.Cut, 4, 100, Delivery.魔力波);
        var silence = new Dose(Essence.Silence, 5, 100, Delivery.霧, Trigger.滞在);
        var trap = Formula(true, cut, silence) with { Form = Shape.罠, Duration = 5 };
        Discipline.Place(g, trap, 0, p, enemy.X, enemy.Y, enemy.Z);
        Check(enemy.Silenced == 0 && enemy.Wounds.Any(w => w.InflictedBy == p.Id), "罠の即時効果と発生源");
        g.Turn++;
        Discipline.Tick(g);
        Check(enemy.Silenced == 0, "一ターンでは滞在条件を満たさない");
        g.Turn++;
        Discipline.Tick(g);
        Check(enemy.Silenced == 5 && enemy.Wounds.Count == 1, "二ターン後だけ滞在効果、接触効果は重複しない");
    }

    public static void Run()
    {
        Catalog();
        Selection();
        foreach (var id in SharedEffects.Pool)
        {
            try { Routes(id); }
            catch (Exception ex) { throw new InvalidOperationException($"共通効能 / {id} / {ex.Message}", ex); }
        }
        Conditions();
    }
}
