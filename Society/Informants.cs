namespace Resanagia;

public partial class Actor
{
    public bool Informant;
    public List<FieldNote> FieldNotes = [];

}

public sealed record FieldNote(string Topic, string Title, string Text);
internal enum Intelligence { Hearsay, Investigation, Lesson }

public static partial class Society
{
    // The innkeeper, recruit and broker must all be reachable from the door.
    // In narrow bars, carve an alcove out of the facade beside the threshold.
    internal static void SeatInformant(Game g, Site town)
    {
        var host = g.Actors.Find(a => a.SiteId == town.Id && a.Facility == Facility.Tavern && a.Role == Role.Merchant);
        if (host == null || g.Actors.Any(a => a.SiteId == town.Id && a.Informant)) return;
        var door = g.Cells(town, 0).First(c => c.Tile.Terrain == Terrain.Door &&
            Math.Abs(c.X - host.HomeX) + Math.Abs(c.Y - host.HomeY) == 1);
        int dx = host.HomeX - door.X, dy = host.HomeY - door.Y;
        var seats = from inside in new[] { 1, 0 }
                    from side in new[] { 1, -1 }
                    let fx = door.X + dy * side
                    let fy = door.Y - dx * side
                    where g.At(fx + dx, fy + dy).Facility == Facility.Tavern
                    let x = fx + dx * inside
                    let y = fy + dy * inside
                    where g.At(x, y).ShelfId == 0 && g.Occupant(x, y, 0) == null && g.Player.Distance(x, y, 0) > 0
                    select (x, y);
        var spot = seats.First();
        var seat = g.Pin(spot.x, spot.y);
        seat.Terrain = Terrain.Floor;
        seat.Facility = Facility.Tavern;
        uint state = g.State;
        try
        {
            g.State = WorldGen.Sample(g.Seed, town.Id, 721) | 1u;
            var a = Person(g, town, spot.x, spot.y, Role.Resident, Facility.Tavern);
            a.Informant = true;
            a.Color = 0xffc862;
            a.Background = "旅人から各地の噂や暮らしの知恵を買い集めている。";
        }
        finally { g.State = state; }
    }

    static bool Broker(Game g, Actor a, int price) =>
        g.Player.Alive && a.Informant && a.Facility == Facility.Tavern && !a.Detained && CanSpeak(g, a)
        && (g.Player.Gold >= price || Fail(g, $"情報屋に払う {price} G が足りない。"));

    internal static bool Appraise(Game g, Actor a, Item i)
    {
        if (!Broker(g, a, 5) || (!g.Player.Bag.Contains(i) && !Equipped(g.Player).Contains(i)) ||
            i.Identified || Markets.Unpaid(i)) return false;
        g.Player.Gold -= 5;
        a.Gold += 5;
        return Reveal(g, i);
    }

    internal static int Fee(Intelligence offer) => offer switch
    {
        Intelligence.Hearsay => 3,
        Intelligence.Investigation => 20,
        _ => 8
    };

    internal static bool BuyInformation(Game g, Actor a, Intelligence offer)
    {
        var p = g.Player;
        int price = Fee(offer);
        if (!Broker(g, a, price)) return false;

        if (offer == Intelligence.Lesson)
        {
            var note = TeachTip(g);
            if (note == null) return Fail(g, "今は新しく教えられる知恵がない。");
            p.FieldNotes.Add(note with { Text = note.Text + $"\n\n情報屋   {a.DisplayName(g)}    {g.Site(a.SiteId)?.Name}" });
            g.Log($"「{note.Title}」を覚えた。[J] → [Tab] 2回で生活の知恵を確認。");
        }
        else
        {
            bool cheap = offer == Intelligence.Hearsay;
            var pool = g.Rumors.Where(r => !r.Obsolete && r.Level < (cheap ? 1 : 3)).ToArray();
            if (pool.Length == 0) return Fail(g, "今はその値段で売れる新しい噂がない。");
            var rumor = g.Pick(pool);
            rumor.Level = cheap ? 1 : rumor.Level == 2 || g.Roll(5) != 0 ? 3 : 2;
            if (!rumor.Sources.Contains(a.Id)) rumor.Sources.Add(a.Id);
            string quality = rumor.Level switch { 1 => "曖昧", 2 => "明確", _ => "確実" };
            g.Log($"情報屋【{quality}】{rumor.DisplayName(g)}   [J] 情報一覧");
            g.Log(RumorText(g, rumor));
        }
        p.Gold -= price;
        a.Gold += price;
        return true;
    }

    static FieldNote? TeachTip(Game g)
    {
        var p = g.Player;
        // Pick a subject first so the large wild flora collection doesn't crowd out recipes.
        var lessons = new List<Func<FieldNote>>();
        var seen = p.FieldNotes.Select(n => n.Topic).ToHashSet();
        var plants = g.Plants.Where(b => !seen.Contains(b.Id)).ToArray();
        if (plants.Length != 0) lessons.Add(() =>
        {
            var plant = g.Pick(plants);
            return new(plant.Id, "植物誌    " + plant.Name, Flora.Describe(plant));
        });
        var food = Cooking.Current(g).Where(r => !p.KnownRecipes.Contains(r.Id)).ToArray();
        if (food.Length != 0) lessons.Add(() =>
        {
            var r = g.Pick(food);
            p.KnownRecipes.Add(r.Id);
            var d = Cooking.Definition(r);
            return new(r.Id, "料理    " + d.Name, $"{r.Year}年  {r.Place}の料理\n{Cooking.Ingredients(d)}\n\n[Shift+F] 食材と料理で作れる。");
        });
        foreach (var kind in new[] { Kind.Potion, Kind.Book })
        {
            var plans = Discipline.Plans(g, kind).Where(r => !Smithing.Knows(p, r)).DistinctBy(r => r.Lesson).ToArray();
            if (plans.Length == 0) continue;
            lessons.Add(() =>
            {
                var plan = g.Pick(plans);
                p.Blueprints.Add(plan.Lesson);
                string name = plan.Binding ? "製本    " + plan.Spell : "製薬    " + plan.Name;
                string costs = string.Join(" ＋ ", plan.Costs.Select(c => $"{c.Part.Name} × {c.Amount}"));
                return new(plan.Lesson, name, $"作業台    {plan.Bench.Name}\n{plan.Name}\n{costs}\n\n" +
                    (plan.Binding ? "同じ術の巻物の書き方も覚えた。\n" : "") + "[Shift+F] で製法を確認できる。");
            });
        }
        return lessons.Count == 0 ? null : g.Pick(lessons)();
    }
}
