using static Resanagia.Ink;

namespace Resanagia;

internal sealed partial class Adventure
{
    static string PartState(Actor a, int i)
    {
        if (AnatomyRules.Missing(a, i)) return Loc.T("UI.Healing.PartState.01");
        if (a.Wounds.Any(w => w.Slot == i && w.Bleeding)) return Loc.T("UI.Healing.PartState.02");
        if (a.Wounds.Any(w => w.Slot == i && w.Permanent)) return Loc.T("UI.Healing.PartState.03");
        if (AnatomyRules.Prosthetic(a, i)) return AnatomyRules.Attachment(a, i) is 2 or 3 ? Loc.T("UI.Healing.PartState.04") : Loc.T("UI.Healing.PartState.05");
        return "";
    }

    static int PartColor(Actor a, int i)
    {
        if (AnatomyRules.Missing(a, i) || a.Hp[i] * 3 <= a.MaxHp[i] || a.Wounds.Any(w => w.Slot == i && w.Bleeding)) return Coral;
        if (a.Wounds.Any(w => w.Slot == i && w.Permanent)) return Sky;
        if (a.Hp[i] < a.MaxHp[i]) return Gold;
        return AnatomyRules.Prosthetic(a, i) ? Aqua : Paper;
    }

    string FailureWarning(Actor a)
    {
        if (!a.Alive || !AnatomyRules.Failing(a)) return "";
        string gauge = a.HasVitality ? Loc.T("UI.Healing.FailureWarning.01") : Loc.T("UI.Healing.FailureWarning.02");
        return Loc.T("UI.Healing.FailureWarning.03", gauge, AnatomyRules.LossPerTurn(g, a), gauge);
    }

    static string LossAdvice(Actor a, int i)
    {
        int region = AnatomyRules.Attachment(a, i);
        bool limb = i == region || AnatomyRules.Kind(a, i) is BodySlot.LeftHand or BodySlot.RightHand or BodySlot.LeftFoot or BodySlot.RightFoot;
        string fitting = limb && AnatomyRules.CanFit(a, region)
            ? Loc.T("UI.Healing.LossAdvice.03", (region is 2 or 3 ? Loc.T("UI.Healing.LossAdvice.01") : Loc.T("UI.Healing.LossAdvice.02")))
            : "";
        return Loc.T("UI.Healing.LossAdvice.04") + fitting;
    }

    string InjuryLabel(Wound w)
    {
        string condition = w.Permanent ? Loc.T("UI.Healing.InjuryLabel.01") : w.Bleeding && P.Hp[w.Slot] > 0 ? Loc.T("UI.Healing.InjuryLabel.02") : "";
        return $"{Loc.Label(Sim.BodyPart(P, w.Slot))}    {Loc.Label(w.Name)}    −{w.Loss} HP{condition}";
    }

    string InjuryDetail(Wound w) =>
        Loc.T("UI.Healing.InjuryDetail.01", Loc.Label(w.Source), Math.Max(0, g.Turn - w.Turn) * Game.MinutesPerTurn) +
        $"{Loc.Label(Sim.BodyPart(P, w.Slot))}    HP {P.Hp[w.Slot]}/{P.MaxHp[w.Slot]}\n\n" +
        (w.Permanent ? Loc.T("UI.Healing.InjuryDetail.02") :
         w.Bleeding && P.Hp[w.Slot] > 0 ? Loc.T("UI.Healing.InjuryDetail.03") :
         Loc.T("UI.Healing.InjuryDetail.04"));

    void Healing(Action perform, Action cancel)
    {
        void Apply(int slot = -1, Wound? wound = null)
        {
            Actor patient = P;
            patient.CareSlot = slot;
            patient.CareWound = wound;
            try { perform(); }
            finally { patient.CareSlot = -1; patient.CareWound = null; }
        }
        void Back() => Healing(perform, cancel);
        var parts = AnatomyRules.Urgent(P).Where(i => !AnatomyRules.Missing(P, i)).ToArray();
        var wounds = P.Wounds.Where(w => parts.Contains(w.Slot)).ToArray();
        void Part() => Open(Loc.T("UI.Healing.Part.01"), parts.Select(i =>
            {
                var list = P.Wounds.Where(w => w.Slot == i).Select(InjuryLabel);
                return new Row($"{Loc.Label(Sim.BodyPart(P, i))}    HP {P.Hp[i]}/{P.MaxHp[i]}",
                    Loc.T("UI.Healing.Part.02") + AnatomyRules.Detail(P, i) +
                    "\n\n" + string.Join("\n", list), () => Apply(i), PartColor(P, i));
            }), Back);
        void One() => Open(Loc.T("UI.Healing.One.01"), wounds.Select(w => new Row(InjuryLabel(w), InjuryDetail(w), () => Apply(wound: w),
            w.Bleeding ? Coral : w.Permanent ? Sky : Paper)), Back, 0, Loc.T("UI.Healing.One.02"));
        string note = Loc.T("UI.Healing.Healing.01");
        Open(Loc.T("UI.Healing.Healing.02"), [
            new(Loc.T("UI.Healing.Healing.03"), FailureWarning(P) + Loc.T("UI.Healing.Healing.04") + note + "\n\n" + Sim.VitalStatus(P) + "\n" + Sim.HealthSummary(P), () => Apply(), Aqua),
            new(Loc.T("UI.Healing.Healing.05"), parts.Length > 0 ? Loc.T("UI.Healing.Healing.06") + note : Loc.T("UI.Healing.Healing.07") + note,
                parts.Length > 0 ? Part : null, parts.Length > 0 ? Paper : Dim),
            new(Loc.T("UI.Healing.Healing.08"), wounds.Length > 0 ? Loc.T("UI.Healing.Healing.09") : Loc.T("UI.Healing.Healing.10") + note,
                wounds.Length > 0 ? One : null, wounds.Length > 0 ? Paper : Dim)
        ], cancel, 0, Loc.T("UI.Healing.Healing.11"));
    }

    static string PartVitals(Actor a)
    {
        string Part(int i) => $"{Loc.Label(Sim.BodyPart(a, i))} {a.Hp[i]}/{a.MaxHp[i]}" +
            (PartState(a, i) is { Length: > 0 } state ? " " + state : "");
        var lines = new List<string>();
        for (int i = 0; i < a.Hp.Length; i += 2)
        {
            string left = Part(i);
            if (i + 1 == a.Hp.Length) lines.Add(left);
            else
            {
                string both = Column(left, 27) + Part(i + 1);
                lines.Add(Grid.Width(both) <= 54 ? both : left + "\n" + Part(i + 1));
            }
        }
        return string.Join("\n", lines);
    }

    static string LayerInfo(Actor a, int i)
    {
        int surface = AnatomyRules.Surface(a, i);
        if (surface != i)
            return Loc.T("UI.Healing.LayerInfo.01", Loc.Label(Sim.BodyPart(a, surface))) +
                Loc.T("UI.Healing.LayerInfo.02", Loc.Label(Sim.BodyPart(a, surface)), a.PartChances![i]) +
                Loc.T("UI.Healing.LayerInfo.03");
        string text = Loc.T("UI.Healing.LayerInfo.04");
        if (a.PartParents == null) return text;
        var inside = Enumerable.Range(6, a.Hp.Length - 6).Where(j => a.PartParents[j] == i)
            .Select(j => $"{Loc.Label(Sim.BodyPart(a, j))} {a.PartChances![j]}%").ToArray();
        if (inside.Length > 0)
            text += Loc.T("UI.Healing.LayerInfo.05") + string.Join("   ", inside) +
                Loc.T("UI.Healing.LayerInfo.06");
        return text;
    }

    IEnumerable<Row> HealthRows()
    {
        yield return new Row(Loc.T("UI.Healing.HealthRows.01"),
            Sim.VitalStatus(P) + "\n" + FailureWarning(P) +
            Loc.T("Rest." + P.Cycle) + (P.Tireless ? "" :
                "   " + Loc.T("Rest.Gauge", P.RestPercent) + "\n" + Loc.T("Rest.AtZero", Shortcut(Keys.Shift | Keys.R))) + "\n" +
            Loc.T("UI.Healing.HealthRows.02", P.Poison, Sim.Statuses(P, false)) + PartVitals(P) +
            Loc.T("UI.Healing.HealthRows.03", Math.Clamp(100 + P.Regen + Society.Bonus(P, "再生") * 10, 0, 500), P.Wounds.Count) +
            Loc.T("UI.Healing.HealthRows.04"),
            null, AnatomyRules.Failing(P) ? Coral : Aqua);
        var order = AnatomyRules.Urgent(P).Concat(Enumerable.Range(0, P.Hp.Length)).Distinct();
        foreach (int i in order)
        {
            string state = PartState(P, i);
            bool absent = AnatomyRules.Missing(P, i);
            string label = Column(Loc.Label(Sim.BodyPart(P, i)), 16) + Column($"HP {P.Hp[i]}/{P.MaxHp[i]}", 16) + state;
            string details = (AnatomyRules.Vital(P, i) ? Loc.T("UI.Healing.HealthRows.05") : "") + AnatomyRules.Detail(P, i) + "\n\n" + LayerInfo(P, i);
            if (absent) details += "\n\n" + FailureWarning(P) + LossAdvice(P, i);
            else
            {
                if (AnatomyRules.Prosthetic(P, i)) details += Loc.T("UI.Healing.HealthRows.06");
                foreach (var w in P.Wounds.Where(w => w.Slot == i))
                    details += "\n\n" + InjuryLabel(w) + "\n" + InjuryDetail(w);
                if (P.Hp[i] < P.MaxHp[i]) details += Loc.T("UI.Healing.HealthRows.07");
            }
            yield return new Row(label, details, null, PartColor(P, i));
        }
    }

    void Health(int tab = 0)
    {
        string[] names = [Loc.T("UI.Healing.Health.01"), Loc.T("UI.Healing.Health.02"), Loc.T("UI.Healing.Health.03")];
        IEnumerable<Row> rows = tab switch
        {
            0 => HealthRows(),
            1 => ElementData.Names.Select(e =>
            {
                int whole = Sim.Resistance(P, -1, e);
                string details = Loc.T("UI.Healing.Health.04", P.Innate.GetValueOrDefault(e), Society.Resistance(P, -1, e)) +
                    Loc.T("UI.Healing.Health.06", (P.Protection > 0 ? "+10" : Loc.T("UI.Healing.Health.05"))) +
                    Loc.T("UI.Healing.Health.07");
                for (int i = 0; i < P.Hp.Length; i++)
                {
                    if (AnatomyRules.Missing(P, i)) continue;
                    int rank = Sim.Resistance(P, i, e);
                    details += Loc.T("UI.Healing.Health.08", Loc.Label(Sim.BodyPart(P, i)), rank, 100 - 5 * rank);
                }
                return new Row(Loc.T("UI.Healing.Health.09", Loc.Label(e), whole), details + Loc.T("UI.Healing.Health.10"), null,
                    whole > 0 ? Aqua : whole < 0 ? Coral : Paper);
            }),
            _ => P.Mutations.Select(name =>
            {
                var def = ElementData.Mutations.GetValueOrDefault(name);
                return new Row(name, Loc.T("UI.Healing.Health.11", name, def?.Effect(P)), null, Lilac);
            })
        };
        if (tab == 2 && P.Mutations.Count == 0)
            rows = [new(Loc.T("UI.Healing.Health.12"), Loc.T("UI.Healing.Health.13"))];
        Open(Loc.T("UI.Healing.Health.14", P.Name, names[tab]), rows, null, 0,
            Loc.T("UI.Healing.Health.15"), () => Health(Cycle(tab + TabStep, 3)));
    }
}
