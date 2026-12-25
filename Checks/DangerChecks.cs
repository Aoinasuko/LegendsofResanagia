namespace Resanagia;

internal sealed partial class Adventure
{
    internal static void CheckDanger(Store source)
    {
        var g = source.Load();
        // Work on the loaded copy only. Do not activate saving.
        var ui = new Adventure(source) { g = g, page = Page.Play };
        var p = g.Player;
        const int x = 1011, y = 1011;
        (p.X, p.Y, p.Z) = (x, y, 0);
        p.Torch = 300;
        p.Bag.Clear();
        p.Bag.AddRange([ItemDefinitions.Supply(g, Mining.Shovel), ItemDefinitions.Supply(g, Mining.Pick)]);
        for (int i = x - 8; i <= x + 8; i++)
            for (int j = y - 8; j <= y + 8; j++)
                g.Surface[Game.Index(i, j, 0)] = new Tile { Terrain = Terrain.Ground };
        g.Actors.RemoveAll(a => a.Distance(x, y) <= 20);
        var east = g.At(x + 1, y);
        var town = g.Sites.First(s => s.IsTown);
        const string place = "東 1歩";
        static void Check(bool ok, string why)
        {
            if (!ok) throw new InvalidOperationException("危険な操作 / " + why);
        }
        void Press(params Keys[] keys) { foreach (var key in keys) ui.Key(key); }
        void Warning(params string[] words)
        {
            Check(ui.page == Page.List && ui.cursor == 0 && ui.rows.Count == 2 &&
                ui.rows[0].Name == "戻る" && ui.rows[1].Name == "実行する", "初期選択で取消 " + ui.title);
            Check(!ui.rows.Any(r => r.Text.Contains($"({x + 1}, {y})")), "内部座標を伏せる");
            foreach (var s in words)
                Check(ui.rows[0].Text.Contains(s) && ui.rows[1].Text.Contains(s), ui.title + " に " + s + " がない");
        }

        long time = g.Turn;
        east.Terrain = Terrain.Wall;
        east.SiteId = town.Id;
        Press(Keys.D, Keys.Right);
        Warning(place, "衛兵", "崩落");
        Press(Keys.Enter, Keys.Escape);
        Check(ui.page == Page.Play && east.Terrain == Terrain.Wall && g.Turn == time, "壁破壊の取消");
        long wallKey = Game.Index(x + 1, y, 0);
        g.Furnishings[wallKey] = new Furnishing { PlanId = "wall", MaterialId = "cedar", X = x + 1, Y = y };
        Press(Keys.D, Keys.Right);
        Warning(place, "崩落");
        Check(!ui.rows[0].Text.Contains("衛兵"), "自作の壁は持ち主のある壁と区別");
        Press(Keys.Escape, Keys.Escape);
        g.Furnishings.Remove(wallKey);
        east.Terrain = Terrain.Floor;
        east.Pillar = "granite";
        Press(Keys.D, Keys.Right);
        Warning(place, "衛兵", "崩落");
        Press(Keys.Escape, Keys.Escape);
        Check(east.Pillar == "granite" && g.Turn == time, "支柱撤去の取消");
        east.SiteId = 0;
        east.Pillar = null;
        east.FloorMaterial = "cedar";
        east.UnderFloor = Terrain.Chasm;
        Press(Keys.D2, Keys.Enter);
        Warning(place, "落下", "崩落");
        Press(Keys.Escape, Keys.Escape);
        Check(east.FloorMaterial != null && g.Turn == time, "床解体の取消");
        east.FloorMaterial = null;
        east.Terrain = Terrain.Lava;
        Bridges.Cover(east, "cedar");
        Press(Keys.D2, Keys.Enter);
        Warning(place, "溶岩", "崩落");
        Press(Keys.Escape, Keys.Escape);
        Check(east.BridgeMaterial != null && g.Turn == time, "橋解体の取消");
        east.BridgeMaterial = null;
        east.Terrain = Terrain.Water;
        g.Levels[Game.Index(x, y, -1)] = new Tile { Terrain = Terrain.Rock, Mine = true };
        Press(Keys.D, Keys.NumPad5);
        Warning("水没", "落下", "退避");
        Press(Keys.Escape, Keys.Escape);
        Check(g.Turn == time && p.Distance(x, y, 0) == 0 && !ui.Here.Open, "掘削取消で動かない");

        p.Z = -1;
        east.Terrain = Terrain.Ground;
        for (int i = x - 6; i <= x + 7; i++)
            for (int j = y - 6; j <= y + 6; j++)
                g.Levels[Game.Index(i, j, -1)] = new Tile { Terrain = Terrain.Floor, Mine = true };
        var rock = g.At(x + 1, y, -1);
        rock.Terrain = Terrain.Rock;
        Check(Stability.RisksCollapse(g, x + 1, y, -1), "最後の支えを検知");
        Press(Keys.D, Keys.Right);
        Warning(place, "崩落");
        Press(Keys.Escape, Keys.Escape);
        Check(rock.Terrain == Terrain.Rock && g.Turn == time, "崩落予測で岩を壊さない");
        p.Z = 0;

        var enemy = new Actor { Name = "襲撃者", Id = g.Id(), X = x + 2, Y = y, Hostile = true, Role = Role.Monster };
        var friend = new Actor { Name = "仲間のルナ", Id = g.Id(), X = x + 2, Y = y + 1, Companion = true };
        var hidden = new Actor { Name = "地下の住人", Id = g.Id(), X = x + 2, Y = y, Z = -1 };
        g.Actors.AddRange([enemy, friend, hidden]);
        var bow = ItemDefinitions.All["bow"];
        p.Weapon = bow.Create(g, bow.Materials[0]);
        p.QuiverId = 0;
        var arrows = Arrows.Make(g, 0);
        p.Bag.Add(arrows);
        Press(Keys.O);
        Check(ui.title.Contains("矢の準備"), "矢の未選択時は準備へ");
        Press(Keys.Enter, Keys.Enter);
        Check(Arrows.Ready(p) == arrows, "矢を選択");
        var blast = new Formula("blast", "爆裂の薬", 1, 0, "", "", [new(Essence.Blast, 2, 100)], "",
            false, true, 0, 5, 0, Shape.飛散);
        arrows.Formula = blast;
        int count = arrows.ArrowCount, mp = p.Mp;
        uint state = g.State, effects = g.EffectState;
        Press(Keys.O, Keys.Enter);
        Warning("爆発", friend.Name);
        Check(!ui.rows[0].Text.Contains(hidden.Name), "別階の人物の名前を出さない");
        Press(Keys.Escape, Keys.Escape);
        Check(arrows.ArrowCount == count && !friend.Hostile, "射撃を取り消して矢を残す");

        var poison = blast with { Effects = [new(Essence.Poison, 3, 100)], Radius = 1 };
        var vial = Discipline.Potion(poison, g.Year, 0, g.Id());
        vial.Identified = true;
        p.Bag.Add(vial);
        ui.ItemMenu(vial, FromUseList);
        Press(Keys.Enter);
        Warning("あなた");
        Press(Keys.Escape, Keys.Down, Keys.Enter, Keys.Enter);
        Warning(friend.Name, "衛兵");
        Press(Keys.Escape);
        Check(ui.page == Page.Aim && p.Bag.Contains(vial), "薬を残して照準へ戻る");
        Press(Keys.Escape, Keys.Escape, Keys.Escape);

        var spell = blast with { Spell = true, Form = Shape.発射物, Cost = 3 };
        ui.AimSpell(spell, null, ui.CloseMenu);
        Press(Keys.Enter);
        Warning("爆発", friend.Name);
        Press(Keys.Escape, Keys.Escape);
        p.Skills = ["火矢", "電撃"];
        Press(Keys.K, Keys.Enter, Keys.Enter);
        Warning("黒煙", friend.Name);
        Press(Keys.Escape, Keys.Escape);
        g.At(enemy.X, enemy.Y).Terrain = g.At(friend.X, friend.Y).Terrain = Terrain.Water;
        Press(Keys.K, Keys.Down, Keys.Enter, Keys.Enter);
        Warning("通電", friend.Name);
        Press(Keys.Escape, Keys.Escape);
        Check(g.Turn == time && p.Mp == mp && g.State == state && g.EffectState == effects,
            "確認と取消では時間・MP・乱数を消費しない");

        east.SiteId = town.Id;
        east.Terrain = Terrain.Wall;
        // The bow and starting armour can give a speed bonus. Test a full-turn action.
        p.Speed = 100 - Society.Bonus(p, "速度");
        Press(Keys.D, Keys.Right, Keys.Down, Keys.Enter);
        Check(g.Turn > time && east.Terrain == Terrain.Floor, "実行を選んだ時だけ街の壁を壊す");
    }
}
