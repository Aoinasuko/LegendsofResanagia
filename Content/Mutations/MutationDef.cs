namespace Resanagia;

internal enum Change { HP, MP, Attack, Defense, Speed, Accuracy, Evasion, Regen, Cold, Heat, Resist, Ability }
internal sealed record MutationDef(string Name, Change Kind, int Amount, int Slot, string Element, Stat Target)
{
    public string Effect(Actor a)
    {
        string label = Kind switch
        {
            Change.HP => (Slot < 0 ? Loc.T("Text.ElementData.Effect.01") : Loc.Label(Sim.BodyPart(a, Slot))) + Loc.T("Text.ElementData.Effect.02"),
            Change.MP => Loc.T("Text.ElementData.Effect.03"),
            Change.Attack => Loc.T("Text.ElementData.Effect.04"),
            Change.Defense => Loc.T("Text.ElementData.Effect.05"),
            Change.Speed => Loc.T("Text.ElementData.Effect.06"),
            Change.Accuracy => Loc.T("Text.ElementData.Effect.07"),
            Change.Evasion => Loc.T("Text.ElementData.Effect.08"),
            Change.Regen => Loc.T("Text.ElementData.Effect.09"),
            Change.Cold => Loc.T("Text.ElementData.Effect.10"),
            Change.Heat => Loc.T("Text.ElementData.Effect.11"),
            Change.Ability => Target.ToString(),
            _ => Element + Loc.T("Text.ElementData.Effect.12")
        };
        string unit = Kind switch
        {
            Change.Cold or Change.Heat => "℃",
            Change.Regen or Change.Accuracy or Change.Evasion => "%",
            Change.Resist => Loc.T("Text.ElementData.Effect.13"),
            _ => ""
        };
        return $"{label} {Amount:+0;-0;0}{unit}";
    }
}

internal static partial class ElementData
{
    static void LoadMutations()
    {
        var mutations = XmlData.Root("Mutations.xml", "Mutations");
        mutations.Only();
        Dictionary<string, MutationDef> pool = [];
        foreach (var e in mutations.Elements())
        {
            if (e.Name != "Mutation" || e.HasElements) throw e.Error("Mutation を指定してください。");
            e.Only("name", "stat", "amount", "slot", "element", "target");
            Change stat = e.Choice<Change>("stat");
            Stat target = stat == Change.Ability ? e.Choice<Stat>("target") : default;
            if (stat != Change.Ability && e.Attribute("target") != null)
                throw e.Error("target は Ability のみ指定可能です。");
            int slot = Optional(e, "slot", 0, 5, -1);
            if (slot >= 0 && stat != Change.HP) throw e.Error("slot は HP のみ指定可能です。");
            string element = stat == Change.Resist ? e.Required("element") : "";
            if (stat == Change.Resist && !Names.Contains(element) || stat != Change.Resist && e.Attribute("element") != null)
                throw e.Error("element は Resist で九属性から選択してください。");
            string name = e.Required("name");
            int amount = e.Number("amount", -100, 100);
            if (amount == 0 || !pool.TryAdd(name, new(name, stat, amount, slot, element, target)))
                throw e.Error($"変異「{name}」が重複、または量が 0 です。");
        }
        if (pool.Count == 0) throw mutations.Error("変異がありません。");
        Mutations = pool;
    }
}
