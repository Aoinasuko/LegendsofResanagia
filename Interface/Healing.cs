using static Resanagia.Ink;

namespace Resanagia;

internal sealed partial class Adventure
{
    static string PartState(Actor a, int i)
    {
        if (AnatomyRules.Missing(a, i)) return "欠損";
        if (a.Wounds.Any(w => w.Slot == i && w.Bleeding)) return "出血";
        if (a.Wounds.Any(w => w.Slot == i && w.Permanent)) return "凍傷";
        if (AnatomyRules.Prosthetic(a, i)) return AnatomyRules.Region(a, i) is 2 or 3 ? "義手" : "義足";
        return "";
    }

    static int PartColor(Actor a, int i)
    {
        if (AnatomyRules.Missing(a, i) || a.Hp[i] * 3 <= a.MaxHp[i] || a.Wounds.Any(w => w.Slot == i && w.Bleeding)) return Coral;
        if (a.Wounds.Any(w => w.Slot == i && w.Permanent)) return Sky;
        if (a.Hp[i] < a.MaxHp[i]) return Gold;
        return AnatomyRules.Prosthetic(a, i) ? Aqua : Paper;
    }

    static string FailureWarning(Actor a)
    {
        if (!a.Alive || !AnatomyRules.Failing(a)) return "";
        string gauge = a.HasVitality ? "全体HP" : "コアHP";
        return $"臓器不全    毎ターン{gauge} −{AnatomyRules.LossPerTurn(a)}\n{gauge}が 0 になると死亡。欠損の再生が必要。\n";
    }

    static string LossAdvice(Actor a, int i)
    {
        int region = AnatomyRules.Region(a, i);
        bool limb = i == region || AnatomyRules.Kind(a, i) is BodySlot.LeftHand or BodySlot.RightHand or BodySlot.LeftFoot or BodySlot.RightFoot;
        string fitting = limb && AnatomyRules.CanFit(a, region)
            ? $"\n雑貨屋で買える{(region is 2 or 3 ? "義手" : "義足")}は [I] から装着できる。"
            : "";
        return "通常の治癒では元に戻らない。欠損再生の薬や術、教会の全身再生が必要。" + fitting;
    }

    string InjuryLabel(Wound w)
    {
        string condition = w.Permanent ? "    自然治癒不可" : w.Bleeding && P.Hp[w.Slot] > 0 ? "    出血" : "";
        return $"{Sim.BodyPart(P, w.Slot)}    {w.Name}    −{w.Loss} HP{condition}";
    }

    string InjuryDetail(Wound w) =>
        $"{w.Source}による傷    {Math.Max(0, g.Turn - w.Turn) * 5} 分前\n\n" +
        $"{Sim.BodyPart(P, w.Slot)}    HP {P.Hp[w.Slot]}/{P.MaxHp[w.Slot]}\n\n" +
        (w.Permanent ? "自然治癒しない。治癒薬や魔法で処置する。" :
         w.Bleeding && P.Hp[w.Slot] > 0 ? "深い切傷。3 ターンごとに出血して悪化する。傷の深さを 5 以下にすると出血が止まる。" :
         "休息によって治る。眠ると回復が早まる。");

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
        void Part() => Open("部位を選ぶ", parts.Select(i =>
            {
                var list = P.Wounds.Where(w => w.Slot == i).Select(InjuryLabel);
                return new Row($"{Sim.BodyPart(P, i)}    HP {P.Hp[i]}/{P.MaxHp[i]}",
                    "この部位の傷を古い順に、通常の 2 倍の量まで治療する。\n\n" + AnatomyRules.Detail(P, i) +
                    "\n\n" + string.Join("\n", list), () => Apply(i), PartColor(P, i));
            }), Back);
        void One() => Open("傷を選ぶ", wounds.Select(w => new Row(InjuryLabel(w), InjuryDetail(w), () => Apply(wound: w),
            w.Bleeding ? Coral : w.Permanent ? Sky : Paper)), Back, 0, "選んだ傷を通常の 3 倍まで治す");
        string note = "欠損は通常の治癒では戻らない。";
        Open("治療対象を選ぶ", [
            new("全身を回復", FailureWarning(P) + "各部位を通常量ずつ治療し、凍傷も治せる。いずれの治療でも全体HPは通常量の 2 倍回復する。\n" + note + "\n\n" + Sim.VitalStatus(P) + "\n" + Sim.HealthSummary(P), () => Apply(), Aqua),
            new("部位全体を回復", parts.Length > 0 ? "一つの部位に集中し、その部位の傷を通常の 2 倍の量まで治す。\n" + note : "治療できる部位がない。\n" + note,
                parts.Length > 0 ? Part : null, parts.Length > 0 ? Paper : Dim),
            new("傷を選んで回復", wounds.Length > 0 ? "一つの傷だけを通常の 3 倍の量まで治す。深い切傷を優先して止血する際に有効。" : "治療できる傷がない。\n" + note,
                wounds.Length > 0 ? One : null, wounds.Length > 0 ? Paper : Dim)
        ], cancel, 0, "決定するまで薬・MP・時間の消費なし");
    }

    static string PartVitals(Actor a)
    {
        string Part(int i) => $"{Sim.BodyPart(a, i)} {a.Hp[i]}/{a.MaxHp[i]}" +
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
            return $"内層    {Sim.BodyPart(a, surface)}の内側\n" +
                $"{Sim.BodyPart(a, surface)}が攻撃を受けると {a.PartChances![i]}% で損傷。\n" +
                "受けるダメージは外層が失った HP の 50%。";
        string text = "外層    攻撃が直接当たる部位";
        if (a.PartParents == null) return text;
        var inside = Enumerable.Range(6, a.Hp.Length - 6).Where(j => a.PartParents[j] == i)
            .Select(j => $"{Sim.BodyPart(a, j)} {a.PartChances![j]}%").ToArray();
        if (inside.Length > 0)
            text += "\n\n内側に損傷が届く確率\n" + string.Join("   ", inside) +
                "\n\n内層には実際に失った HP の 50% が伝わる。";
        return text;
    }

    IEnumerable<Row> HealthRows()
    {
        yield return new Row("体調と負傷",
            Sim.VitalStatus(P) + "\n" + FailureWarning(P) +
            $"毒 {P.Poison}   {Sim.Statuses(P, false)}\n\n" + PartVitals(P) +
            $"\n\n自然治癒力  {Math.Clamp(100 + P.Regen + Society.Bonus(P, "再生") * 10, 0, 500)}%    傷 {P.Wounds.Count}件\n" +
            "欠損の再生には薬・術・教会の治療が必要。\n[↑↓] 各部位の働きと傷を確認",
            null, AnatomyRules.Failing(P) ? Coral : Aqua);
        var order = AnatomyRules.Urgent(P).Concat(Enumerable.Range(0, P.Hp.Length)).Distinct();
        foreach (int i in order)
        {
            string state = PartState(P, i);
            bool absent = AnatomyRules.Missing(P, i);
            string label = Column(Sim.BodyPart(P, i), 16) + Column($"HP {P.Hp[i]}/{P.MaxHp[i]}", 16) + state;
            string details = (AnatomyRules.Vital(P, i) ? "【重要部位】" : "") + AnatomyRules.Detail(P, i) + "\n\n" + LayerInfo(P, i);
            if (absent) details += "\n\n" + FailureWarning(P) + LossAdvice(P, i);
            else
            {
                if (AnatomyRules.Prosthetic(P, i)) details += "\n\n義肢を装着中。壊れると再び欠損する。";
                foreach (var w in P.Wounds.Where(w => w.Slot == i))
                    details += "\n\n" + InjuryLabel(w) + "\n" + InjuryDetail(w);
                if (P.Hp[i] < P.MaxHp[i]) details += "\n\n[I] 治癒薬・巻物    [K] 治癒の術";
            }
            yield return new Row(label, details, null, PartColor(P, i));
        }
    }

    void Health(int tab = 0)
    {
        string[] names = ["傷", "属性耐性", "突然変異"];
        IEnumerable<Row> rows = tab switch
        {
            0 => HealthRows(),
            1 => ElementData.Names.Select(e =>
            {
                int whole = Sim.Resistance(P, -1, e);
                string details = $"体質と変異  {P.Innate.GetValueOrDefault(e):+0;-0;±0}   全身装備  {Society.Resistance(P, -1, e):+0;-0;±0}\n" +
                    $"守護の術    {(P.Protection > 0 ? "+10" : "なし")}\n\n" +
                    "部位ごとの合計と被害・効能の倍率\n";
                for (int i = 0; i < P.Hp.Length; i++)
                {
                    if (AnatomyRules.Missing(P, i)) continue;
                    int rank = Sim.Resistance(P, i, e);
                    details += $"{Sim.BodyPart(P, i)}    {rank:+0;-0;±0}段階    {100 - 5 * rank}%\n";
                }
                return new Row($"{e}    全身 {whole:+0;-0;±0} 段階", details + "\n1 段階につき 5%。上下限は ±20 段階。\n魔法の攻撃には魔法耐性も適用する。", null,
                    whole > 0 ? Aqua : whole < 0 ? Coral : Paper);
            }),
            _ => P.Mutations.Select(name =>
            {
                var def = ElementData.Mutations.GetValueOrDefault(name);
                return new Row(name, $"[変異]あなたの体は{name}。\n\n{def?.Effect(P)}", null, Lilac);
            })
        };
        if (tab == 2 && P.Mutations.Count == 0)
            rows = [new("変異なし", "変異薬を飲んだり、混沌に晒されたりすると、体に永続的な変化が生じることがある。")];
        Open($"身体の記録    /    {P.Name}    /    {names[tab]}", rows, null, 0,
            "[Tab] 傷 / 属性耐性 / 突然変異", () => Health(Cycle(tab + TabStep, 3)));
    }
}
