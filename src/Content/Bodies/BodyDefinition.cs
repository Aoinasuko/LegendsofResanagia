using System.Xml.Linq;
namespace Resanagia;

public enum BodySlot
{
    Head, Core, LeftArm, RightArm, LeftLeg, RightLeg,
    Brain, LeftEye, RightEye, LeftEar, RightEar, Neck,
    Heart, Liver, LeftKidney, RightKidney, LeftLung, RightLung, Stomach, Gut,
    LeftHand, RightHand, LeftFoot, RightFoot, LeftWing, RightWing,
    Spine, Tail, LeftSensor, RightSensor, Shell, Gland, Pump, Filter
}

public partial class Actor
{
    // Indices refer to this individual's HP array. Surface parts have no parent.
    public int[]? PartParents, PartChances;
}

internal sealed record BodyDefinition(string[] Names, int[] Percent, bool Armed, BodySlot[] Slots, bool OptionalWings,
    int[] Parents, int[] Chances)
{
    public string Attacks { get; init; } = "unarmed";

    // The first six regions anchor armor coverage and the old injury actions.
    // Additional parts have independent HP. Only the final wing pair can be optional.
    public static BodyDefinition Read(XElement body)
    {
        body.Only("id", "armed", "optionalWings", "attacks");
        var parts = new Dictionary<BodySlot, XElement>();
        foreach (var part in body.Elements())
        {
            if (part.Name != "Part" || part.HasElements) throw part.Error("Part を指定してください。");
            part.Only("slot", "name", "percent", "inside", "chance");
            var slot = part.Choice<BodySlot>("slot");
            if (!parts.TryAdd(slot, part))
                throw part.Error($"部位 {slot} が重複しています。");
        }
        bool optional = body.Flag("optionalWings");
        bool wings = parts.ContainsKey(BodySlot.LeftWing);
        if (wings != parts.ContainsKey(BodySlot.RightWing) || optional && !wings)
            throw body.Error("翼は左右一組で指定してください。");
        BodySlot[] anchors = [BodySlot.Head, BodySlot.Core, BodySlot.LeftArm, BodySlot.RightArm, BodySlot.LeftLeg, BodySlot.RightLeg];
        if (!parts.ContainsKey(BodySlot.LeftArm) && wings && !optional)
        {
            anchors[2] = BodySlot.LeftWing;
            anchors[3] = BodySlot.RightWing;
        }
        if (!anchors.All(parts.ContainsKey)) throw body.Error("頭・胴・前肢または翼・後肢の定義が必要です。");
        var slots = anchors.Concat(parts.Keys.Except(anchors).OrderBy(slot => slot is BodySlot.LeftWing or BodySlot.RightWing)).ToArray();
        // Resolve after sorting so forward references use the same indices as Body.Build.
        var parents = new int[slots.Length];
        var chances = new int[slots.Length];
        Array.Fill(parents, -1);
        for (int i = 0; i < slots.Length; i++)
        {
            var part = parts[slots[i]];
            if (part.Attribute("inside") == null)
            {
                if (part.Attribute("chance") != null) throw part.Error("chance は inside と一緒に指定してください。");
                continue;
            }
            if (i < anchors.Length) throw part.Error($"基本部位 {slots[i]} は外層に置いてください。");
            var outer = part.Choice<BodySlot>("inside");
            if (!parts.TryGetValue(outer, out var surface)) throw part.Error($"外側の部位 {outer} がありません。");
            if (surface.Attribute("inside") != null) throw part.Error("inside は外層の部位だけを指定できます。");
            if (optional && outer is BodySlot.LeftWing or BodySlot.RightWing)
                throw part.Error("飛行種だけが持つ翼は inside に指定できません。");
            parents[i] = Array.IndexOf(slots, outer);
            chances[i] = part.Number("chance", 1, 100);
        }
        return new(slots.Select(s => parts[s].Required("name")).ToArray(), slots.Select(s => parts[s].Number("percent", 1, 500)).ToArray(),
            body.Flag("armed"), slots, optional, parents, chances) { Attacks = AttackMethods.SetId(body, "unarmed") };
    }

    public void Build(Actor a, int hp, bool flies)
    {
        int n = Slots.Length - (OptionalWings && !flies ? 2 : 0);
        a.Anatomy = Names[..n];
        a.Parts = Slots[..n];
        a.PartParents = Parents[..n];
        a.PartChances = Chances[..n];
        a.BrainSlot = Array.IndexOf(a.Parts, BodySlot.Brain);
        a.NeckSlot = Array.IndexOf(a.Parts, BodySlot.Neck);
        a.Hp = new int[n];
        a.MaxHp = new int[n];
        a.HpAdjustments = null;
        a.Prostheses = 0;
        a.OrganSource = null;
        a.MindLimb = 0;
        for (int i = 0; i < n; i++) a.Hp[i] = a.MaxHp[i] = Math.Max(1, hp * Percent[i] / 100);
    }
}
