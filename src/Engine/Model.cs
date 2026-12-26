using System.Text.Json.Serialization;

namespace Resanagia;

public enum Biome { Grass, Forest, Jungle, Mountain, Snow, Alpine, Desert, Lava, Volcano, Ocean }
public enum Terrain { Ground, Grass, Tree, Berry, Rock, Water, Fall, Oasis, Lava, Road, Wall, Floor, Door, Bridge, Stairs, Chasm, Cliff, Sea }
public enum Facility { None, Home, Tavern, Smith, Magic, Market, Inn, Hall, Barracks, Temple, Church }
public enum SiteKind { Town, Village, Slum, Tribe, Ruin, Dungeon, Tower, Fort, Lair }
public enum Role { Player, Resident, Guard, Merchant, Recruit, Captive, Animal, Monster, Beast, Demon, Giant, Boss }
public enum Diet { None, Herbivore, Carnivore, Omnivore }
public enum Kind { Weapon, Armor, Potion, Book, Scroll, Food, Torch, Material, Blood, Container, Arrow, Sign, Cage, Corpse, Ingredient, Tool, Resource, Seed, Wand, Gold, Journal, Manual }
public enum Rarity { Common, Uncommon, Rare, Epic, Legendary, Unique }

public partial class Tile
{
    // Most underground tiles only need terrain and an owning site.
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public Biome Biome;
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public Terrain Terrain;
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public int Height;
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public int Depth;
    public bool Aquatic => Depth > 0 && Terrain is Terrain.Sea or Terrain.Water;
    public int SiteId; // 0 = wilderness
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public Facility Facility;
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public bool Seen;
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public bool Up, Down;
    public bool Open => Terrain is Terrain.Chasm or Terrain.Cliff;
    public bool Walkable => !Open && Terrain is not (Terrain.Wall or Terrain.Rock or Terrain.Fall);
}
public partial class Site
{
    public int Id, X, Y, NationId, Type, Difficulty, Founded, Ruined;
    public int MinZ, MaxZ;
    public int EndZ => MinZ < 0 ? MinZ : MaxZ;
    public string Origin = "";
    public string Name = "", Description = "", Tribute = "";
    public SiteKind Kind;
    public bool IsTown => Ruined == 0 && Kind is SiteKind.Town or SiteKind.Village or SiteKind.Slum or SiteKind.Tribe;
    public bool Discovered, PlayerFounded;
}
public partial class Nation
{
    public int Id, Founded, Ruined;
    public string PolityId = "";
    public string Name = "";
    public List<int> Wars = [];
}
public record Chronicle(int Year, string Text, int SiteId = 0, int ItemId = 0, int DecorId = 0, bool IsRuin = false);
public partial class Actor
{
    public int Id, X, Y, Z, HomeX, HomeY, HomeZ, SiteId;
    public string Name = "", Species = "", Description = "", Background = "", Age = "", Resist = "";
    public char Glyph = '@';
    public int Color = 0xEEEEEE; // 0xRRGGBB
    public Role Role;
    public Facility Facility;
    public Diet Diet;
    public List<string> Skills = [];
    public int[] Hp = [25, 40, 20, 20, 25, 25], MaxHp = [25, 40, 20, 20, 25, 25];
    public int Mp = 20, MaxMp = 20, Hunger = 100, Attack = 7, Defense = 2, MinTemp = -5, MaxTemp = 36;
    public int Affinity, Sleep, Torch, Knowledge;
    public bool Hostile, Companion, NightShift, Dead;
    internal bool CanBePet => Role is Role.Animal or Role.Monster or Role.Beast or Role.Demon or Role.Giant;
    public Item? Weapon, Armor;
    public List<Item> Bag = [];
    public bool Alive => !Dead && Hp[0] > 0 &&
        (Hp[1] > 0 && (BrainSlot < 0 || Hp[BrainSlot] > 0) && (NeckSlot < 0 || Hp[NeckSlot] > 0) &&
            PartRules.Survives(this) || HeadOnly);
    public int Distance(int x, int y) => Math.Max(Math.Abs(X - x), Math.Abs(Y - y));
    public int Distance(int x, int y, int z) => z == Z ? Distance(x, y) : int.MaxValue;
    public int Distance(Actor other) => Distance(other.X, other.Y, other.Z);
}
public partial class Item
{
    public string BaseId = "", MaterialId = "", Origin = "";
    public int Id, Power, MaterialBonus, Durability = 100, Price, Year, X, Y, Z;
    public string Name = "", Appearance = "", Recipe = "", Effect = "", Material = "";
    public Kind Kind;
    public Rarity Rarity;
    public bool Identified;
    public string Label => Enhancement == 0 ? ItemPrefixes.Label(this) : $"{ItemPrefixes.Label(this)} +{Enhancement}";
}
public partial class Rumor
{
    public string Name = "", Detail = "";
    public int ActorId, ItemId, SiteId, X, Y, Z, Level;
    public bool Obsolete;
    public List<int> Sources = [];
}
public enum LogTone : byte { Normal, Danger, Notice, Recovery }

public partial class Game
{
    public string[] ContentOrder = [];
    public const int W = 100_000, H = 100_000, MinZ = -100, MaxZ = 100;
    public const int MinutesPerTurn = 2;
    public const int TurnsPerHour = 60 / MinutesPerTurn;
    public const int TurnsPerDay = 24 * TurnsPerHour;
    public const int TurnsPerYear = 120 * TurnsPerDay;
    public int Seed, Year = 1, Day = 0, Minute = 480, Generation = 1; // Day 0..119, minute of day
    public long Turn;
    // A two-minute tick can cross, rather than land on, a five- or fifteen-minute boundary.
    internal bool CrossedMinutes(int period) => Turn * MinutesPerTurn % period < MinutesPerTurn;
    internal bool HungerTick => CrossedMinutes(20);
    public string Name = "";
    public int NextId = 1;
    public int Id() => NextId++;
    public static string LevelName(int z) => z == 0 ? Loc.T("Text.Model.LevelName.01") : z < 0 ? Loc.T("Text.Model.LevelName.02", -z) : Loc.T("Text.Model.LevelName.03", z + 1);
    public List<Site> Sites = [];
    public List<Chronicle> History = [];
    public List<Nation> Nations = [];
    public Actor Player = new() { Role = Role.Player };
    public List<Actor> Actors = []; // EXCLUDES Player
    public List<Item> Ground = [], Catalog = [];
    public List<Rumor> Rumors = [];
    public List<string> Messages = [];
    public List<LogTone> MessageTones = [];
    public bool Won;
    public uint State = 1;
    public int Roll(int max) { uint n = State; n ^= n << 13; n ^= n >> 17; n ^= n << 5; State = n; return max <= 1 ? 0 : (int)(n % (uint)max); }
    public int Roll(int min, int max) => min + Roll(max - min); // exclusive
    public T Pick<T>(IList<T> list) => list[Roll(list.Count)];
    public bool Inside(int x, int y) => x >= 0 && y >= 0 && x < W && y < H;
    public IEnumerable<(int X, int Y, Tile Tile)> Cells(Site site, int z)
    {
        int rx = site.RadiusX, ry = site.RadiusY;
        for (int y = site.Y - ry; y <= site.Y + ry; y++)
            for (int x = site.X - rx; x <= site.X + rx; x++)
                if (At(x, y, z) is { } t && t.SiteId == site.Id) yield return (x, y, t);
    }
    public Site? Site(int id) => id == 0 ? null : Sites.FirstOrDefault(s => s.Id == id);
    public Actor? Occupant(int x, int y, int z = 0) => Actors.FirstOrDefault(a => a.Alive && a.X == x && a.Y == y && a.Z == z);
    public void Log(string text) => Log(text, LogTone.Normal);
    public void Log(string text, LogTone tone)
    {
        if (string.IsNullOrWhiteSpace(text)) return;
        // Mods may clear the public plain-text history between generations.
        if (MessageTones.Count != Messages.Count)
        {
            MessageTones.Clear();
            MessageTones.AddRange(Enumerable.Repeat(LogTone.Normal, Messages.Count));
        }
        Messages.Add(text);
        MessageTones.Add(tone);
        if (Messages.Count <= 1000) return;
        Messages.RemoveAt(0);
        MessageTones.RemoveAt(0);
    }
}

