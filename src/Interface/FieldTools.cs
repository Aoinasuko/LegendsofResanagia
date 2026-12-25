using static Resanagia.Ink;
namespace Resanagia;

internal sealed partial class Adventure
{
    Item? signEditor;
    bool CanWriteSign(Item i) => i.Kind == Kind.Sign && !Markets.Unpaid(i) &&
        (P.Bag.Contains(i) || P.Distance(i.X, i.Y, i.Z) == 0 && g.Ground.Contains(i));

    void SignActions(Item sign, List<Row> menu, string suffix = "")
    {
        string text = sign.Inscription.Length > 0 ? sign.Inscription : Loc.T("UI.FieldTools.SignActions.01");
        menu.Add(new(Loc.T("UI.FieldTools.SignActions.02") + suffix, text, () =>
        {
            var cancel = ResumeItemMenu();
            Open(sign.Label, [new Row(Loc.T("UI.FieldTools.SignActions.03"), text, cancel, Gold)], cancel);
        }, Gold));
        if (CanWriteSign(sign))
            menu.Add(new(Loc.T("UI.FieldTools.SignActions.04") + suffix, text + Loc.T("UI.FieldTools.SignActions.05"), () =>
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
            g.Log(text.Length == 0 ? Loc.T("Log.FieldTools.Write.01") : Loc.T("Log.FieldTools.Write.02", text));
            return true;
        });
        if (text.Length == 0)
            Confirm(Loc.T("UI.FieldTools.CommitInscription.01"), Loc.T("UI.FieldTools.CommitInscription.02", sign.Label, sign.Inscription), Write, ResumeItemMenu());
        else Write();
    }

    void ConfirmBreach(int dx, int dy, Action cancel)
    {
        int x = P.X + dx, y = P.Y + dy;
        if (g.Site(g.At(x, y, P.Z).SiteId) is not { } site || !site.IsTown && site.Kind != SiteKind.Tower)
        {
            g.Log(Loc.T("Log.FieldTools.ConfirmBreach.01"));
            CloseMenu();
            return;
        }
        string risk = WorkSite(x, y, P.Z) +
            Loc.T("UI.FieldTools.ConfirmBreach.01") +
            FlowRisk(x, y, P.Z);
        string title = g.At(x, y, P.Z).WoodFence ? "Palisade.Break" : "UI.FieldTools.ConfirmBreach.02";
        Confirm(Loc.T(title), risk, () => Act(() => Markets.BreakWall(g, dx, dy)), cancel);
    }

    IEnumerable<Item> Shafts() => P.Bag.Where(i => i.Kind == Kind.Arrow && i.ArrowCount > 0 && !Markets.Unpaid(i));
    void Quiver()
    {
        if (!Shafts().Any()) { g.Log(Loc.T("Log.FieldTools.Quiver.01")); return; }
        Open(Loc.T("UI.FieldTools.Quiver.01"), Shafts().Select(i => new Row(
            (i.Id == P.QuiverId ? "◆ " : "   ") + i.Label, ItemText(i), () =>
            {
                List<Row> options = [];
                AddArrowOptions(i, options);
                Open(i.Label, options, Quiver);
            }, i.Id == P.QuiverId ? Aqua : Paper)));
    }

    void AddArrowOptions(Item bundle, List<Row> menu)
    {
        menu.Add(new(Loc.T("UI.FieldTools.AddArrowOptions.01"), ItemText(bundle), () =>
        {
            P.QuiverId = bundle.Id;
            CloseMenu();
            g.Log(bundle.Label + Loc.T("Log.FieldTools.AddArrowOptions.01"));
        }, Aqua));
        if (bundle.Coating == "")
            menu.Add(new(Loc.T("UI.FieldTools.AddArrowOptions.02"), Loc.T("UI.FieldTools.AddArrowOptions.03"), () =>
            {
                var vials = P.Bag.Where(CoatingCandidate).ToList();
                if (vials.Count == 0) { notice = Loc.T("UI.FieldTools.AddArrowOptions.04"); return; }
                Open(Loc.T("UI.FieldTools.AddArrowOptions.05"), vials.Select(v => new Row(v.Label, CoatingNotes(v) + "\n\n" + ItemText(v),
                    () => TryItem(v, () => Arrows.Coat(g, bundle, v)))), ResumeItemMenu());
            }, Gold));
    }

    string CoatingNotes(Item vial) => vial.Identified ? Arrows.Preview(vial, P)
        : Loc.T("UI.FieldTools.CoatingNotes.01");

    void PickShaft(Item vial)
    {
        var bundles = Shafts().Where(i => i.Coating == "").ToList();
        if (bundles.Count == 0) { notice = Loc.T("UI.FieldTools.PickShaft.01"); return; }
        Open(vial.Label + Loc.T("UI.FieldTools.PickShaft.02"), bundles.Select(i => new Row(i.Label,
            CoatingNotes(vial) + "\n\n" + ItemText(i), () => TryItem(vial, () => Arrows.Coat(g, i, vial)))), ResumeItemMenu());
    }
}
