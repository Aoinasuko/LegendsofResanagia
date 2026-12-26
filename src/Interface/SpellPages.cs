namespace Resanagia;

internal sealed partial class Adventure
{
    // The same layout is used for both XML spells and discoveries. Keep casts,
    // reading previews and raw research values distinct when computing power.
    static string ArcText(string key, params object[] args) => Loc.T("ArcPage." + key, args);
    static string ArcLines(params string[] lines) => string.Join('\n', lines.Select(l => l.Trim()).Where(l => l.Length > 0));
    static string[] SpellPageNames() => [Ui("Overview"), Ui("Effects"), ArcText("Practice"), Ui("Origin")];
    static string SpellShape(string shape) => ArcText("Shape", shape);
    static string StepsText(int distance) => ArcText("Steps", distance);
    static string ScopeText(string range, string radius, int duration) =>
        ArcText("Scope", range, radius, duration > 0 ? ArcText("Turns", duration) : ArcText("Instant"));

    sealed record SpellView(string Shape, string Scope, string Target, string Traits, string Effects)
    {
        public string Overview(string resources, string warning = "") => ArcLines(SpellShape(Shape), resources, Scope, warning,
            ArcText("Target"), Target, Traits.Length == 0 ? "" : ArcText("Traits"), Traits);
    }

    string SpellWarning(string name, int cost)
    {
        if (!P.Skills.Contains(name)) return "";
        bool empty = SpellStock.Remaining(P, name) == 0;
        string alert = P.Silenced > 0 || !empty && P.Mp < cost ? CastWarning(cost) : "";
        return ArcLines(empty ? Loc.T("UI.SpellStocks.StockNotes.02") : "", alert);
    }

    string SpellSummary(string name, int? scroll = null, bool book = false)
    {
        if (scroll == null && SpellKnowledge.Unknown(P, name))
        {
            int hiddenCost = Talents.Cost(P, name);
            return ArcLines(ArcText("Cost", hiddenCost, StockLabel(name)), SpellWarning(name, hiddenCost), ArcText("Unknown"));
        }

        var f = Discipline.Spell(g, name);
        var skill = f == null ? SkillDefinitions.Spell(name) : Arcana.Skill(f);
        int rank = scroll ?? P.SpellRanks.GetValueOrDefault(name, 1);
        int modifier = Talents.SpellBonus(P, skill);
        int strength = Math.Max(1, rank + modifier);
        bool fromScroll = scroll != null && !book;
        var view = f == null
            ? StandardSpell(name, SpellAmplification.Strength(P, name, strength, fromScroll))
            : FormulaView(fromScroll ? f : SpellAmplification.ForCast(P, f, strength, null), strength,
                Arcana.Aimed(f) ? Talents.SpellChance(P, skill) : null);

        if (scroll != null) return ArcLines(view.Overview(""), view.Effects);
        int cost = f == null ? Talents.Cost(P, name) : Faiths.Cost(P, f.Cost);
        string resources = P.Skills.Contains(name) ? ArcText("Cost", cost, StockLabel(name)) : Loc.T("UI.Progression.Abilities.05");
        string overview = view.Overview(resources, SpellWarning(name, cost));
        int rate = name is "鑑定" or Recall.Spell ? 0 : SpellAmplification.Rate(P);
        string practice = ArcLines(
            $"Lv {skill.Level(P)}    {skill.Progress(P)}", skill.Describe(P),
            name is "鑑定" or Recall.Spell ? "" :
                Loc.T(f == null ? "UI.Progression.SpellSummary.12" : "UI.Progression.SpellSummary.04", rank, Signed(modifier), strength),
            rate == 0 ? "" : $"{Loc.T("Gear.CastAmplification")} {Signed(rate)}%");
        string pages = string.Join('\f', overview, view.Effects, practice);
        return f is { Year: > 0 } ? pages + "\f" + ResearchHistory(f) : pages;
    }

    SpellView StandardSpell(string name, int amount)
    {
        string zero = StepsText(0), dash = "―";
        string self = ArcText("Self"), item = ArcText("Item"), instant = ScopeText(dash, dash, 0);
        string cast = ArcText("OnCast");
        return name switch
        {
            "治癒" => new(ArcText("Care"), ScopeText(zero, zero, 0), ArcText("HealTarget"),
                ArcText("HealTraits"), ArcText("HealEffects", 2 * amount, amount, 3 * amount)),
            "守護" => new(self, ScopeText(zero, zero, amount), ArcText("WardTarget"),
                ArcText("WardTraits"), ArcText("WardEffects")),
            "灯明" => new(ArcText("Shape.自己中心"), ScopeText(zero, StepsText(12), amount),
                ArcText("LightTarget"), ArcText("LightTraits"),
                ArcText("LightEffects", amount)),
            "鑑定" => new(item, instant, ArcText("IdentifyTarget"), ArcText("IdentifyTraits"),
                ArcLines(cast, Loc.T("UI.Commands.Spells.02"))),
            Wands.ChargeSpell => new(item, instant, ArcText("ChargeTarget"), ArcText("ChargeTraits"),
                ArcLines(cast, Loc.T("UI.Progression.SpellSummary.09", amount))),
            Recall.Spell => new(ArcText("Destination"), ScopeText(ArcText("Visited"), ArcText("PartyRange", 5), 0),
                ArcText("RecallTarget", 5), ArcText("RecallTraits", Recall.Turns), ArcText("RecallEffects", Recall.Turns)),
            _ => AttackSpell(name, amount)
        };
    }

    SpellView AttackSpell(string name, int amount)
    {
        string id = name == "火矢" ? "火炎" : name;
        string hit = ArcText("Attack", Talents.SpellChance(P, name), amount);
        var lines = new List<string> { ArcText("OnHit") };
        if (ElementData.Attacks.TryGetValue(id, out var data))
        {
            lines.Add(ArcText("Element", Loc.Label(data.Element), amount));
            lines.AddRange(data.Touch.Select(Spellcraft.RuleDescription));
            if (data.Cloud.Length > 0)
            {
                lines.Add(ArcText("AfterHit"));
                lines.Add(ArcText("Cloud", Loc.Label(data.Cloud), data.Radius, data.Turns));
                if (data.Inhale.Length > 0)
                {
                    lines.Add(ArcText("Inhale", Loc.Label(data.Cloud)));
                    lines.AddRange(data.Inhale.Select(Spellcraft.RuleDescription));
                }
            }
        }
        else lines.Add(ArcText("Element", Loc.Label(name), amount));
        return new(ArcText("Single"), ScopeText(StepsText(8), StepsText(0), 0), ArcText("OneVisible"),
            ArcLines(name == "火矢" ? ArcText("FlameTraits") : "", hit), string.Join('\n', lines));
    }

    static SpellView FormulaView(Formula f, int bonus, int? hit = null)
    {
        bool item = Effect_Enhance.Targeted(f);
        string shape = item ? ArcText("Item") : ArcText("Shape." + f.Form);
        string range = item ? "―" : StepsText(Arcana.Centered(f) ? 0 : f.Range);
        string target = item ? ArcText("EnhanceTarget") : !f.Offensive ? ArcText("Friends") :
            f.Form is Shape.光線 or Shape.発射物 ? ArcText("Direct") :
            Arcana.Aimed(f) ? ArcText("OneVisible") : ArcText("Enemies");
        string trait = item || f.Form is Shape.罠 or Shape.霧 or Shape.接触 or Shape.光線 or Shape.発射物
            ? Arcana.AimHint(f) : "";
        string traits = ArcLines(trait,
            hit is int chance ? ArcText("HitRate", chance) : "",
            f.Effects.Any(d => d.Effect == Essence.Blast) ? Loc.T("Text.Arcana.Summary.04") : "");
        return new(shape, ScopeText(range, item ? "―" : StepsText(f.Radius), f.Duration), target, traits, FormulaEffects(f, bonus));
    }

    static string SpellTiming(Formula f) => f.Form switch
    {
        Shape.罠 => ArcText("OnTrap"),
        Shape.霧 => ArcText("OnMist"),
        Shape.発射物 => ArcText("OnHit"),
        Shape.光線 => ArcText("OnRay"),
        Shape.接触 => ArcText("OnContact"),
        _ => ArcText("OnCast")
    };

    static string FormulaEffects(Formula f, int bonus)
    {
        var parts = new List<string>();
        if (f.Form == Shape.罠) parts.Add(ArcText("OnSet"));
        string heading = SpellTiming(f);
        if (f.Effects.Any(d => d.When != Trigger.滞在))
        {
            parts.Add(heading);
            foreach (var d in f.Effects.Where(d => d.When != Trigger.滞在))
                parts.Add(ReactionText(d, bonus));
        }
        if (f.Duration >= SpellShapes.Delay(f) && f.Effects.Any(d => d.When == Trigger.滞在))
        {
            parts.Add(ArcText(f.Form == Shape.霧 ? "MistDelay" : "Delay", SpellShapes.Delay(f)));
            foreach (var d in f.Effects.Where(d => d.When == Trigger.滞在))
                parts.Add(ReactionText(d, bonus));
            parts.Add(ArcText("Reenter"));
        }
        return string.Join('\n', parts);
    }

    static string ReactionText(Dose d, int bonus = 0, Encounter encounter = Encounter.Spell)
    {
        int power = Math.Clamp(d.Power + bonus, 1, 35);
        var effect = SharedEffects.Of(d.Effect);
        // Flora.Amount already includes the text for extended effects.
        string result = d.Effect >= Essence.Air
            ? Loc.T("ItemPage.Power", power, Loc.Label(effect.Name))
            : Flora.Amount(d.Effect, power);
        string description = d.Effect != Essence.Heal ? Loc.Label(effect.Description) :
            Exposure.LocalHealing(d, encounter) ? Loc.T("ItemPage.ContactHealing", power) :
            Loc.T("ItemPage.Healing", 2 * power, power);
        return ArcLines(Exposure.DeliveryText(d, result), description);
    }
}
