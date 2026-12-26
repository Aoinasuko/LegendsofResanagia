namespace Resanagia;

public enum GuildService { Training, Magic, Fence, Custom }
internal sealed record GuildRule(string Id, string Name, GuildService Service, int Chance, int Fee, int Turns, int Stock);
public sealed record Lesson(string WeaponId, long End);

public sealed class Branch
{
    public int SiteId, Delivery;
    public string Guild = "", Order = "";
    public Kind Requested;
    public List<Item> Goods = [];
    public List<Actor> People = [];
}

public partial class Actor
{
    public List<Lesson> Lessons = [];
}

public partial class Game
{
    public List<Branch> Branches = [];
    public HashSet<int> GuildSites = [];
}

internal static class Guilds
{
    public static readonly Dictionary<string, GuildRule> Rules = [];
    public static readonly List<string> Spells = [];

    public static void Load()
    {
        Rules.Clear();
        Spells.Clear();
        var root = XmlData.Root("Guilds.xml", "Guilds");
        root.Only();
        foreach (var e in root.Elements())
        {
            if (e.Name == "Spells")
            {
                e.Only();
                foreach (var child in e.Elements())
                {
                    child.Only("name");
                    string name = child.Required("name");
                    if (child.Name != "Spell" || child.HasElements || Spells.Contains(name) ||
                        !ItemDefinitions.Spells.Contains(name) && !Spellcraft.Attack(name))
                        throw child.Error("未定義の術か重複です。");
                    Spells.Add(name);
                }
                continue;
            }
            if (e.Name != "Guild" || e.HasElements) throw e.Error("Guild または Spells を指定してください。");
            e.Only("id", "name", "service", "fee", "chance", "turns", "stock");
            var id = e.Required("id");
            var service = e.Choice<GuildService>("service");
            int turns = service == GuildService.Training ? e.Number("turns", 1, 34560) : 0;
            int stock = service == GuildService.Magic ? e.Number("stock", 1, 100) : 0;
            if (!Rules.TryAdd(id, new(id, Loc.Xml("Guilds", id, "name", e.Required("name")), service, e.Number("chance", 0, 100),
                e.Number("fee", 0, 10000), turns, stock))) throw e.Error("ギルド ID が重複しています。");
        }
        if (Rules.Count == 0 || Rules.Values.Any(r => r.Stock > Spells.Count))
            throw root.Error("支部の在庫数以上の術とギルドの定義が必要です。");
    }

    public static IEnumerable<Branch> Branches(Game g, Site s) =>
        g.Branches.Where(b => b.SiteId == s.Id && s.IsTown && Rules.ContainsKey(b.Guild));

    public static void Generate(Game g)
    {
        var first = g.Sites.FirstOrDefault(s => s.IsTown);
        foreach (var s in g.Sites.Where(s => s.IsTown && !g.GuildSites.Contains(s.Id)))
        {
            g.GuildSites.Add(s.Id);
            var rng = new Random(unchecked(g.Seed ^ (s.Id * 4933)));
            foreach (var rule in Rules.Values)
            {
                if (first != s && rng.Next(100) >= rule.Chance) continue;
                var branch = new Branch { SiteId = s.Id, Guild = rule.Id };
                g.Branches.Add(branch);
                Restock(g, branch, rule, rng);
            }
        }
    }

    public static IEnumerable<string> Catalogue(Game g) =>
        Discipline.Spells(g).OrderByDescending(f => f.Year).Select(f => f.Name).Concat(Spells);

    static IEnumerable<string> Selection(Game g, Branch b, Random rng, int slots)
    {
        // Prioritize discoveries of this settlement, then studies from
        // abroad. Keep a share of the stock for traditional spells.
        var studies = Discipline.Spells(g).Where(f => f.Name != b.Order)
            .OrderByDescending(f => f.SiteId == b.SiteId).ThenBy(_ => rng.Next())
            .Take((slots * 2 + 2) / 3).Select(f => f.Name);
        return studies.Concat(Spells.Where(s => s != b.Order).OrderBy(_ => rng.Next())).Take(slots);
    }

    static void Restock(Game g, Branch b, GuildRule rule, Random rng)
    {
        b.Delivery = Markets.Date(g) + rng.Next(5, 8);
        if (rule.Service == GuildService.Magic)
        {
            b.Goods.Clear();
            if (b.Order != "") b.Goods.Add(Spellcraft.Make(g, b.Order, b.Requested, rng.Next(1, 7)));
            foreach (var spell in Selection(g, b, rng, rule.Stock - b.Goods.Count))
                b.Goods.Add(Spellcraft.Make(g, spell, rng.Next(2) == 0 || !Discipline.CanInscribe(g, spell, Kind.Scroll) ? Kind.Book : Kind.Scroll, rng.Next(1, 7)));
            if (b.Order != "") g.Log(Loc.T("Log.Guilds.Restock.01", g.Site(b.SiteId)!.Name, rule.Name, b.Order));
            b.Order = "";
        }
        if (rule.Service == GuildService.Fence)
            while (b.People.Count < 2) b.People.Add(Society.GuildCaptive(g, b.People.Count, rng));
    }

    public static void Advance(Game g)
    {
        Generate(g);
        g.Player.Lessons.RemoveAll(l => l.End <= g.Turn);
        foreach (var b in g.Branches)
        {
            if (b.Delivery > Markets.Date(g) || g.Site(b.SiteId)?.IsTown != true || !Rules.TryGetValue(b.Guild, out var rule)) continue;
            Restock(g, b, rule, new Random(unchecked(g.Seed + b.SiteId * 21977 + Markets.Date(g))));
        }
    }

    internal static bool Available(Game g, Branch b, GuildService service) => g.Player.Z == 0 &&
        g.At(g.Player.X, g.Player.Y).SiteId == b.SiteId && g.Site(b.SiteId)?.IsTown == true &&
        !Justice.Wanted(g, b.SiteId) && g.Branches.Contains(b) && Rules[b.Guild].Service == service;

    static bool Pay(Game g, int price)
    {
        if (g.Player.Gold < price) { g.Log(Loc.T("Log.Guilds.Pay.01", price)); return false; }
        g.Player.Gold -= price;
        return true;
    }

    public static int PracticeBonus(Game g, Actor a, string id) => a.Lessons.Count(l => l.WeaponId == id && l.End > g.Turn);

    public static bool Train(Game g, Branch b, ItemDef weapon)
    {
        if (weapon.Kind != Kind.Weapon || !Available(g, b, GuildService.Training)) return false;
        var rule = Rules[b.Guild];
        if (!Pay(g, rule.Fee)) return false;
        g.Player.Lessons.Add(new(weapon.Id, g.Turn + rule.Turns));
        g.Log(Loc.T("Log.Guilds.Train.01", weapon.Name, 1 + PracticeBonus(g, g.Player, weapon.Id)));
        return true;
    }

    public static bool Order(Game g, Branch b, string spell, Kind kind)
    {
        if (!Available(g, b, GuildService.Magic) || !Catalogue(g).Contains(spell) || b.Order != "" ||
            kind is not (Kind.Book or Kind.Scroll) || !Discipline.CanInscribe(g, spell, kind) || !Pay(g, Rules[b.Guild].Fee)) return false;
        b.Order = spell;
        b.Requested = kind;
        g.Log(Loc.T("Log.Guilds.Order.03", spell, (kind == Kind.Book ? Loc.T("Log.Guilds.Order.01") : Loc.T("Log.Guilds.Order.02")), b.Delivery - Markets.Date(g)));
        return true;
    }

    public static bool Buy(Game g, Branch b, Item i)
    {
        if (!Available(g, b, GuildService.Magic) || !b.Goods.Contains(i)) return false;
        if (!Society.CanCarry(g.Player, [i])) { g.Log(Inventory.Full); return false; }
        if (!Pay(g, i.Price)) return false;
        b.Goods.Remove(i);
        g.Player.ReceiveItem(i);
        g.Log(i.Label + Loc.T("Log.Guilds.Buy.01"));
        return true;
    }

    public static int Value(Item i) => i.Stolen ? Math.Max(1, i.Price) : Society.Sale(i);
    public static bool Fence(Game g, Branch b, Item i)
    {
        if (!Available(g, b, GuildService.Fence) || Markets.Unpaid(i) || i.Kind is Kind.Blood or Kind.Gold ||
            i.Contents.Count > 0 || !g.Player.Bag.Remove(i)) return false;
        int gold = Value(i);
        b.Goods.Add(i);
        g.Player.ReceiveGold(g, gold);
        g.Log(Loc.T("Log.Guilds.Fence.01", i.Label, gold));
        return true;
    }

    public static int Price(Actor a) => Math.Max(10, (a.Attack + Society.Attack(a)) * 5 +
        (a.Defense + Society.Defense(a)) * 3 + a.MaxHp.Sum() / 10);

    public static bool Purchase(Game g, Branch b, Actor a)
    {
        if (!Available(g, b, GuildService.Fence) || !b.People.Contains(a) || !Family.OfAge(a)) return false;
        var p = g.Player;
        for (int y = p.Y - 1; y <= p.Y + 1; y++)
            for (int x = p.X - 1; x <= p.X + 1; x++)
            {
                if (p.Distance(x, y) != 1 || !g.Inside(x, y) || g.At(x, y) is not { Walkable: true, Aquatic: false } ||
                    g.Occupant(x, y) != null) continue;
                if (!Pay(g, Price(a) + Rules[b.Guild].Fee)) return false;
                b.People.Remove(a);
                a.X = a.HomeX = x; a.Y = a.HomeY = y; a.Z = a.HomeZ = 0;
                g.AddInhabitant(a);
                Detention.Bind(g, a);
                return true;
            }
        g.Log(Loc.T("Log.Guilds.Purchase.01"));
        return false;
    }
}

public static partial class Society
{
    internal static Actor GuildCaptive(Game g, int rank, Random rng)
    {
        uint saved = g.State;
        g.State = (uint)rng.Next() | 1u;
        var race = g.Pick(CreatureDefinitions.Residents).Type;
        var a = new Actor
        {
            Id = g.Id(),
            Role = Role.Resident,
            Name = $"{GivenName(g)}・{g.Pick(NamesStart)}{g.Pick(ClanEnd)}",
            Description = Loc.T("Gen.Guild", g.Pick(Skin), g.Pick(Traits)),
            Age = Family.Age(g, race.Name),
            Color = Ink.Dim,
            Background = "盗賊ギルドに身柄を売られた。"
        };
        race.Apply(a);
        Speeds.Assign(g, a);
        Family.Person(g, a);
        a.Attack = 5 + rank * 4 + rng.Next(3);
        a.Defense = 2 + rank * 2;
        a.Level = ItemLevels.BaseLevel(a, race) + rank * 10;
        CreatureGrowth.Initialize(g, a, race);
        Faiths.Assign(g, a);
        g.State = saved;
        return a;
    }
}
