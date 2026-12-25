using System.Xml.Linq;

namespace Resanagia;

internal static class SocietyExtensionChecks
{
    sealed class Fair : HistoryEvent_Behavior
    {
        public int Initial, Blessings;
        public override void Occurred(Game game, Site site, Chronicle record, Item? relic, bool initial)
        {
            if (initial && relic?.Id == record.ItemId) Initial++;
        }
        public override void Bless(Game game, Actor owner, Item relic) => Blessings++;
    }

    sealed class Commission : Request_Behavior
    {
        public readonly List<ErrandState> Notices = [];
        public bool Done;
        public override bool Ready(Game game, Errand request) => Done;
        public override void Changed(Game game, Errand request) => Notices.Add(request.State);
    }

    sealed class Tutor : Service_Behavior
    {
        public bool Allowed;
        public override bool Execute(Game game, Actor? speaker, Branch? branch) => Allowed;
    }

    static void Check(bool ok, string message)
    {
        if (!ok) throw new InvalidOperationException("社会拡張 / " + message);
    }

    internal static void Sample()
    {
        var g = new Game { Seed = 14122 };
        WorldGen.Generate(g);
        Society.Generate(g);
        Society.SeedRumors(g);
        var p = g.Player;
        p.Id = g.Id();
        p.Gold = 100;
        var town = g.Sites.First(t => t.IsTown);
        (p.X, p.Y, p.Z) = (town.X, town.Y, 0);
        var branch = Guilds.Branches(g, town).Single(b => b.Guild == "RiverFair.Anglers");
        var knot = SocialServices.Offers.Single(o => o.Id == "RiverFair.Knot");
        Check(knot.Perform(g, null, branch) && p.Gold == 96, "漁師組合");
        var broker = g.Actors.First(a => a.SiteId == town.Id && a.Informant);
        (p.X, p.Y, p.Z) = (broker.X, broker.Y + 1, broker.Z);
        broker.Sleep = 0;
        var tale = SocialServices.Offers.Single(o => o.Id == "RiverFair.Tale");
        Check(tale.Perform(g, broker, null) && p.Gold == 94 && !tale.Visible(g, broker, null), "祭りの話を聞く");
        var sword = g.Ground.Single(i => i.OriginEvent == "RiverFair.Sword");
        Check(g.History.Any(r => r.Year == 500 && r.ItemId == sword.Id && r.Text == sword.Origin) &&
            g.Rumors.Any(r => r.ItemId == sword.Id), "奉納剣を探す手掛かり");
        var host = g.Actors.First(a => a.SiteId == town.Id && Markets.Fixed(a) && a.Facility == Facility.Tavern);
        var bait = Markets.Stock(g, host).Where(i => i.BaseId == "fishingBait").Take(3).ToList();
        Check(bait.Count == 3 && TradeRules.Shop(g, town, bait[0]) == Facility.Tavern, "釣り餌の入荷先");
        (p.X, p.Y, p.Z) = (host.Shop!.X, host.Shop.Y, host.Shop.Z);
        Check(bait.All(i => Society.Pickup(g, i)), "釣り餌の受取");
        var job = g.Errands.Single(q => q.TownId == town.Id && q.RuleId == "RiverFair.Bait");
        Check(!Errands.Ready(g, job), "支払前の品は納品できない");
        host.Sleep = 0;
        (p.X, p.Y, p.Z) = (host.X, host.Y + 1, host.Z);
        Check(Society.Pay(g, host) && Errands.Ready(g, job), "釣り餌の精算");
        var client = Errands.Client(g, job)!;
        (p.X, p.Y, p.Z) = (client.X, client.Y + 1, client.Z);
        client.Sleep = 0;
        Check(Errands.Accept(g, job) && Errands.Deliver(g, job) && p.Bag.Any(i => i.BaseId == "rations"), "祭りの依頼");
    }

    public static void Run()
    {
        Check(SocialServices.Hearsay == 3 && TradeRules.PerShop == 2 && Errands.Period == 15 &&
            Family.Stages(new Actor()) == new Family.Growth(45, 15, 60), "標準設定");
        var fair = new Fair();
        var handler = new Commission();
        var ev = SocialHistory.Read(XElement.Parse("""
            <Event id="spring" site="Town" story="{year}年の{site}に{item}を奉納。" first="500"
                   chance="100" item="sword" blessEvery="6" effect="Mana" power="5" />
            """)) with { Handler = fair };
        var errand = RequestRules.Read(XElement.Parse("""
            <Request id="inspector" goal="漁場調査" brief="川を調べてください。" skill="fishing"
                     level="1" days="3" reward="rations" gold="16" goodwill="5"/>
            """)) with { Handler = handler };
        var delivery = RequestRules.Read(XElement.Parse("""
            <Request id="fire" goal="松明" brief="明かりをください。" item="torch" days="4" gold="9" goodwill="2"/>
            """));
        SocialHistory.Rules.Add(ev);
        RequestRules.All.Add(errand.Id, errand);
        RequestRules.All.Add(delivery.Id, delivery);
        try
        {
            var g = new Game { Seed = 1 };
            WorldGen.Generate(g);
            Society.Generate(g);
            g.Player.Id = g.Id();
            Society.SeedRumors(g);
            var relic = g.Ground.Single(i => i.OriginEvent == ev.Id);
            var record = g.History.Single(r => r.ItemId == relic.Id);
            Check(fair.Initial == 1 && record.Year == 500 && record.Text.Contains(relic.Name) &&
                record.Text == relic.Origin && g.Rumors.Any(r => r.ItemId == relic.Id), "年表・唯一品・噂の結合");
            var p = g.Player;
            (p.X, p.Y, p.Z) = (relic.X, relic.Y, relic.Z);
            Check(Society.Pickup(g, relic), "現地で発見");
            g.Turn = 6;
            relic.Identified = false;
            SocialHistory.Tick(g);
            Check(fair.Blessings == 0, "未鑑定");
            relic.Identified = true;
            SocialHistory.Tick(g);
            Check(fair.Blessings == 1 && relic.LastBlessing == 6, "鑑定した唯一品の恩恵");
            var q = g.Errands.First(x => x.RuleId == errand.Id);
            var client = Errands.Client(g, q)!;
            (p.X, p.Y, p.Z) = (client.X, client.Y + 1, client.Z);
            client.Sleep = 0;
            Check(q.Kind == ErrandKind.Assignment && Errands.Accept(g, q) && !Errands.Deliver(g, q), "DLLの達成条件");
            TestService(g, client);
            string path = Path.Combine(Path.GetTempPath(), $"resanagia-social-{Guid.NewGuid():N}.lor");
            try
            {
                var save = new Store(path);
                save.Save(g);
                g = save.Load();
            }
            finally { File.Delete(path); File.Delete(path + ".tmp"); }
            SocialHistory.Year(g, false);
            SocialHistory.Tick(g);
            Check(g.EventTotals[ev.Id] == 1 && g.EventYears[ev.Id] == 500 &&
                fair.Blessings == 1 && g.Player.Bag.Any(i => i.OriginEvent == ev.Id), "保存後の重複防止");
            q = g.Errands.Single(x => x.RuleId == errand.Id && x.State == ErrandState.Accepted);
            handler.Done = true;
            Check(Errands.Deliver(g, q) && !Errands.Deliver(g, q) && g.Player.Bag.Any(i => i.BaseId == "rations") &&
                handler.Notices.TakeLast(2).SequenceEqual([ErrandState.Accepted, ErrandState.Completed]), "報告と報酬");
            var early = g.Errands.First(x => x.RuleId == delivery.Id);
            g.Day = 4;
            Errands.Refresh(g);
            Check(!g.Errands.Contains(early) && early.State == ErrandState.Expired &&
                handler.Notices.Contains(ErrandState.Expired), "掲示板の更新前に個別に期限切れ");
            TestRules(g);
            TestWonders(g);
        }
        finally
        {
            SocialHistory.Rules.Remove(ev);
            RequestRules.All.Remove(errand.Id);
            RequestRules.All.Remove(delivery.Id);
        }
    }

    static void TestWonders(Game g)
    {
        foreach (var trigger in new[] { SocialHistory.Trigger.Store, SocialHistory.Trigger.Drink })
        {
            var kind = trigger == SocialHistory.Trigger.Store ? Kind.Container : Kind.Potion;
            string id = Wonders.All.Values.First(w => w.Basis.Kind == kind && !g.MadeWonders.Contains(w.Id) &&
                w.Boon?.Effect == Wonders.Blessing.Mana).Id;
            var fair = new Fair();
            var rule = SocialHistory.Read(XElement.Parse($"""
                <Event id="test{trigger}" story="奇跡の誕生" chance="100" wonder="{id}"
                       blessOn="{trigger}" blessEvery="3" effect="Mana"/>
                """)) with { Handler = fair };
            SocialHistory.Rules.Add(rule);
            try
            {
                SocialHistory.Year(g, false);
                var relic = g.Ground.Single(i => i.OriginEvent == rule.Id);
                var p = g.Player;
                (p.X, p.Y, p.Z) = (relic.X, relic.Y, relic.Z);
                relic.Identified = true;
                Check(g.MadeWonders.Contains(id) && g.Rumors.Any(r => r.ItemId == relic.Id) &&
                    Society.Pickup(g, relic), "プレイ中に奇跡を配置");
                SocialHistory.Tick(g);
                Check(fair.Blessings == 0, "時間経過は対象外");
                bool Activate()
                {
                    if (kind == Kind.Potion) return Society.Use(g, relic);
                    var food = ItemDefinitions.Supply(g, "rations");
                    p.Bag.Add(food);
                    return Society.StoreIn(g, relic, food);
                }
                Check(Activate() && Activate() && fair.Blessings == 1, "収納・服用の二重発動防止");
                g.Turn += 3;
                Check(Activate() && fair.Blessings == 2, "収納・服用の再発動");
            }
            finally { SocialHistory.Rules.Remove(rule); }
        }
    }

    static void TestService(Game g, Actor client)
    {
        var tutor = new Tutor();
        var offer = SocialServices.Read(XElement.Parse("""
            <Service id="night" name="夜釣り" info="夜の川の読み方" note="足元を照らせ"
                     start="19" end="4" skill="fishing" once="true" fee="3"/>
            """)) with { Handler = tutor };
        var p = g.Player;
        p.Gold = 10;
        g.Minute = 12 * 60;
        Check(!offer.Visible(g, client, null), "時間外");
        g.Minute = 60;
        Check(!offer.Perform(g, client, null) && p.Gold == 10, "失敗は無料");
        tutor.Allowed = true;
        Check(offer.Perform(g, client, null) && p.Gold == 7 && !offer.Visible(g, client, null) &&
            p.FieldNotes.Any(n => n.Topic == "Service/night" && n.Text == "足元を照らせ"), "日を跨ぐ営業時間・一度限りの会話");
    }

    static void TestRules(Game g)
    {
        var town = g.Sites.First(s => s.IsTown);
        var rule = new TradeRules.Rule("food", Kind.Food, "rations", town.Kind, null, Facility.Tavern, 30, null);
        var local = new JusticeRules.Law("watch", null, town.Kind, 10, 25, 100, 2, false, false, null, ["rations"], 4);
        TradeRules.Rules.Add(rule);
        JusticeRules.Rules.Add(local);
        try
        {
            var food = g.Player.Bag.First(i => i.BaseId == "rations");
            Check(TradeRules.Priority(g, town, g.Player, g.Actors[0], food) == 30 &&
                TradeRules.Shop(g, town, food) == Facility.Tavern, "需要と納入先");
            Check(JusticeRules.For(g, town) == local && JusticeRules.Delay(g, town, town) == 25 &&
                JusticeRules.For(g, g.Sites.First(s => s.IsTown && s.Kind != town.Kind)).Id == "default", "法令の適用範囲");
            var buyer = g.Actors.First(a => a.SiteId == town.Id && Markets.Fixed(a));
            (g.Player.X, g.Player.Y, g.Player.Z) = (buyer.X, buyer.Y + 1, buyer.Z);
            buyer.Sleep = 0;
            int affinity = buyer.Affinity, price = g.Player.Gold;
            food.Identified = false;
            Check(!Society.Sell(g, buyer, food) && buyer.Affinity == affinity, "未知の禁制品は罰しない");
            food.Identified = true;
            Check(JusticeRules.Prohibited(g, buyer, food) && buyer.Affinity == affinity &&
                !Society.Sell(g, buyer, food) && buyer.Affinity == affinity - 4 &&
                g.Player.Gold == price && g.Player.Bag.Contains(food), "禁制品の売却を試みた場合だけ処罰");
        }
        finally
        {
            TradeRules.Rules.Remove(rule);
            JusticeRules.Rules.Remove(local);
        }
    }
}
