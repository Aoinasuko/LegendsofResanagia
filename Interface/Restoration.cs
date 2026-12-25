using static Resanagia.Ink;

namespace Resanagia;

internal sealed partial class Adventure
{
    void ProsthesisActions(Item item, List<Row> actions, string details)
    {
        int before = actions.Count;
        for (int i = 2; i <= 5; i++)
        {
            int slot = i;
            if (!Restoration.Matches(P, item, slot)) continue;
            string limb = Restoration.FittingName(P, slot);
            actions.Add(new($"{limb}に{item.Name}を装着", details + "\n\n教会 [R] で全身再生を受けると生身に戻る。",
                () => Act(() => Restoration.Attach(g, item, slot)), Aqua));
        }
        if (actions.Count == before)
            actions.Add(new(item.Durability <= 0 ? "破損している" : "装着できる欠損部位がない", details, null, Dim));
    }

    Row ChurchService(Site town)
    {
        string label = $"全身再生の奇跡    {Restoration.Fee} G";
        string text = Service(Facility.Church) + $"\n\n所持金    {P.Gold} G";
        if (!Restoration.WouldHelp(P)) return new(label, text + "\n治療が必要な傷や欠損はない。", null, Dim);
        if (P.Gold < Restoration.Fee)
            return new(label, text + $"\nあと {Restoration.Fee - P.Gold} G 必要。", null, Dim);
        if (P.Prostheses != 0) text += "\n装着中の義肢は失われる。";
        return new(label, text, () => Confirm(town.Name + "    /    全身再生", text + "\n\n奇跡を受けますか？",
            () => Act(() => Restoration.Miracle(g)), () => Civic(Facility.Church)), Aqua);
    }
}
