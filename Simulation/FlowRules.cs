using System.Xml.Linq;

namespace Resanagia;

public abstract class Liquid_Behavior : DefinitionBehavior
{
    public virtual bool CanCarry(Game game, FlowHead from, FlowHead to, Actor passenger) => true;
    public virtual void OnAdvanced(Game game, FlowHead from, FlowHead to) { }
    public virtual void OnMixed(Game game, FlowHead arriving, FlowHead other) { }
}

internal sealed record FlowRule(int Interval, int Sweep, int Temperature, Essence? Contact, int Power,
    Essence? Mix, int MixPower, Liquid_Behavior? Handler)
{
    public bool Carries(Game g, FlowHead from, FlowHead to, Actor a)
    {
        if (Sweep == 0 || Sweep < 100 &&
            WorldGen.Sample(g.Seed ^ (int)g.Turn ^ from.Z, from.X, from.Y) % 100 >= Sweep) return false;
        return Handler == null || WorldMod.Try(g, Handler, true, () => Handler.CanCarry(g, from, to, a));
    }
}

internal static class FlowRules
{
    public static FlowRule Water { get; private set; } = null!;
    public static FlowRule Lava { get; private set; } = null!;

    internal static void Read(XElement root)
    {
        root.Only();
        var entries = new Dictionary<string, FlowRule>();
        foreach (var e in root.Elements())
        {
            if (e.Name != "Liquid" || e.HasElements || !string.IsNullOrWhiteSpace(e.Value))
                throw e.Error("Liquid を指定してください。");
            e.Only("id", "interval", "sweep", "temperature", "contact", "power", "mix", "mixPower", "class");
            string id = e.Required("id");
            if (id is not ("Lava" or "Water") || entries.ContainsKey(id))
                throw e.Error("未知または重複した液体です。");
            if ((e.Attribute("contact") == null) != (e.Attribute("power") == null) ||
                (e.Attribute("mix") == null) != (e.Attribute("mixPower") == null))
                throw e.Error("接触・混合の効能と強度は対で指定してください。");
            entries.Add(id, new(e.Number("interval", 1, 120), e.Number("sweep", 0, 100),
                e.Number("temperature", -100, 100), e.Attribute("contact") == null ? null : e.Choice<Essence>("contact"),
                e.IntOr("power", 0, 1, 100), e.Attribute("mix") == null ? null : e.Choice<Essence>("mix"),
                e.IntOr("mixPower", 0, 1, 100), ModHooks.Bind<Liquid_Behavior>(e)));
        }
        if (entries.Count != 2) throw root.Error("Water と Lava が必要です。");
        Water = entries["Water"];
        Lava = entries["Lava"];
    }
}
