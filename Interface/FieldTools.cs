using static Resanagia.Ink;
namespace Resanagia;

internal sealed partial class Adventure
{
    Item? signEditor;
    bool CanWriteSign(Item i) => i.Kind == Kind.Sign && !Markets.Unpaid(i) &&
        (P.Bag.Contains(i) || P.Distance(i.X, i.Y, i.Z) == 0 && g.Ground.Contains(i));

    void SignActions(Item sign, List<Row> menu, string suffix = "")
    {
        string text = sign.Inscription.Length > 0 ? sign.Inscription : "何も書かれていない。";
        menu.Add(new("読む" + suffix, text, () =>
        {
            var cancel = ResumeItemMenu();
            Open(sign.Label, [new Row("看板の本文", text, cancel, Gold)], cancel);
        }, Gold));
        if (CanWriteSign(sign))
            menu.Add(new("文字を書く" + suffix, text + "\n\n40文字まで。空欄で確定すると消去の確認へ。", () =>
            {
                if (!CanWriteSign(sign)) return;
                signEditor = sign;
                Editing = true;
            }, Aqua));
    }

    public void CancelInscription()
    {
        signEditor = null;
        Editing = false;
    }

    void CommitInscription(string input)
    {
        var sign = signEditor;
        CancelInscription();
        if (sign == null || !CanWriteSign(sign) || input == sign.Inscription) return;
        string text = new string(input.Where(c => !char.IsControl(c) && !char.IsSurrogate(c)).Take(40).ToArray()).Trim();
        if (text == sign.Inscription) return;
        void Write() => Act(() =>
        {
            if (!CanWriteSign(sign)) return false;
            sign.Inscription = text;
            g.Log(text.Length == 0 ? "文字を消した。" : $"看板に「{text}」と記した。");
            return true;
        });
        if (text.Length == 0)
            Confirm("看板の文字を消す", $"{sign.Label} に書かれた次の文字を消します。\n\n{sign.Inscription}", Write, ResumeItemMenu());
        else Write();
    }

    void ConfirmBreach(int dx, int dy, Action cancel)
    {
        int x = P.X + dx, y = P.Y + dy;
        if (g.Site(g.At(x, y, P.Z).SiteId) is not { } site || !site.IsTown && site.Kind != SiteKind.Tower)
        {
            g.Log("ここに壊せる街や塔の壁はない。");
            CloseMenu();
            return;
        }
        string risk = WorkSite(x, y, P.Z) +
            "壁を壊すと持ち主や衛兵が敵対する恐れがある。\n上階が崩落し、がれきに巻き込まれることがある。\n" +
            FlowRisk(x, y, P.Z);
        Confirm("壁を壊す", risk, () => Act(() => Markets.BreakWall(g, dx, dy)), cancel);
    }

    IEnumerable<Item> Shafts() => P.Bag.Where(i => i.Kind == Kind.Arrow && i.ArrowCount > 0 && !Markets.Unpaid(i));
    void Quiver()
    {
        if (!Shafts().Any()) { g.Log("手元に矢がない。鍛冶屋の棚で矢を買おう。"); return; }
        Open("矢の準備    /    [O] 射撃", Shafts().Select(i => new Row(
            (i.Id == P.QuiverId ? "◆ " : "   ") + i.Label, ItemText(i), () =>
            {
                List<Row> options = [];
                AddArrowOptions(i, options);
                Open(i.Label, options, Quiver);
            }, i.Id == P.QuiverId ? Aqua : Paper)));
    }

    void AddArrowOptions(Item bundle, List<Row> menu)
    {
        menu.Add(new("この矢を使う", ItemText(bundle), () =>
        {
            P.QuiverId = bundle.Id;
            CloseMenu();
            g.Log(bundle.Name + "を選んだ。[O] で射撃。");
        }, Aqua));
        if (bundle.Coating == "")
            menu.Add(new("薬を塗る", "薬 1 本を使い、この束の残りすべてに塗る。加工後はこの矢を使う。", () =>
            {
                var vials = P.Bag.Where(CoatingCandidate).ToList();
                if (vials.Count == 0) { notice = "矢に塗る薬を手荷物に用意しよう。"; return; }
                Open("塗布する薬    /    1 本消費", vials.Select(v => new Row(v.Label, CoatingNotes(v) + "\n\n" + ItemText(v),
                    () => TryItem(v, () => Arrows.Coat(g, bundle, v)))), ResumeItemMenu());
            }, Gold));
    }

    string CoatingNotes(Item vial) => vial.Identified ? Arrows.Preview(vial, P)
        : "未鑑定の薬。矢に塗れるか、どんな効果があるかは分からない。";

    void PickShaft(Item vial)
    {
        var bundles = Shafts().Where(i => i.Coating == "").ToList();
        if (bundles.Count == 0) { notice = "薬の付いていない矢を用意してください。"; return; }
        Open(vial.Label + "を塗る    /    1 本消費", bundles.Select(i => new Row(i.Label,
            CoatingNotes(vial) + "\n\n" + ItemText(i), () => TryItem(vial, () => Arrows.Coat(g, i, vial)))), ResumeItemMenu());
    }
}
