using System.Xml.Linq;

namespace Resanagia;

public readonly record struct CarvingContext(int Seed, int SiteId, int Level, int Z, string DesignId);

public abstract class Carving_Behavior : DefinitionBehavior
{
    public virtual void Validate(IReadOnlyList<int> arguments) { }
    public abstract void Generate(CarvingContext context, IReadOnlyList<int> arguments, FloorBrush brush);
}

// Stage a small, bounded edit. Only replay after the handler completes.
public sealed class FloorBrush
{
    internal readonly List<Carving> Steps = [];
    internal FloorBrush() { }
    public void Join(int x, int y) => Add(new("Join", x, y));
    public void Room(int x, int y, int radiusX, int radiusY)
    {
        if (radiusX is < 1 or > 5 || radiusY is < 1 or > 4) throw new ArgumentOutOfRangeException("radius");
        Add(new("Room", x, y, radiusX, radiusY));
    }
    void Add(Carving step)
    {
        if (Steps.Count >= 64 || step.X is < -5 or > 5 || step.Y is < -4 or > 4)
            throw new InvalidOperationException("階の編集範囲または命令数が上限を超えました。");
        Steps.Add(step);
    }
}

internal sealed record CarvingCommand(Carving[]? Fragment, Carving_Behavior? Behavior)
{
    public void Expand(XElement e, string[] args, List<Carving> list)
    {
        if (Fragment != null)
        {
            if (args.Length != 1) throw e.Error($"部品 {args[0]} に引数は指定できません。");
            list.AddRange(Fragment);
            return;
        }
        if (args.Length > 9) throw e.Error("命令の引数は 8 個までです。");
        int[] values = new int[args.Length - 1];
        for (int i = 0; i < values.Length; i++)
            if (!int.TryParse(args[i + 1], out values[i]) || values[i] is < -1000 or > 1000)
                throw e.Error($"生成命令 {args[0]} の引数が不正です。");
        var arguments = Array.AsReadOnly(values);
        try { Behavior!.Validate(arguments); }
        catch (Exception ex) { throw e.Error($"{args[0]} / {ex.GetBaseException().Message}"); }
        list.Add(new(args[0]) { Behavior = Behavior, Arguments = arguments });
    }
}
