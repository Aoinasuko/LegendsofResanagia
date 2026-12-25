namespace Resanagia;

internal static class TargetChecks
{
    internal static void Require(bool value, string label)
    {
        if (!value) throw new InvalidOperationException("標的 / " + label);
    }

    internal static Item Bow(Game g)
    {
        var def = ItemDefinitions.All["bow"];
        return def.Create(g, def.Materials[0]);
    }

    public static void Run()
    {
        Adventure.CheckTargets();
        var g = AnatomyChecks.Field();
        var p = g.Player;
        var bow = Bow(g);
        g.Catalog.Add(bow);
        var species = CreatureDefinitions.Monsters.First(d => d.Archer && d.ArrowAttack != "");
        var archer = Sim.Create(g, species, p.X + 4, p.Y + 2);
        var ammo = Arrows.Ready(archer)!;
        Require(archer.Weapon != null && Gear.Bow(archer.Weapon) && ammo != null, "XML で弓兵に弓と矢を支給");
        Require(ammo!.Coating == species.ArrowAttack && !archer.Skills.Contains(ammo.Coating), "弓兵の初期矢に追加効果を付与");
        archer.Bag.RemoveAll(i => i != ammo);
        archer.Speed = 100;
        archer.ActionCredit = 50;
        var own = Arrows.Make(g, 0);
        p.Bag.Add(own);
        p.QuiverId = own.Id;
        int count = own.ArrowCount;
        ammo!.ArrowCount = 1;
        g.At(p.X + 2, p.Y + 1).Terrain = Terrain.Wall;
        Require(!Sim.Shoot(g, archer, p) && ammo.ArrowCount == 1, "壁が NPC の射線を遮る");
        g.At(p.X + 2, p.Y + 1).Terrain = Terrain.Floor;
        p.Invisibility = 2;
        Require(!Sim.ShotClear(g, archer, p), "透明な相手に射撃しない");
        p.Invisibility = 0;
        Sim.Tick(g);
        Require(archer.QuiverId == 0 && !archer.Bag.Contains(ammo) && archer.Distance(p) == 4 &&
            Arrows.Ready(p) == own && own.ArrowCount == count, "NPC は軸のずれた相手へ自分の矢を消費して射撃");
        Require(!Sim.Shoot(g, archer, p), "矢切れ");

        g = AnatomyChecks.Field();
        p = g.Player;
        var wizard = new Actor
        {
            Id = g.Id(), Role = Role.Monster, X = p.X - 4, Y = p.Y + 1, Name = "術師",
            Wits = Intellect.高い, Hostile = true, Skills = ["火矢"]
        };
        g.Actors.Add(wizard);
        int mp = wizard.Mp;
        Sim.Tick(g);
        Require(wizard.Mp < mp && wizard.Cooldown > 0 && wizard.Distance(p) == 4, "NPC は斜め以外の角度にも詠唱");
    }
}

internal sealed partial class Adventure
{
    internal static void CheckTargets()
    {
        static void Check(bool condition, string label) => TargetChecks.Require(condition, label);
        var g = AnatomyChecks.Field();
        g.Minute = 720;
        var p = g.Player;
        var source = new Store(Path.Combine(Path.GetTempPath(), $"lor-target-{Guid.NewGuid():N}.lor"));
        var ui = new Adventure(source) { g = g, page = Page.Play };
        void Press(params Keys[] keys) { foreach (var key in keys) ui.Key(key); }
        var near = new Actor { Id = g.Id(), Name = "近敵", Role = Role.Monster, X = p.X - 1, Y = p.Y, Hostile = true, Speed = 10 };
        var far = new Actor { Id = g.Id(), Name = "遠敵", Role = Role.Monster, X = p.X + 4, Y = p.Y + 2, Hostile = true, Speed = 10 };
        Array.Fill(far.Hp, 150);
        Array.Fill(far.MaxHp, 150);
        var unseen = new Actor { Id = g.Id(), X = p.X + 1, Y = p.Y, Hostile = true, Invisibility = 10 };
        g.Actors.AddRange([near, far, unseen]);
        p.Weapon = TargetChecks.Bow(g);
        var ammo = Arrows.Make(g, 0);
        p.Bag.Add(ammo);
        p.QuiverId = ammo.Id;
        int count = ammo.ArrowCount;
        long time = g.Turn;
        const Keys target = Keys.Shift | Keys.T;
        Press(target, Keys.Tab);
        Check(ui.page == Page.Aim && ui.targetChoices?.Count == 2 && ui.TargetAtCursor == far &&
            ui.trace.Cells.Contains((p.X + 2, p.Y + 1)), "視界内の敵だけを循環し任意角で照準");
        ui.DrawTarget(new Grid());
        Press(Keys.Enter, target, Keys.Shift | Keys.Tab, Keys.Escape);
        Check(g.LockedTarget == far && ui.page == Page.Play && g.Turn == time, "取消で標的を維持し時間は進まない");
        Press(target, Keys.Delete);
        Check(g.LockedTarget == null, "手動解除");
        Press(target, Keys.Home, Keys.NumPad3, Keys.NumPad3, Keys.Right, Keys.Right, Keys.Enter);
        Check(g.LockedTarget == far && g.PreferredEnemy(8) == far, "カーソルで選んだ敵を優先");
        var bolt = new Formula("test", "試射", 1, 0, "", "", [new(Essence.Poison, 1, 100)], "",
            true, true, 2, 8, 0, Shape.発射物);
        ui.AimSpell(bolt, null, ui.CloseMenu);
        Check(ui.trace.Targets.Contains(far), "生成呪文は指定した敵に照準");
        Press(Keys.Escape);
        near.X = p.X + 2;
        near.Y = p.Y + 1;
        Press(Keys.O);
        Check(g.Turn == time && ammo.ArrowCount == count && g.LockedTarget == far, "射線上の生物で矢が遮られ、近い敵に撃ち替えない");
        near.X = p.X - 1;
        far.Y++;
        Press(Keys.O);
        Check(ammo.ArrowCount == count - 1 && g.Turn > time && CreatureLore.Stage(g, far) == 1 &&
            CreatureLore.Stage(g, near) == 0, "指定した敵の移動を追って射撃");
        p.Skills.Add("火矢");
        p.SpellRanks["火矢"] = 1;
        p.SpellStocks["火矢"] = 2;
        Press(Keys.K, Keys.Enter);
        Check(p.SpellStocks["火矢"] == 1 && CreatureLore.Stage(g, far) == 2, "単体攻撃の呪文を指定した敵へ詠唱");
        g.Formulas.Add(bolt);
        var wand = Wands.Make(g, new Random(17));
        p.Bag.Add(wand);
        int charges = wand.Charges;
        ui.AimSpell(bolt, wand, ui.CloseMenu);
        Check(ui.trace.Targets.Contains(far), "魔法杖の照準");
        Press(Keys.Enter);
        Check(wand.Charges == charges - 1 && CreatureLore.Stage(g, far) == 3 &&
            CreatureLore.Stage(g, near) == 0, "魔法杖も標的を維持して発射");
        far.Z--;
        Check(g.LockedTarget == null, "別階に移動した敵を解除");
    }
}
