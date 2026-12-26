namespace Resanagia;

public sealed class BandCamp
{
    public int Id, X, Y, WatchX, WatchY, NationId, Year, WarningId, MountainSiteId;
    public string Name = "", Origin = "";
    public bool Destroyed;
    public List<Item> Spoils = [];
}

// The ground holds the actual equipment. A body only refers to the IDs of
// discarded equipment, never to equipment somebody has since taken away.
public record Remains(int X, int Y, int Z, long Turn, string Name, bool Hero, List<int> Items);

internal static partial class Roads
{
    static Actor Wanderer(Game g, RoadPoint pos, Role role, string title, string background, int band = 0, int caravan = 0)
    {
        var a = new Actor
        {
            Role = role,
            Id = g.Id(),
            X = pos.X,
            Y = pos.Y,
            HomeX = pos.X,
            HomeY = pos.Y,
            BandId = band,
            CaravanId = caravan,
            Background = background
        };
        var rng = new Random(unchecked(g.Seed * 7771 + a.Id));
        string[] first = ["ルク", "リラ", "サン", "モル", "ザハ", "フェ", "ゼル", "ハル", "トア", "グラ", "ミア", "ソル"];
        string[] last = ["メル", "ザ", "ス", "ド", "ン", "ルカ", "ノア", "ドゥ", "リア", "ルナ", "セル", "ム"];
        string name = title + "・" + first[rng.Next(first.Length)] + last[rng.Next(last.Length)];
        a.Name = name;
        for (int n = 2; g.Actors.Any(t => t.Name == a.Name); n++) a.Name = name + n;
        CreatureDefinition type;
        if (role == Role.Animal)
        {
            var animals = CreatureDefinitions.Wildlife.SelectMany(row => row);
            type = animals.FirstOrDefault(s => s.Name == "マスタング") ?? animals.First(s => s.Diet == Diet.Herbivore);
            type.Apply(a);
            a.Description = "交易品の革袋を背負っている。";
            a.Color = Ink.Dim;
            Family.Wild(g, a);
        }
        else
        {
            var races = CreatureDefinitions.Residents;
            var race = band == 0 ? races[rng.Next(races.Length)] :
                races.FirstOrDefault(r => r.Type.Name == "人間") ?? races[0];
            type = race.Type;
            type.Apply(a);
            a.Description = rng.Next(3) switch { 0 => "眉に古傷のある旅人。", 1 => "琥珀の目、手縫いの外套。", _ => "日焼けした顔、長い三つ編み。" };
            a.Hostile = band != 0;
            a.Attack = band != 0 ? 5 : role == Role.Merchant ? 6 : 10;
            a.Defense = role == Role.Resident ? 5 : 2;
            a.Color = band != 0 ? Ink.Coral : role == Role.Merchant ? Ink.Gold : Ink.Sky;
            a.Gold = role == Role.Merchant ? 500 : rng.Next(5, 22);
            a.Knowledge = role == Role.Merchant ? 2 : 1;
            Family.Person(g, a);
        }
        ItemLevels.Spawn(g, a, role != Role.Animal, type);
        Speeds.Assign(g, a);
        if (g.WildWorld) Tactics.Supply(g, a);
        g.AddInhabitant(a);
        return a;
    }

    static bool Available(Game g, int x, int y) =>
        g.Player.Distance(x, y, 0) != 0 && g.Occupant(x, y) == null &&
        g.At(x, y) is { Walkable: true, Aquatic: false, Up: false, Down: false, Terrain: not Terrain.Lava };

    static void Recruit(Game g, BandCamp camp)
    {
        foreach (int dx in new[] { -1, 1, 0 })
        {
            int x = camp.X + dx, y = camp.Y + 1;
            if (!Available(g, x, y)) continue;
            Wanderer(g, new(x, y), Role.Monster, camp.Name, camp.Origin, band: camp.Id);
            return;
        }
    }

    // Place a guarded courtyard to the side of the actual highway. Leave a
    // narrow trail to it, without filling water, changing a ruin or sealing a gate.
    static bool BuildCamp(Game g, TradeWay way, Nation? fallen, int index)
    {
        var rng = new Random(unchecked(g.Seed * 6277 + index * 311 + way.B));
        for (int attempt = 0; attempt < 12; attempt++)
        {
            int segment = rng.Next(way.Points.Count - 1);
            var start = way.Points[segment];
            var end = way.Points[segment + 1];
            int span = start.Distance(end);
            if (span < 80) continue;
            int offset = rng.Next(40, Math.Min(110, span - 39));
            var watch = start.Toward(end, offset);
            int side = rng.Next(2) == 0 ? 1 : -1;
            int dx = start.X == end.X ? side : 0, dy = start.Y == end.Y ? side : 0;
            int x = watch.X + dx * 7, y = watch.Y + dy * 7;
            if (Construction.Occupies(g, x, y, 7, 7) || Mining.Protected(g, x, y, 7, 7)) continue;
            if (!FreeRoad(g, watch.X, watch.Y) || g.Camps.Any(c => Math.Max(Math.Abs(c.X - x), Math.Abs(c.Y - y)) < 70) ||
                g.Sites.Any(s => Math.Max(Math.Abs(x - s.X), Math.Abs(y - s.Y)) < 30) ||
                g.Player.Distance(x, y, 0) <= 12 || g.Actors.Any(a => a.Alive && a.Distance(x, y, 0) <= 7)) continue;
            bool build = true;
            for (int v = y - 2; v <= y + 2; v++)
                for (int u = x - 3; u <= x + 3; u++)
                    if (g.At(u, v) is { Aquatic: true } or { Open: true } or { SiteId: not 0 } or
                        { Terrain: Terrain.Road or Terrain.Bridge or Terrain.Lava or Terrain.Fall }) build = false;
            for (int j = 1; j <= 4; j++)
                if (g.At(watch.X + j * dx, watch.Y + j * dy) is { Aquatic: true } or { Open: true } or
                    { SiteId: not 0 } or { Terrain: Terrain.Lava or Terrain.Fall }) build = false;
            if (!build) continue;

            string[] colors = ["緋", "琥珀", "蒼", "漆黒", "白銀", "灰", "黄昏", "群青"];
            string[] tokens = ["牙", "梟", "蠍", "鎖", "爪", "狼", "鴉", "角"];
            string title = index % 2 == 0 ? "盗賊団" : "山賊団";
            string name = colors[rng.Next(colors.Length)] + "の" + tokens[rng.Next(tokens.Length)] + title;
            if (g.Camps.Any(c => c.Name == name)) name = g.Site(way.A)!.Name + name;
            string location = Game.BearingFrom(watch.X, watch.Y, x, y);
            var camp = new BandCamp
            {
                Id = g.Id(),
                X = x,
                Y = y,
                WatchX = watch.X,
                WatchY = watch.Y,
                NationId = fallen?.Id ?? 0,
                Name = name,
                Year = Math.Max(way.Year, fallen?.Ruined ?? way.Year),
                Origin = (fallen == null ? "流浪の脱走兵" : $"{fallen.Ruined}年に滅びた{fallen.Name}の残党") +
                    $"が集まり、{way.Name}から{location}の地に根城を築いた。"
            };
            int height = g.At(watch.X, watch.Y).Height;
            for (int j = 1; j <= 4; j++)
            {
                var trail = g.Pin(watch.X + j * dx, watch.Y + j * dy);
                trail.Terrain = Terrain.Road;
                trail.Height = height;
            }
            for (int v = -2; v <= 2; v++)
                for (int u = -3; u <= 3; u++)
                {
                    var t = g.Pin(x + u, y + v);
                    t.Height = height;
                    t.Terrain = (u, v) == (-3 * dx, -2 * dy) ? Terrain.Door :
                        Math.Abs(u) == 3 || Math.Abs(v) == 2 ? Terrain.Wall : Terrain.Floor;
                }
            g.Pin(x, y).BandId = camp.Id;
            g.Camps.Add(camp);
            g.History.Add(new(camp.Year, $"〈{name}の蜂起〉{camp.Origin}", way.A));
            Write(g, watch, "街道の警告札", $"{name}の根城はここから{location}。\n旗のそばで [Shift+B] を押して根城を崩せ。");
            camp.WarningId = g.Ground.Find(i => i.X == watch.X && i.Y == watch.Y && i.Z == 0 && i.Name == "街道の警告札")?.Id ?? 0;
            Recruit(g, camp);
            Recruit(g, camp);
            return true;
        }
        return false;
    }

    internal static void FoundBands(Game g)
    {
        int prior = g.Camps.Count;
        int target = prior == 0 ? 4 : prior + 1;
        var lost = g.Nations.Where(n => n.Ruined > 0 && (prior == 0 || n.Ruined == g.Year && !g.Camps.Any(c => c.NationId == n.Id)))
            .OrderByDescending(n => n.Ruined).ToList();
        if (prior > 0 && lost.Count == 0) return;
        var routes = g.Ways.Where(w => g.Site(w.A)!.IsTown && g.Site(w.B)!.IsTown)
            .OrderBy(w => w.A == g.Sites[0].Id ? 0 : 1).ThenBy(w => w.Length).ToList();
        foreach (var way in routes)
        {
            int made = g.Camps.Count - prior;
            if (g.Camps.Count >= target) break;
            BuildCamp(g, way, lost.Count > 0 ? lost[made % lost.Count] : null, g.Camps.Count);
        }
    }

    static void Reinforce(Game g)
    {
        foreach (var camp in g.Camps.Where(c => !c.Destroyed))
        {
            if (g.Actors.Count(a => a.Alive && a.BandId == camp.Id && !a.Detained) >= 2 ||
                g.Player.Distance(camp.X, camp.Y, 0) <= 8) continue;
            Recruit(g, camp);
        }
    }

    public static void OnDeath(Game g, Actor victim)
    {
        if (victim.CaravanId != 0) LeaveCaravan(g, victim);
        var items = Society.Equipped(victim).Concat(victim.Bag).Where(i =>
            i.Kind is Kind.Weapon or Kind.Armor && i.ShopId == 0).Select(i => i.Id).ToList();
        if (items.Count > 0)
            g.Corpses.Add(new(victim.X, victim.Y, victim.Z, g.Turn, victim.Name, victim == g.Player, items));
    }

    internal static bool Recover(Game g, Actor robber, Remains body, bool succession = false)
    {
        if (robber.Distance(body.X, body.Y, body.Z) > (succession ? 8 : 1) || robber.BandId == 0 || robber.Detained) return false;
        var gear = g.Ground.Where(i => body.Items.Contains(i.Id) && i.X == body.X && i.Y == body.Y && i.Z == body.Z &&
            i.ShopId == 0 && i.Kind is Kind.Weapon or Kind.Armor).ToArray();
        body.Items.Clear();
        foreach (var item in gear)
        {
            g.Ground.Remove(item);
            item.Stolen |= !body.Hero;
            robber.Bag.Add(item);
        }
        if (gear.Length > 0 && (body.Hero || Sim.CanSee(g, body.X, body.Y, body.Z)))
            g.Log(Loc.T("Log.Bandits.Recover.01", robber.DisplayName(g), body.Name));
        return gear.Length > 0;
    }

    internal static void Bury(Game g, Actor robber, BandCamp camp, bool succession = false)
    {
        if (camp.Destroyed || !succession && robber.Distance(camp.X, camp.Y, 0) > 1 || robber.BandId != camp.Id) return;
        foreach (var item in robber.Bag.Where(i => i.Kind is Kind.Weapon or Kind.Armor).ToList())
        {
            robber.Bag.Remove(item);
            camp.Spoils.Add(item);
        }
        if (Sim.CanSee(g, camp.X, camp.Y, 0)) g.Log(Loc.T("Log.Bandits.Bury.01", robber.DisplayName(g)));
    }

    public static bool Destroy(Game g, BandCamp camp)
    {
        if (camp.Destroyed || g.Player.Distance(camp.X, camp.Y, 0) > 1) return false;
        if (g.Actors.Any(a => a.Alive && !a.Detained && a.BandId == camp.Id && a.Distance(camp.X, camp.Y, 0) <= 12))
        {
            g.Log(Loc.T("Log.Bandits.Destroy.01"));
            return false;
        }
        camp.Destroyed = true;
        g.At(camp.X, camp.Y).BandId = 0;
        if (camp.WarningId != 0 && g.Ground.Find(i => i.Id == camp.WarningId) is { } sign &&
            sign.Inscription.StartsWith(camp.Name, StringComparison.Ordinal))
            sign.Inscription = $"{g.Year}年、{g.Player.Name}が{camp.Name}を討伐。安心してお通りください。";
        // A mountain camp is part of a dungeon. Its tunnels and stairs survive the raid.
        if (camp.MountainSiteId == 0)
            for (int y = camp.Y - 2; y <= camp.Y + 2; y++)
                for (int x = camp.X - 3; x <= camp.X + 3; x++)
                    g.At(x, y).Terrain = Terrain.Ground;
        foreach (var item in camp.Spoils)
        {
            (item.X, item.Y, item.Z) = (camp.X, camp.Y, 0);
            g.Ground.Add(item);
        }
        camp.Spoils.Clear();
        foreach (var survivor in g.Actors.Where(a => a.Alive && !a.Detained && a.BandId == camp.Id))
        {
            foreach (var gear in survivor.Bag.Where(i => i.Kind is Kind.Weapon or Kind.Armor).ToList())
            {
                survivor.Bag.Remove(gear);
                (gear.X, gear.Y, gear.Z) = (camp.X, camp.Y, 0);
                g.Ground.Add(gear);
            }
            survivor.Hostile = false;
            survivor.BandId = 0;
            survivor.Role = Role.Resident;
            survivor.Pursuit = null;
            survivor.Background = "根城を失い、足を洗った元山賊。";
            survivor.HomeX = survivor.X;
            survivor.HomeY = survivor.Y;
        }
        WorldGen.Record(g, "掃討戦", $"{g.Player.Name}が{camp.Name}の根城を壊し、街道に平穏が戻った。");
        g.Log(Loc.T("Log.Bandits.Destroy.02", camp.Name));
        return true;
    }
}
