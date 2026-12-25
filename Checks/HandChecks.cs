namespace Resanagia;

internal static class HandChecks
{
    internal static void Check(bool ok, string why)
    {
        if (!ok) throw new InvalidOperationException("手の欠損と装備 / " + why);
    }

    static Game Field()
    {
        var g = new Game { Seed = 317, Year = 501 };
        var p = g.Player;
        p.Id = g.Id();
        CreatureDefinitions.Playable.Single(r => r.Type.Name == "人間").Type.Apply(p);
        SharingChecks.Clearing(g);
        g.Sites.Add(new Site { Id = g.Id(), Kind = SiteKind.Village, X = p.X, Y = p.Y });
        return g;
    }

    static Item Supply(Game g, string id)
    {
        var def = ItemDefinitions.All[id];
        var item = def.Create(g, def.Materials.First());
        g.Player.Bag.Add(item);
        return item;
    }

    static void Lose(Game g, Actor a, BodySlot part)
    {
        int i = AnatomyRules.Index(a, part);
        Check(i >= 0 && a.Hp[i] > 0, "欠損前の " + part);
        Sim.BodyHit(g, null, a, i, a.Hp[i], "斬撃", "切傷");
        Check(AnatomyRules.Lost(a, part), "欠損した " + part);
    }

    static bool Dropped(Game g, Actor a, Item item) =>
        !Society.Equipped(a).Contains(item) && !a.Bag.Contains(item) &&
        g.Ground.Count(i => i.Id == item.Id) == 1 && g.Ground.Contains(item) &&
        (item.X, item.Y, item.Z) == (a.X, a.Y, a.Z);

    public static void Run()
    {
        Shield();
        LeftOnly();
        BothHands("bow", BodySlot.LeftHand);
        BothHands("greatsword", BodySlot.RightArm);
        SharedRack();
        UndergroundReload();
    }

    static void Shield()
    {
        var g = Field();
        var p = g.Player;
        var sword = Supply(g, "sword");
        var shield = Supply(g, "shield");
        shield.Affixes = [new(AffixKind.Stat, "耐久", 2)];
        int max = p.MaxVitalHp;
        Check(Society.Use(g, sword) && Society.Use(g, shield) && p.MaxVitalHp > max, "剣と盾の装備");
        Sim.BodyHit(g, null, p, 2, p.Hp[2] - 1, "斬撃");
        Check(Gear.At(p, WearSlot.Shield) == shield, "左腕が残り1なら保持");
        Lose(g, p, BodySlot.LeftArm);
        Check(AnatomyRules.Lost(p, BodySlot.LeftHand) && Dropped(g, p, shield) &&
            p.Weapon == sword && p.MaxVitalHp == max, "左腕と手を失っても盾だけを一度落とし、能力補正を解除");
        Check(Society.Pickup(g, shield) && !Society.Use(g, shield), "拾い直しても装備不可");
        Flora.Apply(g, p, Essence.InstantHeal, 10);
        Flora.Apply(g, p, Essence.MindOverBody, 5);
        Check(!Society.Equip(g, shield) && !Society.Equip(g, Supply(g, "dagger"), WearSlot.OffHand),
            "通常回復と念動義肢では持てない");
        var arm = Supply(g, Restoration.Arm);
        arm.ShopId = 7;
        Check(!Restoration.Attach(g, arm, 2) && !Society.Use(g, shield), "未払いの義手では復帰不可");
        arm.ShopId = 0;
        Check(Restoration.Attach(g, arm, 2) && Society.Use(g, shield), "義手で盾を保持");
        Lose(g, p, BodySlot.LeftHand);
        Check(Dropped(g, p, shield) && !AnatomyRules.Lost(p, BodySlot.LeftArm), "義手の先だけを失っても落とす");
    }

    static void LeftOnly()
    {
        var g = Field();
        var p = g.Player;
        var sword = Supply(g, "sword");
        var mace = Supply(g, "mace");
        Check(Society.Use(g, sword) && Society.Equip(g, mace, WearSlot.OffHand), "二刀流");
        Lose(g, p, BodySlot.RightHand);
        Check(!AnatomyRules.Lost(p, BodySlot.RightArm) && Dropped(g, p, sword) &&
            Gear.At(p, WearSlot.OffHand) == mace, "右手だけ失うと副武器は残る");
        var target = new Actor { Id = g.Id(), X = p.X + 1, Y = p.Y, Role = Role.Monster, Hostile = true };
        g.Actors.Add(target);
        Check(Sim.Attack(g, target) && p.WeaponUses.GetValueOrDefault("mace") == 1 &&
            !p.WeaponUses.ContainsKey("sword"), "左手の片手武器だけで攻撃");
        Check(Society.Unequip(g, mace) && Society.Pickup(g, sword) && !Society.Equip(g, sword, WearSlot.MainHand),
            "欠損した右手に明示装備不可");
        sword.ShopId = 7;
        Check(!Society.Use(g, sword) && !Society.Equip(g, sword, WearSlot.OffHand), "左手でも未払いの武器は拒否");
        sword.ShopId = 0;
        Check(Society.Use(g, sword) && Gear.At(p, WearSlot.OffHand) == sword && p.Weapon == null, "左手を自動選択");
        Lose(g, p, BodySlot.LeftArm);
        Check(Dropped(g, p, sword) && !Society.Use(g, mace), "両手を失えば片手武器も持てない");
    }

    static void BothHands(string id, BodySlot part)
    {
        var g = Field();
        var p = g.Player;
        var weapon = Supply(g, id);
        var arrows = Arrows.Make(g, 0);
        p.Bag.Add(arrows);
        p.QuiverId = arrows.Id;
        int count = arrows.ArrowCount;
        var target = new Actor { Id = g.Id(), X = p.X + 1, Y = p.Y, Role = Role.Monster, Hostile = true };
        g.Actors.Add(target);
        Check(Society.Use(g, weapon) && (id != "bow" || Sim.ShotClear(g, target)), id + " 欠損前の装備");
        Lose(g, p, part);
        Check(Dropped(g, p, weapon) && Society.Pickup(g, weapon) && !Society.Use(g, weapon) &&
            !Society.Equip(g, weapon, WearSlot.OffHand) && p.Bag.Contains(weapon), id + " 落下と再装備の禁止");
        if (id == "bow")
            Check(!Sim.Shoot(g, target) && arrows.ArrowCount == count && !p.WeaponUses.ContainsKey(id), "射撃不可、矢を消費しない");
        Flora.Apply(g, p, Essence.Regrow, 1);
        Check(Society.Use(g, weapon) && p.Weapon == weapon, id + " 再生で使用可能");
        if (id == "bow") Check(Sim.Shoot(g, target) && arrows.ArrowCount == count - 1, "再生後の射撃");
    }

    static void SharedRack()
    {
        var g = Field();
        var p = g.Player;
        Flora.Generate(g);
        var rack = SharingChecks.Rack(g);
        var shield = Supply(g, "shield");
        var helmet = Supply(g, "helmet");
        Check(Society.Use(g, helmet) && Construction.Hang(g, rack, shield), "防具立てに盾を掛ける");
        Lose(g, p, BodySlot.LeftHand);
        Check(!Construction.Swap(g, rack) && rack.Suits[WearSlot.Shield] == shield &&
            Gear.At(p, WearSlot.Head) == helmet, "防具立てからの盾の装着も一括で拒否");
        var ally = new Actor { Id = g.Id(), Role = Role.Resident, Age = "28", Companion = true, X = p.X + 1, Y = p.Y };
        CreatureDefinitions.Playable[0].Type.Apply(ally);
        g.Actors.Add(ally);
        Check(Sharing.Toggle(g, rack), "防具立てを共有");
        var source = Sharing.Sources(g).Single();
        Check(Sharing.Take(g, ally, source, shield), "仲間が共有の盾を装備");
        Lose(g, ally, BodySlot.LeftArm);
        Check(Dropped(g, ally, shield), "仲間の足元に盾が落ちる");
        Check(Sim.Move(g, 1, 0) && Society.Pickup(g, shield) && Construction.Hang(g, rack, shield) &&
            !Sharing.Take(g, ally, source, shield) && rack.Suits[WearSlot.Shield] == shield, "欠損中の仲間は共有の盾を取らない");
        Flora.Apply(g, ally, Essence.Regrow, 1);
        Check(Sharing.Take(g, ally, source, shield), "再生した仲間が再装備");
        Lose(g, ally, BodySlot.LeftHand);
        Lose(g, ally, BodySlot.Brain);
        Check(ally.Dead && Dropped(g, ally, shield), "欠損時に落とした盾が死亡時に重複しない");
    }

    static void UndergroundReload()
    {
        var g = Field();
        var p = g.Player;
        p.Z = -3;
        g.Levels[Game.Index(p.X, p.Y, p.Z)] = new Tile { Terrain = Terrain.Floor };
        var bow = Supply(g, "bow");
        Check(Society.Use(g, bow), "地下で弓を装備");
        Lose(g, p, BodySlot.RightArm);
        Check(Dropped(g, p, bow), "地下の同じ階に落とす");
        var file = new Store(Path.Combine(Path.GetTempPath(), $"lor-hand-{Guid.NewGuid():N}.lor"));
        try
        {
            file.Save(g);
            var copy = file.Load();
            var found = copy.Ground.Single(i => i.Id == bow.Id);
            Check(copy.Player.Z == -3 && Dropped(copy, copy.Player, found) &&
                Society.Pickup(copy, found) && !Society.Use(copy, found), "再開後も弓を拾えるが装備できない");
            Adventure.CheckHandActions(copy, file, Supply(copy, "sword"));
            Check(Restoration.Attach(copy, Supply(copy, Restoration.Arm), 3) && Society.Use(copy, found),
                "右の義手と左の生身の手で弓を装備");
        }
        finally { File.Delete(file.FilePath); File.Delete(file.FilePath + ".tmp"); }
    }
}

internal sealed partial class Adventure
{
    internal static void CheckHandActions(Game game, Store store, Item sword)
    {
        var view = new Adventure(store) { g = game, page = Page.Play };
        var turn = game.Turn;
        view.Key(Keys.W);
        HandChecks.Check(view.rows.Any(r => r.Name.StartsWith("右手") && r.Choose == null && r.Text.Contains("義手")) &&
            view.rows.Any(r => r.Name.StartsWith("左手") && r.Choose != null), "装備一覧で右手を無効化、左手は変更可");
        view.Key(Keys.Escape);
        view.Key(Keys.I);
        int index = view.rows.FindIndex(r => r.Name.Contains(sword.Label));
        HandChecks.Check(index >= 0, "持ち物の剣");
        for (int i = 0; i < index; i++) view.Key(Keys.Down);
        view.Key(Keys.Enter);
        HandChecks.Check(view.rows.Any(r => r.Name.StartsWith("右手に持つ") && r.Choose == null) &&
            view.rows.Any(r => r.Name.StartsWith("左手に持つ") && r.Choose != null) &&
            game.Turn == turn, "持ち物でも左だけ選択可能、一覧確認中は時間が止まる");
    }
}
