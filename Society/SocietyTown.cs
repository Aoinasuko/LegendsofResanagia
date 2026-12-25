namespace Resanagia;

public static partial class Society
{
    static readonly string[] NamesStart =
        ["ア", "ル", "ラ", "リ", "エル", "ド", "グラ", "シェ", "アイ", "フェ", "ミ", "メル", "オ", "ディ", "ヤ", "エ", "サ", "ク", "レ", "テ", "ソ", "アル"];
    static readonly string[] NamesEnd =
        ["ナ", "リス", "ラ", "ヴァ", "シャ", "レン", "ヴィ", "ティア", "マ", "ラム", "ド", "リオ", "グ", "ルカ", "ギル", "ザ", "リオス", "ニカ", "ファ", "シュ", "ウェン"];
    static readonly string[] ClanEnd =
        ["ハルト", "シア", "ノス", "レン", "ガルド", "ジア", "ヴェル", "ノア", "カム", "ロス", "ベル", "ライ", "サン", "ヴァン", "ハル"];
    static readonly string[] Skin = ["小麦色", "象牙色", "褐色", "赤銅色", "灰青色", "薄桃色"];
    static readonly string[] Traits = ["鷲鼻", "短い三つ編み", "左頬の傷", "そばかす", "金の耳飾り", "髪を束ねた赤い紐", "太い眉", "右手の古傷", "細い銀縁眼鏡", "長い睫毛", "花の刺青", "大きな笑窪"];
    static readonly string[] Bio = ["街道の測量をしていた", "星図を集めている", "幼い頃に竜の影を見た", "祖父は古地図の写本師だった", "冬節に故郷を失った", "泉の精霊に祈りを捧げる", "戦乱で家族と離れた", "夜は炉辺で古歌を歌う", "珍しい薬草を育てている", "旅芸人に憧れていた"];

    static string GivenName(Game g) => g.Pick(NamesStart) + g.Pick(NamesEnd);

    static Actor Person(Game g, Site s, int x, int y, Role role, Facility facility, int z = 0)
    {
        string name;
        do name = $"{GivenName(g)}・{g.Pick(NamesStart)}{g.Pick(ClanEnd)}";
        while (g.Actors.Any(a => a.Name == name));
        var race = g.Pick(CreatureDefinitions.Residents);
        var job = CreatureDefinitions.Jobs[role];
        var a = new Actor
        {
            Id = g.Id(),
            SiteId = s.Id,
            X = x,
            Y = y,
            Z = z,
            HomeX = x,
            HomeY = y,
            HomeZ = z,
            Role = role,
            Facility = facility,
            Name = name,
            Age = Family.Age(g, race.Type.Name),
            Description = $"{g.Pick(Pigments)}の瞳、{g.Pick(Skin)}の肌、{g.Pick(Pigments)}の髪、{g.Pick(Traits)}。",
            Background = g.Pick(Bio) + "。",
            Gold = g.Roll(3, 18),
            Affinity = g.Roll(-5, 16),
            Knowledge = g.Roll(100) switch { < 3 => 3, < 25 => 2, _ => 1 }
        };
        race.Type.Apply(a);
        Passives.Roll(g, a);
        Speeds.Assign(g, a);
        Family.Person(g, a);
        a.Affinity = Personality.FirstContact(a, a.Affinity);
        a.Attack = job.Attack == job.MaxAttack ? job.Attack : g.Roll(job.Attack, job.MaxAttack + 1);
        a.Defense = job.Defense;
        a.Color = job.Colors.Length == 1 ? job.Colors[0] : g.Pick(job.Colors);
        ItemLevels.Spawn(g, a, true);
        if (role == Role.Merchant) Restock(g, a);
        if (g.WildWorld) Tactics.Supply(g, a);
        g.Actors.Add(a);
        return a;
    }

    internal static void Restock(Game g, Actor a)
    {
        List<Item> stock = a.Bag;
        switch (a.Facility)
        {
            case Facility.Smith:
                for (int tier = 0; tier <= 3; tier++)
                {
                    stock.Add(Copy(g, Kind.Weapon, tier, basic: true));
                    stock.Add(Copy(g, Kind.Armor, tier, basic: true));
                }
                foreach (var group in g.Catalog.Where(i => i.Kind == Kind.Armor && Gear.Slot(i) != WearSlot.Body ||
                    i.Kind == Kind.Weapon && Gear.Range(i) > 1).GroupBy(i => Gear.Slot(i)))
                {
                    // Vary local patterns without changing the history or population random stream.
                    var choices = group.OrderBy(i => i.Price).DistinctBy(i => i.BaseId).ToArray();
                    var item = choices[a.SiteId % choices.Length].MakeCopy(g.Id(), true);
                    Gear.Enchant(g, item);
                    stock.Add(item);
                }
                break;
            case Facility.Magic:
                foreach (string spell in ItemDefinitions.Spells)
                {
                    stock.Add(Copy(g, Kind.Book, effect: spell));
                    stock.Add(Copy(g, Kind.Scroll, g.Roll(1, 4), effect: spell));
                }
                stock.Add(Copy(g, Kind.Book, g.Roll(2, 4)));
                stock.Add(Copy(g, Kind.Potion, effect: "魔力"));
                stock.Add(Copy(g, Kind.Potion, effect: "変異"));
                break;
            case Facility.Market:
                stock.AddRange(ItemDefinitions.Tributes.Select(t => ItemDefinitions.Supply(g, t.Id)));
                stock.Add(Copy(g, Kind.Potion, effect: "治癒"));
                stock.Add(Copy(g, Kind.Potion, effect: "解毒"));
                stock.AddRange([ItemDefinitions.Supply(g, "torch"), ItemDefinitions.Supply(g, "torch")]);
                foreach (var container in ItemDefinitions.All.Values.Where(t => t.Kind == Kind.Container))
                    stock.Add(ItemDefinitions.Supply(g, container.Id));
                foreach (var food in ItemDefinitions.Foods) stock.Add(ItemDefinitions.Supply(g, food.Id));
                break;
            default: // Tavern
                foreach (var food in ItemDefinitions.Foods) stock.Add(ItemDefinitions.Supply(g, food.Id));
                stock.Add(Copy(g, Kind.Potion, effect: "治癒"));
                stock.Add(Copy(g, Kind.Potion, g.Roll(1, 4)));
                break;
        }
    }

    public static void PopulateTown(Game g, Site site)
    {
        if (!site.IsTown) return;
        Dictionary<Facility, List<(int X, int Y)>> cells = [];
        List<(int X, int Y)> doors = [];
        foreach (var (x, y, t) in g.Cells(site, 0))
        {
            if (t.Terrain == Terrain.Door) doors.Add((x, y));
            if (t.Facility == Facility.None || !t.Walkable || t.Terrain == Terrain.Door ||
                g.Occupant(x, y, 0) != null || g.Player.Distance(x, y, 0) == 0) continue;
            if (!cells.ContainsKey(t.Facility)) cells[t.Facility] = [];
            cells[t.Facility].Add((x, y));
        }
        foreach (var (room, open) in cells)
        {
            // Place shopkeepers and recruits by the entrance even when a building
            // has been rotated, widened, or moved to the far side of the street.
            var door = doors.FirstOrDefault(d => open.Any(c => Math.Abs(c.X - d.X) + Math.Abs(c.Y - d.Y) == 1));
            int count = room switch
            {
                Facility.Home => 4,
                Facility.Barracks => site.Kind == SiteKind.Slum ? 1 : 4,
                Facility.Tavern => 2,
                _ => 1
            };
            List<(int X, int Y)> used = [];
            for (int n = 0; n < count && open.Count > 0; n++)
            {
                var pos = room is Facility.Barracks or Facility.Home
                    ? n == 0 ? open[open.Count / 2] : open.MaxBy(c =>
                        used.Min(u => Math.Abs(c.X - u.X) + Math.Abs(c.Y - u.Y)))
                    : open.MinBy(c => (Math.Max(Math.Abs(c.X - door.X), Math.Abs(c.Y - door.Y)),
                        Math.Abs(c.X - door.X) + Math.Abs(c.Y - door.Y)));
                open.Remove(pos);
                used.Add(pos);
                Role role = room switch
                {
                    Facility.Tavern when n == 1 => Role.Recruit,
                    Facility.Barracks => Role.Guard,
                    Facility.Smith or Facility.Magic or Facility.Market or Facility.Tavern => Role.Merchant,
                    _ => Role.Resident
                };
                Actor a = Person(g, site, pos.X, pos.Y, role, room);
                a.NightShift = role == Role.Guard && n % 2 == 1;
            }
        }
        AssignKnowledge(g, site);
        Technology.Stock(g, site);
        if (g.MarketsReady)
            foreach (var merchant in g.Actors.Where(a => a.SiteId == site.Id && a.Role == Role.Merchant))
                Markets.Open(g, merchant);
    }

    static bool Fail(Game g, string text) { g.Log(text); return false; }
    static bool CanSpeak(Game g, Actor npc) =>
        (!g.Player.Unconscious && npc.Alive && !npc.Hostile && !Justice.Refuses(g, npc) && npc.Sleep <= 0 && !npc.Unconscious && npc.Distance(g.Player) <= 1)
        || Fail(g, "隣の、起きている相手に話しかけよう。");

    static bool Join(Game g, Actor a)
    {
        a.Companion = true;
        a.Hostile = false;
        a.Affinity = Math.Max(40, a.Affinity);
        a.Facility = Facility.None;
        a.SiteId = 0;
        a.Sleep = 0;
        g.Log($"{a.DisplayName(g)} が仲間になった。");
        return true;
    }

    public static bool Recruit(Game g, Actor a)
    {
        if (a.Role != Role.Recruit || a.Companion || !CanSpeak(g, a)) return false;
        if (g.Player.Gold < 35) return Fail(g, "雇うには 35G 必要だ。");
        g.Player.Gold -= 35;
        a.Gold += 35;
        return Join(g, a);
    }

    public static bool Rescue(Game g, Actor a)
    {
        if (a.Role != Role.Captive || a.Companion || a.Distance(g.Player) > 1 || !a.Alive) return false;
        a.Role = Role.Resident;
        g.Log("縄を解いた。「恩に着るよ。一緒に行こう」");
        return Join(g, a);
    }

    public static bool Tame(Game g, Actor a)
    {
        if (a.Role != Role.Animal || a.Companion || !a.Alive || a.Distance(g.Player) > 1) return false;
        var food = g.Player.Bag.Find(i => i.Kind == Kind.Food && !Markets.Unpaid(i));
        if (food == null) return Fail(g, "手なずけるには食べ物が要る。");
        g.Player.Bag.Remove(food);
        Nutrition.Eat(g, a, food, fill: true, source: g.Player);
        if (!a.Alive) return true;
        a.Affinity += g.Roll(15, 31) + Talents.Taming(g.Player);
        Talents.Train(g, g.Player, Talent.調教);
        Stats.Gain(g, g.Player, Stat.魅力, 7);
        if (a.Affinity < Talents.TameThreshold(a))
        {
            g.Log($"{a.DisplayName(g)}は餌を食べた。あと少しで懐きそうだ。");
            return true;
        }
        return Join(g, a);
    }

    public static bool Gift(Game g, Actor a)
    {
        if (!CanSpeak(g, a)) return false;
        var food = g.Player.Bag.Find(i => i.Kind == Kind.Food && !Markets.Unpaid(i));
        if (food == null) return Fail(g, "贈れる食べ物を持っていない。");
        g.Player.Bag.Remove(food);
        Nutrition.Eat(g, a, food, fill: true, source: g.Player);
        if (!a.Alive) return true;
        int thanks = Math.Clamp(12 + Personality.Change(a, TraitEffect.Gift), 1, 30);
        a.Affinity = Math.Min(100, a.Affinity + thanks + Talents.Rapport(g.Player));
        PractiseTrade(g);
        g.Log($"{a.DisplayName(g)}に{food.Name}を贈った。友好度 {a.Affinity}");
        return true;
    }

    static string Tribute(Game g, Actor npc) => npc.CaravanId != 0 ? "" : g.Site(npc.SiteId)?.Tribute ?? "";
    static void PractiseTrade(Game g)
    {
        Talents.Train(g, g.Player, Talent.交渉);
        Stats.Gain(g, g.Player, Stat.魅力, 5);
    }
    static int Price(Game g, Actor a, Item i) => !i.Identified ? 6 :
        Math.Max(1, i.Price * ((a.Affinity >= 30 ? 80 : 100) - Talents.Discount(g.Player)) / 100);
    static int Units(Item i) => 1 + i.Price / 50;
    public static string Cost(Game g, Actor npc, Item i) => Tribute(g, npc) is { Length: > 0 } t
        ? $"{t}×{Units(i)}" : $"{Price(g, npc, i)}G";
    public static int Sale(Item i) => i.Identified ? Math.Max(1, i.Price / 2) : 3;

    public static bool Buy(Game g, Actor npc, Item item)
    {
        if (Justice.Refuses(g, npc)) return Fail(g, "手配中のあなたには品物を売ってくれない。");
        if (Markets.Fixed(npc)) return Pay(g, npc, item);
        if (npc.Role != Role.Merchant || !npc.Bag.Contains(item) || Markets.Unpaid(item) || !CanSpeak(g, npc)) return false;
        Actor p = g.Player;
        string cost = Cost(g, npc, item);
        if (Tribute(g, npc) is { Length: > 0 } tribute)
        {
            var payment = p.Bag.Where(i => i.Kind == Kind.Material && !Markets.Unpaid(i) && !i.Stolen && i.Name == tribute).Take(Units(item)).ToList();
            if (payment.Count != Units(item)) return Fail(g, $"交換には{cost}が必要。");
            if (!CanCarry(p, [item], payment)) return Fail(g, Inventory.Full);
            foreach (Item i in payment) p.Bag.Remove(i);
        }
        else
        {
            int amount = Price(g, npc, item);
            if (p.Gold < amount) return Fail(g, "金貨が足りない。");
            if (!CanCarry(p, [item])) return Fail(g, Inventory.Full);
            p.Gold -= amount;
            npc.Gold += amount;
        }
        npc.Bag.Remove(item);
        PractiseTrade(g);
        p.Bag.Add(item);
        if (item.Rarity == Rarity.Unique) Archive(g, item);
        g.Log($"{cost}で{item.Label}を手に入れた。");
        return true;
    }

    public static bool Sell(Game g, Actor npc, Item item)
    {
        if (Justice.Refuses(g, npc)) return Fail(g, "手配中のあなたからは品物を買い取らない。");
        if (npc.Role != Role.Merchant || !g.Player.Bag.Contains(item) || !CanSpeak(g, npc)) return false;
        if (Markets.Unpaid(item)) return Fail(g, "先に商品の代金を支払おう。");
        if (item.Stolen) return Fail(g, "盗品は買い取れない。盗賊ギルドなら引き取るかもしれない。");
        if (item.Kind == Kind.Blood) return Fail(g, "この血は売れない。");
        if (item.Contents.Count > 0) return Fail(g, "中身のある容器は売れない。先に品物を取り出そう。");
        if (Tribute(g, npc).Length > 0) return Fail(g, "ここでは金貨を扱わない。");
        int amount = Sale(item);
        g.Player.Bag.Remove(item);
        g.Player.Gold += amount;
        PractiseTrade(g);
        Markets.Display(g, npc, item);
        g.Log($"{item.Label}を {amount}G で売った。");
        return true;
    }
}
