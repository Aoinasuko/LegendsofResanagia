using System.Text.Json;

namespace Resanagia;

internal static class ExtraEffectChecks
{
    static void Check(bool ok, string message)
    {
        if (!ok) throw new InvalidOperationException("追加効能 / " + message);
    }

    static Game Room()
    {
        var g = new Game { Seed = 783, State = 538 };
        (g.Player.Id, g.Player.X, g.Player.Y, g.Player.Species) = (g.Id(), 30, 30, "人間");
        for (int x = 22; x <= 38; x++)
            for (int y = 22; y <= 38; y++) g.Surface[Game.Index(x, y, 0)] = new() { Terrain = Terrain.Floor };
        return g;
    }

    public static void Run()
    {
        var extra = SharedEffects.Pool.Where(id => id is >= Essence.Infrared and <= Essence.Deflection).ToArray();
        Check(extra.Length == 60 && extra.Select(id => Flora.Label(id)).Distinct().Count() == 60, "60種と表示名");
        Perception();
        Timers();
        Body();
        Combat();
        Inventory();
        Outdoors();
    }

    static void Perception()
    {
        var g = Room();
        var a = g.Player;
        void Apply(Essence id) => Flora.Apply(g, a, id, 4);
        Apply(Essence.Infrared); Apply(Essence.Telepathy); Apply(Essence.Invisibility);
        Check(a.Infrared == 20 && a.Telepathy == 16 && a.Invisibility == 12, "看破・透明");
        ExtraEffects.Tick(g, a);
        Check(a.Infrared == 19 && a.Telepathy == 15 && a.Invisibility == 11, "感覚の残り時間");
        Apply(Essence.SensoryShock);
        Check(a.Dizziness > 0 && a.Infrared == 0 && a.Telepathy == 0, "感覚遮断");
        g.At(31, 30).Terrain = Terrain.Wall;
        Apply(Essence.Survey);
        Check(g.At(34, 30).Seen, "壁の向こう側の地形");
        g.At(30, 33).Terrain = Terrain.Water;
        Apply(Essence.Dowsing);
        Check(g.Messages.Last().Contains("南 3歩"), "水脈");
        var box = new Item { Kind = Kind.Container, X = 29, Y = 30, Price = 10, Trap = new(), Contents = [new() { Weight = 500 }] };
        g.Ground.Add(box);
        Apply(Essence.TreasureHunt);
        Check(g.Messages.Last().Contains("西 1歩"), "宝の方向");
        Apply(Essence.TrapSense);
        Check(g.Messages.Last().Contains("0.5 kg") && box.Trap is { Found: false }, "箱を開けずに重量を得る");
        g.At(30, 30).SiteId = 5;
        g.History.Add(new(1, "記憶の儀式", 5));
        Apply(Essence.Heritage);
        Check(g.Messages.Last().Contains("記憶の儀式"), "土地の記憶");
        g.Sites.Add(new() { Id = 4, Kind = SiteKind.Village, Name = "テスト", X = 60, Y = 80 });
        Apply(Essence.Trail);
        Check(g.Sites[0].Discovered, "集落を知る");
    }

    static void Timers()
    {
        var g = Room();
        var a = g.Player;
        void Apply(Essence id) => Flora.Apply(g, a, id, 4);
        void Step() => ExtraEffects.Tick(g, a);
        Apply(Essence.Anchor);
        Apply(Essence.Deadeye);
        Apply(Essence.Deadeye);
        Apply(Essence.EvasionDance);
        Apply(Essence.Tripwire);
        Check(a.Precision == 30 && a.Dodge == 20, "再適用の重複防止");
        a.X += 2;
        Step();
        Check(a.Precision == 0 && a.Dodge == 20 && a.Hp[5] == a.MaxHp[5] - 2, "移動時の命中・回避・脚の傷");
        Apply(Essence.Snare);
        Apply(Essence.ManaDebt);
        Apply(Essence.Sanctuary);
        a.Mp -= 3;
        a.NervePoison = 10;
        Step();
        Check(a.MutationSpeed == -10 && a.Mp == 14 && a.NervePoison == 0 && a.Dodge == 0, "静止と魔力の利息と断食");
        Apply(Essence.FaminePact);
        Apply(Essence.BorrowedTime);
        Apply(Essence.Shiver);
        Check(a.MutationSpeed == 40 && Stats.Mutation(a, Stat.筋力) == 6 && a.MinTemp == 10, "時限強化");
        Step();
        Check(a.Hunger == 98 && a.MutationSpeed == -50, "腕力の代償と振り子");
        var options = new JsonSerializerOptions { IncludeFields = true, IgnoreReadOnlyProperties = true };
        g.Player = a = JsonSerializer.Deserialize<Actor>(JsonSerializer.Serialize(a, options), options)!;
        for (int i = 0; i < 8; i++) Step();
        Check(a.X == 30 && a.Y == 30 && a.Pulses == null && a.MinTemp == -5 && a.MutationSpeed == 0 && Stats.Mutation(a, Stat.筋力) == 0, "再開後の帰還と全補正の終了");
        // A hit from the tripwire would wake the sleeper before Nightmare.
        Apply(Essence.Nightmare);
        a.Sleep = 1;
        Step();
        Check(a.Sleep == 0 && a.Hp[0] < a.MaxHp[0] && a.Pulses == null, "悪夢が一度だけ発動する");
        Apply(Essence.EvasionDance);
        Step();
        Check(a.Dodge == 20, "剣舞を詠唱した直後は動けなくても効果が続く");
        Step();
        Check(a.Dodge == 0, "剣舞を続けるには移動が必要");
    }

    static void Body()
    {
        var g = Room(); var a = g.Player;
        void Apply(Essence id) => Flora.Apply(g, a, id, 4);
        a.BodyClock = new() { Doom = 3 };
        Apply(Essence.Reprieve);
        Check(a.BodyClock.Doom == 7 && a.Silenced == 4, "宣告猶予");
        a.Burning = 2; a.Paralysis = 3;
        Apply(Essence.BurningWill);
        Check(a.Paralysis == 0, "火事場の胆力");
        a.Poison = 9;
        Apply(Essence.Crystallize);
        Check(a.Poison == 3 && g.Ground.Single().BaseId == "stock-venom", "毒の物質化");
        a.Hp[4] -= 2; a.Wounds.Add(new() { Name = "凍傷", Slot = 4, Loss = 2 });
        Apply(Essence.Molt);
        Check(!a.Wounds.Single().Permanent && a.Exposure > 0, "脱皮");
        a.Confusion = 3;
        Apply(Essence.Panic);
        Check(a.Paralysis == 3 && a.Confusion == 0, "狼狽");
        a.Hp[3] = 0; a.Mp = 0;
        Apply(Essence.TransmutePain);
        Check(a.Mp == 4, "苦痛の昇華");
        Apply(Essence.MindOverBody);
        Check(a.Hp[3] == 0 && a.MindLimb > 0 && a.Mp == 3, "念動義肢");
        a.Wounds.Add(new() { Name = "切傷", Slot = 2, Loss = 6 }); a.Hp[2] -= 6;
        Apply(Essence.Catalysis);
        Check(a.Wounds.Last().Loss == 9, "触媒反応");
        var ally = new Actor { X = 30, Y = 29, Companion = true }; g.Actors.Add(ally);
        a.Protection = 9;
        Apply(Essence.Afterglow);
        Check(a.Protection == 5 && ally.Protection == 4, "守護を譲る");
    }

    static void Combat()
    {
        var g = Room(); var a = g.Player;
        void Apply(Essence id) => Flora.Apply(g, a, id, 4);
        a.Hp[1] = 20;
        Apply(Essence.Execution);
        Check(a.Hp[1] == 12, "処刑");
        Apply(Essence.Mercy);
        Check(a.Hp[4] == 21, "不殺");
        a.Bag.Add(new() { Weight = 6000 });
        Apply(Essence.Shackle);
        Check(a.Hp[1] == 9, "荷重");
        a.OtherGear[WearSlot.Shield] = new();
        Apply(Essence.MirrorStrike);
        Check(a.OtherGear[WearSlot.Shield].Durability == 88, "盾");
        a.Gold = 5;
        Apply(Essence.CoinShot);
        Check(a.Gold == 0 && a.Hp[4] == 18, "金貨");
        a.Sleep = 1; a.Hunger = 40;
        Flora.Apply(g, a, Essence.DreamFeast, 4, a);
        Check(a.Sleep == 0 && a.Mp == 16 && a.Hunger == 48, "夢喰い");
        Apply(Essence.NullStrike);
        Check(a.Hp[1] == 5, "虚無の槍");
        Apply(Essence.PackStrike);
        Check(a.Hp[0] == 21, "孤立");
        g.At(31, 30).Terrain = Terrain.Wall;
        Apply(Essence.WallPin);
        Check(a.Hp[1] == 3, "壁挟み");
        a.BurnSlot = 3; a.Burning = 3;
        Apply(Essence.FrostShock);
        Check(a.Hp[3] == 17 && a.Burning == 0 && a.Wounds.Last().Permanent, "熱衝撃");
    }

    static void Inventory()
    {
        var g = Room(); var a = g.Player;
        void Apply(Essence id) => Flora.Apply(g, a, id, 4);
        Item Add(Item item) { a.Bag.Add(item); return item; }
        var book = Add(new() { Kind = Kind.Book, Effect = "灯明", ReadCount = 1 });
        Add(Workshop.Parts["paper"].Create(g));
        Apply(Essence.Rescribe);
        Check(book.ReadCount == 0 && a.Bag.Count == 1, "綴じ直し");
        a.SpellStocks["鑑定"] = 5; a.SpellStocks["治癒"] = 0;
        Apply(Essence.SpellTrade);
        Check(a.SpellStocks["鑑定"] == 3 && a.SpellStocks["治癒"] == 2, "ストック配分");
        Add(new() { Kind = Kind.Scroll, Stolen = true });
        Apply(Essence.Unbind);
        Check(a.Bag.Count(i => i.Stolen) == 2 && !a.Bag.Any(i => i.Kind == Kind.Scroll), "盗品の巻物分解");
        Add(new() { Kind = Kind.Resource, BaseId = "ore-iron", MaterialId = "iron" });
        Apply(Essence.Temper);
        Check(a.Bag.Any(i => i.BaseId == "stock-iron"), "精錬");
        var tool = Add(new() { Kind = Kind.Tool, Weight = 1000 });
        Apply(Essence.Featherweight); Apply(Essence.Featherweight);
        Check(tool.Weight == 500, "軽量化は一度だけ");
        var wand = Add(new() { Kind = Kind.Wand, Charges = 4, MaxCharges = 4 });
        var unpaid = Add(new() { Kind = Kind.Wand, Charges = 8, MaxCharges = 8, ShopId = 5 });
        var relic = Add(new() { Kind = Kind.Wand, Charges = 8, MaxCharges = 8, Rarity = Rarity.Unique });
        Apply(Essence.BrittleWand);
        Check(wand.MaxCharges == 3 && wand.Charges == 3, "触媒のひび");
        a.Bag.Remove(wand);
        Apply(Essence.BrittleWand);
        Check(unpaid.MaxCharges == 8 && relic.MaxCharges == 8, "未精算品と唯一品の保護");
        a.Gold = 7; a.Poison = 6;
        Apply(Essence.CollectTithe);
        Check(a.Gold == 3 && a.Poison == 2, "献金");
        var meal = Add(new() { Kind = Kind.Food, Serving = new("魚", "魚", true, false, 2, Detox: true), Weight = 300 });
        Apply(Essence.DryRation);
        Check(meal.Serving is { Raw: false, Poison: 0 } && meal.Weight == 150, "乾燥");
        var species = Flora.Founder("wheat")!; g.Plants.Add(species);
        Add(Flora.Seed(g, species));
        Apply(Essence.Germinate);
        Check(a.Bag.Exists(i => i.Kind == Kind.Food && i.PlantId == species.Id), "発芽");
        g.At(30, 31).Terrain = Terrain.Water;
        Apply(Essence.Distill);
        Check(g.Ground.Single().BaseId == "stock-water", "蒸留");
        Add(Workshop.Parts["quartz"].Create(g));
        Apply(Essence.TreasureTax);
        Check(a.Gold > 3 && !a.Bag.Any(i => i.MaterialId == "quartz"), "錬金術");
    }

    static void Outdoors()
    {
        var g = Room(); var a = g.Player;
        void Apply(Essence id) => Flora.Apply(g, a, id, 4);
        long k = Game.Index(31, 30, 0);
        g.Campfires[k] = 5;
        Apply(Essence.Kindling);
        Check(g.Campfires[k] == 21, "燃料");
        var crop = Flora.Founder("wheat")!; g.Plants.Add(crop);
        g.Plots[k] = new(31, 30, "wheat", 0, 144, 12, 1, true, false);
        Apply(Essence.Fumigate);
        Check(g.Plots[k].ProtectedUntil == 4 * Farming.Day, "防草");
        Apply(Essence.Pollinate);
        Check(g.Plots[k].Amount == 2, "受粉");
        Apply(Essence.Mildew);
        Check(!g.Plots[k].Watered && g.Plots[k].Ready > 144, "水やり解除");
        g.Regrows[k] = 55;
        Apply(Essence.FallFruit);
        Check(!g.Regrows.ContainsKey(k), "採取の回復");
        Formula formula = new("test", "罠", 1, 0, "", "", [new(Essence.Pain, 3, 100)], "", true, true, 4, 5, 1, Shape.霧, 4);
        var field = new Residue { Formula = formula, X = 31, Y = 30, End = 10 };
        g.Fields.Add(field);
        Apply(Essence.Prolong);
        Check(field.End == 14, "滞留");
        field.Armed = field.Hostile = true;
        Apply(Essence.Inversion);
        Check(field.Party && !field.Hostile && field.Owner == a.Id, "罠の反転");
        g.Echoes.Add(new(8, 31, 30, 0, null, Essence.Mana, 2, 1));
        Apply(Essence.Discharge);
        Check(g.Echoes.Single().Due == 1, "先触れ");
        g.At(31, 30).Trap = new() { Kind = TrapKind.Acid, Found = true };
        Apply(Essence.Deflection);
        Check(g.At(31, 30).Trap is { Kind: TrapKind.Stone, Power: 1 }, "罠のすり替え");
    }
}
