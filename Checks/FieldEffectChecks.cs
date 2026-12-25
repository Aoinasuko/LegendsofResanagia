namespace Resanagia;

internal static class FieldEffectChecks
{
    static void Check(bool ok, string message)
    {
        if (!ok) throw new InvalidOperationException("共通の地形効能 / " + message);
    }

    static Game Room()
    {
        var g = new Game { Seed = 271, Year = 1 };
        g.Sites.Add(new() { Id = g.Id(), Kind = SiteKind.Ruin, X = 50, Y = 50 });
        (g.Player.X, g.Player.Y, g.Player.Id) = (50, 50, g.Id());
        for (int x = 43; x <= 57; x++)
            for (int y = 43; y <= 57; y++) g.Surface[Game.Index(x, y, 0)] = new() { Terrain = Terrain.Floor };
        return g;
    }

    public static void Run()
    {
        var g = Room();
        var a = g.Player;
        foreach (var op in new[] { Essence.Pillar, Essence.Spill, Essence.Nova, Essence.Echo })
        {
            var set = Enumerable.Range(0, 60).Select(i => SharedEffects.Stamp(g, $"spell-{i}", [new Dose(op, 4, 100)])[0]).ToArray();
            Check(set.All(d => d.Content != null && d.Content == Sim.Payload(g, op, d.Seed)) &&
                set.Select(d => d.Content).Distinct().Count() >= 2, $"{op} 固有の中身と個体差");
            g.Formulas.Add(new(op.ToString(), op.ToString(), 1, 0, "", "", set, "", true, true, 4, 4, 1));
        }
        g.State = 261;
        var p = g.Formulas[0].Effects.First(d => d.Content == Essence.Dizzy);
        Exposure.Apply(g, a, p, Encounter.Spell);
        Check(a.Dizziness > 0 && g.Fields.Count == 1 && g.Fields[0].Repeating, "火柱の接触");
        a.Dizziness = 0;
        Discipline.Tick(g);
        Check(a.Dizziness == 0, "同ターンに再発動しない");
        g.Turn++;
        Discipline.Tick(g);
        Check(a.Dizziness > 0, "次ターンも同じ内容の火柱");
        g.Fields.Clear();
        var spill = g.Formulas[1].Effects.First(d => d.Content == Essence.Poison);
        Exposure.Apply(g, a, spill, Encounter.Swallow);
        Check(a.Poison > 0 && g.Fields.Single().Formula.Form == Shape.液溜まり, "飲んでも足元に薬液が残る");
        var other = new Actor { Id = g.Id(), X = 51, Y = 50, Role = Role.Monster, Hostile = true };
        g.Actors.Add(other);
        Sim.Arrive(g, other);
        Check(other.Poison > 0, "後から入った者も同じ内容");
        var nova = g.Formulas[2].Effects.First(d => d.Content == Essence.Drain);
        int mp = other.Mp;
        Exposure.Apply(g, a, nova, Encounter.Arrow);
        Check(other.Mp < mp && other.Hp[1] < other.MaxHp[1], "周囲への放電と複合効果");
        Flora.Apply(g, a, Essence.Aftershock, 4);
        var file = new Store(Path.Combine(Path.GetTempPath(), $"lor-field-{Guid.NewGuid():N}.lor"));
        try
        {
            file.Save(g);
            var saved = file.Load();
            Check(g.Formulas.Zip(saved.Formulas).All(pair => pair.First.Effects.SequenceEqual(pair.Second.Effects)) &&
                g.Payloads.All(pair => saved.Payloads[pair.Key] == pair.Value), "再開しても確定した中身を保持");
            var hp = saved.Player.Hp[1];
            saved.Turn += 2; Sim.TickEchoes(saved);
            Check(saved.Player.Hp[1] == hp, "余震の待機");
            saved.Turn++; Sim.TickEchoes(saved);
            Check(saved.Player.Hp[1] < hp && saved.Echoes.Count == 0, "再開後の指定ターンに余震");
        }
        finally { File.Delete(file.FilePath); }

        g = Room(); a = g.Player;
        g.At(51, 50).Trap = new() { Kind = TrapKind.Arrow };
        g.At(50, 51).SecretDoor = true;
        g.At(50, 51).Terrain = Terrain.Wall;
        Flora.Apply(g, a, Essence.Foresight, 8);
        Check(g.At(51, 50).Trap is { Found: true } && g.At(50, 51).Terrain == Terrain.Door, "透視と隠し扉");
        Flora.Apply(g, a, Essence.DispelTraps, 8);
        Check(g.At(51, 50).Trap == null, "床の解除");
        g.Actors.Add(other);
        other.X = 51; other.Y = 50;
        Flora.Apply(g, other, Essence.Exchange, 4, a);
        Check(a.X == 51 && other.X == 50, "位置交換");
        Flora.Apply(g, other, Essence.Shove, 6, a);
        Check(other.X == 48, "押し出し");
        Check(SharedEffects.Pool.Count(id => id is >= Essence.Pillar and <= Essence.Offering) == 50, "地形と周囲の50種");
    }
}
