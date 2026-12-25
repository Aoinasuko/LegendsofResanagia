namespace Resanagia;

public partial class Actor
{
    // A named individual of an ordinary species, never the victory target (Role.Boss).
    public bool IsBoss;
    public int BossYear;
}

public partial class Game
{
    // Exists only between the history simulation and population of the finished map.
    internal readonly List<BossBirth> BossBirths = [];
}

internal sealed record BossBirth(CreatureDefinition Type, string Name, Site Home, int Year)
{
    internal static Queue<(int Year, CreatureDefinition Type)> Schedule(Game g)
    {
        var species = CreatureDefinitions.Monsters.Concat(CreatureDefinitions.Wildlife.SelectMany(row => row))
            .Where(d => d.Boss).DistinctBy(d => (d.Role, d.Name));
        return new(species.Select(d => (Year: ModApi.RandomFor(g, "Boss.Year." + d.Name, (int)d.Role, 0).Next(1, 501), Type: d))
            .OrderBy(entry => entry.Year));
    }

    internal static void Yearly(Game g, Queue<(int Year, CreatureDefinition Type)> schedule)
    {
        while (schedule.TryPeek(out var next) && next.Year <= g.Year)
        {
            // Only sites already built in this year are eligible. Leave the dragon,
            // occupied strongholds and inhabited wizard towers to their own rules.
            // A small floor may have no cell three spaces from its stairs.
            var homes = g.Sites.Where(s => s.Kind is SiteKind.Dungeon or SiteKind.Fort or SiteKind.Tower &&
                s.StrongholdId == "" && s.Mountainside == MountainDen.None && !s.Wizard && s.Ruined == 0 && !StructureCatalog.Definition(s.Type).Small).ToArray();
            if (homes.Length == 0) return;
            var type = schedule.Dequeue().Type;
            var rng = ModApi.RandomFor(g, "Boss.Home." + type.Name, (int)type.Role, g.Year);
            var home = homes.OrderBy(s => g.BossBirths.Count(b => b.Home == s))
                .ThenBy(s => Math.Abs(s.Difficulty - type.Tier)).ThenBy(_ => rng.Next()).First();
            string name = type.BossName;
            if (name.Length == 0)
            {
                var used = g.BossBirths.Select(b => b.Name).Concat(schedule.Select(e => e.Type.BossName))
                    .Append(CreatureDefinitions.Special[Role.Boss].Title).Append(type.Name).ToHashSet();
                name = Sim.UniqueName(rng, used);
            }
            g.BossBirths.Add(new(type, name, home, g.Year));
            string species = Loc.Xml("Creatures", type.Name, "name", type.Name);
            string title = type.BossName.Length == 0 ? name : Loc.Xml("Creatures", type.Name, "bossName", name);
            g.History.Add(new(g.Year, Loc.T("Boss.Birth." + rng.Next(1, 4), species, title, home.Name), home.Id));
        }
    }

    internal static void PlaceAll(Game g)
    {
        if (g.BossBirths.Count == 0) return;
        var occupied = g.Actors.Where(a => a.Alive).Select(a => (a.X, a.Y, a.Z)).ToHashSet();
        foreach (var birth in g.BossBirths)
        {
            var site = birth.Home;
            var floors = Enumerable.Range(site.MinZ, site.MaxZ - site.MinZ + 1).OrderBy(z => Math.Abs(site.EndZ - z));
            bool placed = false;
            foreach (int z in floors)
            {
                var cells = g.Cells(site, z).ToArray();
                var stairs = cells.Where(c => c.Tile.Up || c.Tile.Down).ToArray();
                var room = cells.Where(c => c.Tile.Walkable && !c.Tile.Aquatic && !c.Tile.Open &&
                    c.Tile.Trap == null && c.Tile.Terrain is not (Terrain.Lava or Terrain.Stairs or Terrain.Door) &&
                    !occupied.Contains((c.X, c.Y, z)) && !g.At(c.X, c.Y, z + 1).Open &&
                    stairs.All(s => Math.Max(Math.Abs(s.X - c.X), Math.Abs(s.Y - c.Y)) >= 3)).ToArray();
                if (room.Length == 0) continue;
                var cell = room[ModApi.RandomFor(g, "Boss.Cell." + birth.Name, site.Id, z).Next(room.Length)];
                Sim.Create(g, birth.Type, cell.X, cell.Y, site.Id, z, birth);
                occupied.Add((cell.X, cell.Y, z));
                placed = true;
                break;
            }
            if (!placed) throw new InvalidDataException($"ボス「{birth.Name}」を配置できる床が{site.Name}にありません。");
        }
        g.BossBirths.Clear();
    }

    internal void Apply(Actor actor)
    {
        actor.Name = Name;
        actor.IsBoss = true;
        actor.BossYear = Year;
        actor.Hostile = true;
        actor.Affinity = -100;
        for (int i = 0; i < actor.MaxHp.Length; i++)
            actor.Hp[i] = actor.MaxHp[i] *= 2;
        actor.Mp = actor.MaxMp += actor.MaxMp / 2;
        actor.Attack += Math.Max(2, actor.Attack / 2);
        actor.Defense += Math.Max(1, actor.Defense / 2);
    }
}
