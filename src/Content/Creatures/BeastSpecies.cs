using System.Text.Json.Serialization;

namespace Resanagia;

public enum BeastLifestyle { Nest, Raider, Herd, Nomad }

public partial class Actor
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public BeastLifestyle Lifestyle;
    // These IDs identify a lineage and its travelling group even after the founder dies.
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public int BeastSpeciesId;
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public int BeastHerdId;
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string? BeastKind;
}

public sealed record BeastSpecies(int Id, string Name, int Year, int Day, string Origin, bool FromFlasia, BeastLifestyle Lifestyle, int Founders);

public partial class Game
{
    public List<BeastSpecies> BeastSpecies = [];
}
