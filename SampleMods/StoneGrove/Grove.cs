using Resanagia;

namespace StoneGrove;

public sealed class Smith : Material_Behavior
{
    public override void OnRefined(Game game, Actor worker, Item ore, Item product) => product.Price += 2;
}

public sealed class Tonic : Recipe_Behavior
{
    public override void OnProduced(Game game, Actor worker, IReadOnlyList<Item> inputs, IReadOnlyList<Item> products)
    {
        if (inputs.Any(i => i.BaseId == "stock-flower"))
            foreach (var item in products) item.Power += 2;
    }
}

public sealed class Lowland : Plant_Behavior
{
    public override bool Suitable(Germination site) => site.Height < 8;
}

public sealed class Blessing : Body_Behavior
{
    public override void OnChanged(Game game, Actor actor, int index, PartChange change)
    {
        if (change == PartChange.Regrown) ModApi.ApplyEffect(game, actor, "Mana", 3);
    }
}

public sealed class Shrine : Furniture_Behavior
{
    public override bool CanUse(Game game, Furnishing furniture, Actor user) => user.Mp < user.MaxMp;
}

public sealed class Meadows : Terrain_Behavior
{
    public override TerrainProfile Sample(TerrainContext context, TerrainProfile original) =>
        context.Landmass > 0 && original.Cover == Terrain.Ground ? original with { Cover = Terrain.Grass } : original;
}

public sealed class Annex : Carving_Behavior
{
    public override void Validate(IReadOnlyList<int> arguments)
    {
        if (arguments is not [1 or 2]) throw new ArgumentException("GroveAnnex は半径 1 または 2 を指定します。");
    }

    public override void Generate(CarvingContext context, IReadOnlyList<int> arguments, FloorBrush brush)
    {
        int side = context.Level % 2 == 1 ? 1 : -1;
        brush.Room(side * 3, -2, arguments[0], 1);
    }
}

public sealed class Mooring : Liquid_Behavior
{
    public override bool CanCarry(Game game, FlowHead from, FlowHead to, Actor passenger) => !passenger.Boat;
}
